using System.IO;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using TarkovDBEditor.Services;
using static TarkovHelper.Tests.TestDataChannel;
// Aliased rather than importing the whole namespace: both projects have a Services
// namespace, and the published documents are deliberately read back through the app's
// own reader so the tool and the app cannot drift apart on the format.
using DataChannel = TarkovHelper.Services.DataChannel;

namespace TarkovHelper.Tests;

/// <summary>
/// Covers the publish side of the versioned data channel
/// (feature-versioned-data-channel.spec.md): which endpoint a publish writes, and the
/// rule that the pre-channel Assets endpoint is never rewritten.
/// </summary>
// One case commits from a Task.Run loop beside a publish, and others wait for a SQLite lock.
[Collection(SchedulingSensitiveCollection.Name)]
public sealed class DataPublishChannelTests : IDisposable
{
    private const string IndexFile = "index.json";

    private readonly TempStoreRoot _temp = new("datapublish");

    public void Dispose() => _temp.Dispose();

    /// <summary>
    /// Real SQLite databases, not stand-in byte arrays: a publish now stamps the source
    /// with its data format version, so the fixtures have to be openable the way the real
    /// candidate is. The marker table just makes the two distinguishable.
    /// </summary>
    private static byte[] NewDatabase(string marker) => TestSqlite.BuildDatabase(
        $"CREATE TABLE Marker (Name TEXT); INSERT INTO Marker VALUES ('{marker}');");

    private byte[] NewDb => _newDb ??= NewDatabase("freshly-built");
    private byte[] OldDb => _oldDb ??= NewDatabase("previously-published");

    /// <summary>
    /// NewDb as a previous publish would have left it on an endpoint: stamped with its
    /// data format. Fixtures that mean "the channel already holds this exact data" have
    /// to use this, because an unstamped copy is genuinely different data now.
    /// </summary>
    private byte[] PublishedNewDb => _publishedNewDb ??= Stamped(NewDb, dataFormatVersion: 1);

    private byte[]? _newDb;
    private byte[]? _oldDb;
    private byte[]? _publishedNewDb;

    private static byte[] Stamped(byte[] database, int dataFormatVersion) => TestSqlite.BuildDatabase(
        $"PRAGMA user_version = {dataFormatVersion}", seed: database);

    /// <summary>The work directory of a refresh, i.e. what a publish reads from.</summary>
    private string NewSource(byte[]? database)
    {
        var dir = _temp.NewFolder("work");
        if (database != null) File.WriteAllBytes(Path.Combine(dir, DatabaseFile), database);
        return dir;
    }

    /// <summary>
    /// What the source holds now. A publish stamps it first, so this is what the
    /// endpoints must end up containing, and comparing against the original bytes would
    /// be comparing against a file that no longer exists.
    /// </summary>
    private static byte[] SourceBytes(string sourceDir) =>
        File.ReadAllBytes(Path.Combine(sourceDir, DatabaseFile));

    private string NewRepo()
    {
        var root = _temp.NewFolder("repo");
        Directory.CreateDirectory(Path.Combine(root, "TarkovHelper", "Assets"));
        TestMapFiles.WritePublished(root);
        return root;
    }

    /// <summary>
    /// data/index.json as a completed publish leaves it: the one channel document that
    /// lives above the endpoints, naming the format published right now. Fixtures that
    /// mean "this channel is fully published" have to write one, because an index that
    /// does not name the live format is itself a publishable change now.
    /// </summary>
    private static void WriteIndex(string repoRoot, int format, int schemaVersion = 1)
    {
        var index = new { schemaVersion, currentDataFormatVersion = format };

        var dir = Path.Combine(repoRoot, "data");
        Directory.CreateDirectory(dir);
        File.WriteAllText(
            Path.Combine(dir, IndexFile),
            JsonSerializer.Serialize(index, new JsonSerializerOptions { WriteIndented = true }) + "\n");
    }

    private static string IndexPath(string repoRoot) => Path.Combine(repoRoot, "data", IndexFile);

    /// <summary>A map config in the repository, i.e. an asset that publishes to Assets only.</summary>
    private static void WriteMapConfig(string repoRoot, string json)
    {
        var path = Path.Combine(repoRoot, "TarkovDBEditor", "Resources", "Data", "map_configs.json");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, json);
    }

    /// <summary>Reads a published manifest through the app's own reader, as a client would.</summary>
    private static DataChannel.Manifest ReadManifest(string channelDir)
    {
        var path = Path.Combine(channelDir, ManifestFile);
        Assert.True(File.Exists(path), $"{path} was not written");

        var manifest = DataChannel.ParseManifest(File.ReadAllText(path));
        Assert.True(manifest != null, $"{path} is not readable by the app's manifest reader");
        return manifest!;
    }

    private static string ChannelDir(string repoRoot, int format) =>
        Path.Combine(repoRoot, "data", $"v{format}");

    private static string AssetsDir(string repoRoot) =>
        Path.Combine(repoRoot, "TarkovHelper", "Assets");

    #region Live format resolution

    [Fact]
    public void The_live_format_is_the_highest_channel_directory()
    {
        var repo = NewRepo();
        WriteEndpoint(ChannelDir(repo, 1), "1.0.0", OldDb);
        WriteEndpoint(ChannelDir(repo, 2), "2.0.0", OldDb);
        // Numeric, not lexicographic: v10 must outrank v9, which string ordering reverses.
        WriteEndpoint(ChannelDir(repo, 10), "10.0.0", OldDb);
        WriteEndpoint(ChannelDir(repo, 9), "9.0.0", OldDb);

        using var service = new DataPublishService(NewSource(NewDb), repo);

        Assert.Equal(10, service.GetLiveDataFormatVersion());
        Assert.Equal(Path.Combine(ChannelDir(repo, 10), DatabaseFile), service.LiveDatabasePath);
    }

    [Fact]
    public void Directories_that_are_not_format_directories_are_ignored()
    {
        var repo = NewRepo();
        WriteEndpoint(ChannelDir(repo, 1), "1.0.0", OldDb);
        Directory.CreateDirectory(Path.Combine(repo, "data", "vNext"));
        Directory.CreateDirectory(Path.Combine(repo, "data", "v"));
        Directory.CreateDirectory(Path.Combine(repo, "data", "v2beta"));

        using var service = new DataPublishService(NewSource(NewDb), repo);

        Assert.Equal(1, service.GetLiveDataFormatVersion());
    }

    [Fact]
    public async Task A_repo_without_a_channel_fails_the_comparison()
    {
        // Must not silently fall back to the Assets-only layout: that would publish data
        // to an endpoint no current build polls.
        var repo = NewRepo();
        using var service = new DataPublishService(NewSource(NewDb), repo);

        var comparison = await service.CompareAsync();

        Assert.False(comparison.Success);
        Assert.Contains("data/v<N>", comparison.ErrorMessage);
        Assert.Null(service.LiveDatabasePath);
    }

    #endregion

    #region Publishing format 1

    [Fact]
    public async Task Publishing_format_one_leaves_the_legacy_endpoint_frozen()
    {
        var repo = NewRepo();
        WriteEndpoint(ChannelDir(repo, 1), "1.0.10", OldDb);
        WriteEndpoint(AssetsDir(repo), "1.0.10", OldDb);
        var source = NewSource(NewDb);
        using var service = new DataPublishService(source, repo);

        var comparison = await service.CompareAsync();
        Assert.True(comparison.Success);
        Assert.True(comparison.DbChanged);
        Assert.Equal(1, comparison.LiveDataFormatVersion);

        var published = await service.PublishAsync(comparison, "1.0.11");

        Assert.True(published.Success, published.ErrorMessage);
        Assert.Equal(SourceBytes(source), await File.ReadAllBytesAsync(Path.Combine(ChannelDir(repo, 1), DatabaseFile)));
        Assert.Equal("1.0.11", await File.ReadAllTextAsync(Path.Combine(ChannelDir(repo, 1), VersionFile)));
        Assert.Equal(OldDb, await File.ReadAllBytesAsync(Path.Combine(AssetsDir(repo), DatabaseFile)));
        Assert.Equal("1.0.10", await File.ReadAllTextAsync(Path.Combine(AssetsDir(repo), VersionFile)));
    }

    [Fact]
    public async Task A_publish_writes_a_manifest_that_describes_what_it_published()
    {
        // Round trip through the real reader: the tool and the app have to agree about
        // the document, and the hash has to be of the bytes actually published.
        var repo = NewRepo();
        WriteEndpoint(ChannelDir(repo, 1), "1.0.10", OldDb);
        WriteEndpoint(AssetsDir(repo), "1.0.10", OldDb);
        var source = NewSource(NewDb);
        using var service = new DataPublishService(source, repo);

        var comparison = await service.CompareAsync();
        var published = await service.PublishAsync(comparison, "1.0.11");
        Assert.True(published.Success, published.ErrorMessage);

        var manifest = ReadManifest(ChannelDir(repo, 1));
        Assert.Equal(1, manifest.DataFormatVersion);
        Assert.Equal("1.0.11", manifest.Version);
        Assert.Equal(DatabaseFile, manifest.Database.File);
        // Hashed against what was actually published, which is the stamped source.
        Assert.Equal(TestDigest.Sha256Digest(SourceBytes(source)), manifest.Database.Digest);
        Assert.Equal(SourceBytes(source).Length, manifest.Database.Size);
    }

    [Fact]
    public async Task A_publish_points_the_channel_index_at_the_live_schema()
    {
        var repo = NewRepo();
        WriteEndpoint(ChannelDir(repo, 1), "1.0.10", OldDb);
        WriteEndpoint(AssetsDir(repo), "1.0.10", OldDb);
        using var service = new DataPublishService(NewSource(NewDb), repo);

        var comparison = await service.CompareAsync();
        await service.PublishAsync(comparison, "1.0.11");

        var index = DataChannel.ParseIndex(
            await File.ReadAllTextAsync(IndexPath(repo)));

        Assert.True(index != null, "data/index.json is not readable by the app's index reader");
        Assert.Equal(1, index!.CurrentDataFormatVersion);
    }

    [Fact]
    public async Task A_complete_channel_with_no_new_data_has_nothing_to_publish()
    {
        var repo = NewRepo();
        WritePublishedChannel(ChannelDir(repo, 1), 1, "1.0.10", PublishedNewDb);
        WriteEndpoint(AssetsDir(repo), "0.9.0", OldDb);
        WriteIndex(repo, 1);
        using var service = new DataPublishService(NewSource(PublishedNewDb), repo);

        var comparison = await service.CompareAsync();

        Assert.True(comparison.Success);
        Assert.False(comparison.DbChanged);
        Assert.False(comparison.ManifestNeedsRepair);
        Assert.False(comparison.DbWillPublish);
        Assert.False(comparison.HasAnyChanges);
    }

    [Fact]
    public async Task A_source_that_still_has_to_be_stamped_counts_as_a_change()
    {
        // The database a refresh just built declares no data format yet. Publishing will
        // stamp it, so the bytes the endpoint receives are not the bytes on disk now, and
        // reporting "no changes" would strand an unstamped database on the endpoint.
        var repo = NewRepo();
        var unstamped = NewDb;
        WritePublishedChannel(ChannelDir(repo, 1), 1, "1.0.10", unstamped);
        WriteEndpoint(AssetsDir(repo), "1.0.10", unstamped);
        var source = NewSource(unstamped);
        using var service = new DataPublishService(source, repo);

        var comparison = await service.CompareAsync();

        Assert.Equal(0, comparison.SourceDataFormatStamp);
        Assert.True(comparison.DbChanged, "an unstamped source is not what the endpoint will end up holding");

        var published = await service.PublishAsync(comparison, "1.0.11");

        Assert.True(published.Success, published.ErrorMessage);
        Assert.Equal(1, TestSqlite.ReadDataFormatStamp(Path.Combine(ChannelDir(repo, 1), DatabaseFile)));
        Assert.Equal("1.0.11", published.NewVersion);
    }

    [Fact]
    public async Task The_version_token_is_read_from_the_first_line()
    {
        // Trailing content in the stamp must not become part of the token, or no manifest
        // would ever agree with it.
        var repo = NewRepo();
        WriteEndpoint(ChannelDir(repo, 1), "1.0.10\n", NewDb);
        WriteEndpoint(AssetsDir(repo), "1.0.10\n", NewDb);
        using var service = new DataPublishService(NewSource(NewDb), repo);

        var comparison = await service.CompareAsync();

        Assert.Equal("1.0.10", comparison.CurrentVersion);
    }

    [Fact]
    public async Task An_endpoint_with_no_version_token_reports_none_rather_than_a_placeholder()
    {
        // "0.0.0" would be indistinguishable from a real token, and a publish keeps the
        // current token whenever the database is not being replaced.
        var repo = NewRepo();
        Directory.CreateDirectory(ChannelDir(repo, 1));
        File.WriteAllBytes(Path.Combine(ChannelDir(repo, 1), DatabaseFile), PublishedNewDb);
        using var service = new DataPublishService(NewSource(PublishedNewDb), repo);

        var comparison = await service.CompareAsync();

        Assert.Null(comparison.CurrentVersion);
        Assert.Null(comparison.PublishedVersion);
        Assert.Equal("2.5.0", comparison.ResolvePublishVersion("2.5.0"));
    }

    #endregion

    #region Comparison writes nothing

    [Fact]
    public async Task Comparing_never_modifies_the_source_database()
    {
        // A comparison used to stamp the source in
        // place, and SQLite bumps the header change counter on every commit, so the file
        // changed even when the stamp was already correct. That made a comparison a
        // change to publish, and a fresh multi-megabyte binary diff per publish.
        var repo = NewRepo();
        WritePublishedChannel(ChannelDir(repo, 1), 1, "1.0.10", PublishedNewDb);
        WriteEndpoint(AssetsDir(repo), "1.0.10", PublishedNewDb);
        var source = NewSource(PublishedNewDb);
        var before = SourceBytes(source);
        using var service = new DataPublishService(source, repo);

        await service.CompareAsync();
        await service.CompareAsync();
        await service.CompareAsync();

        Assert.Equal(before, SourceBytes(source));
    }

    [Fact]
    public async Task Comparing_never_modifies_an_unstamped_source_database()
    {
        // The other half: a source that genuinely needs stamping is still left alone
        // until a publish asks for it.
        var repo = NewRepo();
        WritePublishedChannel(ChannelDir(repo, 1), 1, "1.0.10", OldDb);
        WriteEndpoint(AssetsDir(repo), "1.0.10", OldDb);
        var source = NewSource(NewDb);
        var before = SourceBytes(source);
        using var service = new DataPublishService(source, repo);

        var comparison = await service.CompareAsync();

        Assert.True(comparison.Success);
        Assert.Equal(before, SourceBytes(source));
        Assert.Equal(0, TestSqlite.ReadDataFormatStamp(Path.Combine(source, DatabaseFile)));
    }

    [Fact]
    public async Task Publishing_twice_leaves_nothing_to_publish()
    {
        // The bug this guards: a comparison that runs after a publish must find nothing. A comparison that re-stamped the source made the freshly published
        // database look changed again, so the tool reported a pending change forever and
        // every publish committed a new copy of an identical database.
        var repo = NewRepo();
        WritePublishedChannel(ChannelDir(repo, 1), 1, "1.0.10", OldDb);
        WriteEndpoint(AssetsDir(repo), "1.0.10", OldDb);
        var source = NewSource(NewDb);
        using var service = new DataPublishService(source, repo);

        var published = await service.PublishAsync(await service.CompareAsync(), "1.0.11");
        Assert.True(published.Success, published.ErrorMessage);

        var afterPublish = SourceBytes(source);
        var recomparison = await service.CompareAsync();

        Assert.True(recomparison.Success);
        Assert.False(recomparison.DbChanged, "the database that was just published is not a pending change");
        Assert.False(recomparison.ManifestNeedsRepair);
        Assert.False(recomparison.HasAnyChanges);
        Assert.Equal("1.0.11", recomparison.CurrentVersion);

        // And a second publish of the same data is a no-op on disk, not another binary diff.
        Assert.True((await service.PublishAsync(recomparison, "1.0.12")).Success);
        Assert.Equal(afterPublish, SourceBytes(source));
        Assert.Equal(afterPublish, await File.ReadAllBytesAsync(Path.Combine(ChannelDir(repo, 1), DatabaseFile)));
        Assert.Equal("1.0.11", await File.ReadAllTextAsync(Path.Combine(ChannelDir(repo, 1), VersionFile)));
    }

    #endregion

    #region The version token describes the database

    [Fact]
    public async Task An_asset_only_publish_keeps_the_version_token()
    {
        // A map-config or icon change ships inside an app release; the database on the
        // endpoint is untouched. Bumping the token anyway would make every install in the
        // field download a byte-identical multi-megabyte database, because the client
        // decides on the token alone.
        var repo = NewRepo();
        WritePublishedChannel(ChannelDir(repo, 1), 1, "1.0.10", PublishedNewDb);
        WriteEndpoint(AssetsDir(repo), "1.0.10", PublishedNewDb);
        // The channel index is part of "already published": without it the database
        // section has a repair of its own to do, and this test is about the case where
        // it has none.
        WriteIndex(repo, 1);
        var source = NewSource(PublishedNewDb);
        WriteMapConfig(repo, "{\"maps\":[]}");
        using var service = new DataPublishService(source, repo);

        var comparison = await service.CompareAsync();
        Assert.False(comparison.DbWillPublish);
        Assert.True(comparison.MapConfigsChanged);
        Assert.True(comparison.HasAnyChanges);

        var published = await service.PublishAsync(comparison, "1.0.11");

        Assert.True(published.Success, published.ErrorMessage);
        Assert.Equal("1.0.10", published.NewVersion);
        Assert.Equal("1.0.10", await File.ReadAllTextAsync(Path.Combine(ChannelDir(repo, 1), VersionFile)));
        Assert.Equal("1.0.10", await File.ReadAllTextAsync(Path.Combine(AssetsDir(repo), VersionFile)));
        Assert.Equal("1.0.10", ReadManifest(ChannelDir(repo, 1)).Version);
        // The map config did get published; only the database's identity stayed put.
        Assert.Equal(
            "{\"maps\":[]}",
            await File.ReadAllTextAsync(Path.Combine(AssetsDir(repo), "DB", "Data", "map_configs.json")));
    }

    [Fact]
    public async Task A_publish_that_replaces_the_database_uses_the_requested_token()
    {
        var repo = NewRepo();
        WritePublishedChannel(ChannelDir(repo, 1), 1, "1.0.10", OldDb);
        WriteEndpoint(AssetsDir(repo), "1.0.10", OldDb);
        using var service = new DataPublishService(NewSource(NewDb), repo);

        var comparison = await service.CompareAsync();
        Assert.True(comparison.DbChanged);

        var published = await service.PublishAsync(comparison, "1.0.11");

        Assert.True(published.Success, published.ErrorMessage);
        Assert.Equal("1.0.11", published.NewVersion);
        Assert.Equal("1.0.11", await File.ReadAllTextAsync(Path.Combine(ChannelDir(repo, 1), VersionFile)));
        Assert.Equal("1.0.11", ReadManifest(ChannelDir(repo, 1)).Version);
    }

    [Fact]
    public async Task A_repair_keeps_the_token_the_manifest_publishes_when_the_version_file_is_gone()
    {
        // Half-applied publish, or a hand-deleted db_version.txt: the manifest still names
        // the token every install in the field is bookmarked against. Falling back to the
        // operator's suggestion would move the channel's version history backwards, make
        // the whole fleet re-download a byte-identical database, and re-issue tokens
        // clients have already seen.
        var repo = NewRepo();
        var channel = ChannelDir(repo, 1);
        WritePublishedChannel(channel, 1, "1.0.10", PublishedNewDb);
        File.Delete(Path.Combine(channel, VersionFile));
        WriteEndpoint(AssetsDir(repo), "1.0.10", PublishedNewDb);
        using var service = new DataPublishService(NewSource(PublishedNewDb), repo);

        var comparison = await service.CompareAsync();

        Assert.False(comparison.DbChanged);
        Assert.Null(comparison.CurrentVersion);
        Assert.Equal("1.0.10", comparison.ManifestVersion);
        Assert.Equal("1.0.10", comparison.PublishedVersion);
        Assert.Equal("1.0.10", comparison.ResolvePublishVersion("2.5.0"));
        Assert.True(comparison.ManifestNeedsRepair);

        var published = await service.PublishAsync(comparison, "2.5.0");

        Assert.True(published.Success, published.ErrorMessage);
        Assert.Equal("1.0.10", published.NewVersion);
        Assert.Equal("1.0.10", await File.ReadAllTextAsync(Path.Combine(channel, VersionFile)));
        Assert.Equal("1.0.10", await File.ReadAllTextAsync(Path.Combine(AssetsDir(repo), VersionFile)));
        Assert.Equal("1.0.10", ReadManifest(channel).Version);
        Assert.False((await service.CompareAsync()).HasAnyChanges);
    }

    [Fact]
    public async Task A_manifest_with_no_version_is_drift_even_when_the_endpoint_has_no_token()
    {
        // Two absent tokens compare equal, so this used to read as healthy while the app's
        // own reader rejected the same document and every install stopped updating.
        var repo = NewRepo();
        var channel = ChannelDir(repo, 1);
        WritePublishedChannel(channel, 1, "1.0.10", PublishedNewDb);
        File.Delete(Path.Combine(channel, VersionFile));
        WriteManifest(channel, 1, null, PublishedNewDb);
        WriteEndpoint(AssetsDir(repo), "1.0.10", PublishedNewDb);
        using var service = new DataPublishService(NewSource(PublishedNewDb), repo);

        var comparison = await service.CompareAsync();

        Assert.Null(comparison.CurrentVersion);
        Assert.Null(comparison.ManifestVersion);
        Assert.True(comparison.ManifestNeedsRepair, "a manifest the app cannot read must be publishable");
        Assert.Contains("no version", comparison.ManifestDriftReason);
        Assert.True(comparison.HasAnyChanges);

        // Neither document names a token, so this is the one case where the operator's
        // suggestion is all there is to go on.
        var published = await service.PublishAsync(comparison, "2.5.0");

        Assert.True(published.Success, published.ErrorMessage);
        Assert.Equal("2.5.0", published.NewVersion);
        Assert.Equal("2.5.0", ReadManifest(channel).Version);
        Assert.Equal("2.5.0", await File.ReadAllTextAsync(Path.Combine(channel, VersionFile)));
        Assert.False((await service.CompareAsync()).HasAnyChanges);
    }

    #endregion

    #region Manifest drift

    [Fact]
    public async Task A_manifest_that_no_longer_describes_the_database_is_publishable_and_repaired()
    {
        // CI asserts the committed manifest against the committed database. Without this,
        // a drifted manifest is a red check with nothing to publish: a failure
        // the operator is told about and given no way to clear.
        var repo = NewRepo();
        WritePublishedChannel(ChannelDir(repo, 1), 1, "1.0.10", PublishedNewDb);
        WriteManifest(ChannelDir(repo, 1), 1, "1.0.10", PublishedNewDb, digest: TestDigest.Sha256Digest(OldDb));
        WriteEndpoint(AssetsDir(repo), "1.0.10", PublishedNewDb);
        using var service = new DataPublishService(NewSource(PublishedNewDb), repo);

        var comparison = await service.CompareAsync();

        Assert.False(comparison.DbChanged);
        Assert.True(comparison.ManifestNeedsRepair);
        Assert.Contains("digest", comparison.ManifestDriftReason);
        Assert.True(comparison.HasAnyChanges, "a manifest CI rejects must leave something to publish");

        var published = await service.PublishAsync(comparison, "1.0.11");

        Assert.True(published.Success, published.ErrorMessage);
        var manifest = ReadManifest(ChannelDir(repo, 1));
        Assert.Equal(TestDigest.Sha256Digest(PublishedNewDb), manifest.Database.Digest);
        Assert.Equal("1.0.10", manifest.Version); // repair, not a new release
        Assert.False((await service.CompareAsync()).HasAnyChanges);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("unreadable")]
    [InlineData("size")]
    [InlineData("version")]
    [InlineData("format")]
    [InlineData("schema")]
    [InlineData("no-digest")]
    [InlineData("no-version")]
    [InlineData("stamp")]
    public async Task Every_way_the_manifest_can_stop_matching_is_publishable(string drift)
    {
        var repo = NewRepo();
        var channel = ChannelDir(repo, 1);
        WritePublishedChannel(channel, 1, "1.0.10", PublishedNewDb);
        WriteEndpoint(AssetsDir(repo), "1.0.10", PublishedNewDb);

        switch (drift)
        {
            case "missing":
                File.Delete(Path.Combine(channel, ManifestFile));
                break;
            case "unreadable":
                await File.WriteAllTextAsync(Path.Combine(channel, ManifestFile), "{ not json");
                break;
            case "size":
                WriteManifest(channel, 1, "1.0.10", PublishedNewDb, size: PublishedNewDb.LongLength + 1);
                break;
            case "version":
                WriteManifest(channel, 1, "0.9.0", PublishedNewDb);
                break;
            case "format":
                WriteManifest(channel, 7, "1.0.10", PublishedNewDb);
                break;
            case "schema":
                WriteManifest(channel, 1, "1.0.10", PublishedNewDb, schemaVersion: 9);
                break;
            case "no-digest":
                WriteManifest(channel, 1, "1.0.10", PublishedNewDb, digest: "");
                break;
            case "no-version":
                WriteManifest(channel, 1, null, PublishedNewDb);
                break;
            case "stamp":
                // The manifest describes the database faithfully, but the database
                // declares a data format no client of this endpoint reads.
                WritePublishedChannel(channel, 1, "1.0.10", Stamped(PublishedNewDb, 7));
                break;
        }

        using var service = new DataPublishService(NewSource(PublishedNewDb), repo);

        var comparison = await service.CompareAsync();
        Assert.True(comparison.ManifestNeedsRepair, $"{drift} drift went undetected");
        Assert.False(string.IsNullOrWhiteSpace(comparison.ManifestDriftReason));

        Assert.True((await service.PublishAsync(comparison, "1.0.11")).Success);
        Assert.False((await service.CompareAsync()).HasAnyChanges, $"{drift} drift survived a publish");
    }

    #endregion

    #region Channel index drift

    [Theory]
    [InlineData("missing")]
    [InlineData("unreadable")]
    [InlineData("schema")]
    [InlineData("format")]
    [InlineData("renamed")]
    public async Task Every_way_the_channel_index_can_stop_matching_is_publishable(string drift)
    {
        // data/index.json is the one channel document above the endpoints, and CI guards
        // it the same way it guards the manifest. Without a check here, a drifted index is
        // a red build with nothing to publish: nothing else in the comparison
        // looks at it, so the tool would report the channel as fully healthy.
        var repo = NewRepo();
        var channel = ChannelDir(repo, 1);
        WritePublishedChannel(channel, 1, "1.0.10", PublishedNewDb);
        WriteEndpoint(AssetsDir(repo), "1.0.10", PublishedNewDb);
        WriteIndex(repo, 1);

        switch (drift)
        {
            case "missing":
                File.Delete(IndexPath(repo));
                break;
            case "unreadable":
                await File.WriteAllTextAsync(IndexPath(repo), "{ not json");
                break;
            case "schema":
                WriteIndex(repo, 1, schemaVersion: 9);
                break;
            case "format":
                WriteIndex(repo, 7);
                break;
            case "renamed":
                // The field name is the contract. A renamed pointer deserializes to 0,
                // which is no format at all, so every build polling this channel would
                // read itself as superseded by nothing.
                await File.WriteAllTextAsync(
                    IndexPath(repo),
                    "{\n  \"schemaVersion\": 1,\n  \"currentSchema\": 1\n}\n");
                break;
        }

        using var service = new DataPublishService(NewSource(PublishedNewDb), repo);

        var comparison = await service.CompareAsync();
        // Nothing else in the channel drifted, so the index is what has to carry this
        // publish: without those three, HasAnyChanges below would prove nothing.
        Assert.False(comparison.DbChanged);
        Assert.False(comparison.ManifestNeedsRepair, comparison.ManifestDriftReason);
        Assert.True(comparison.IndexNeedsRepair, $"{drift} drift went undetected");
        Assert.False(string.IsNullOrWhiteSpace(comparison.IndexDriftReason));
        // The gate the operator actually meets: a publish starts only when HasAnyChanges.
        Assert.True(comparison.DbWillPublish);
        Assert.True(comparison.HasAnyChanges, "an index CI rejects must leave something to publish");

        var published = await service.PublishAsync(comparison, "1.0.11");

        Assert.True(published.Success, published.ErrorMessage);
        // Repairing the index republishes bytes the channel already served, so the token
        // that identifies those bytes must not move.
        Assert.Equal("1.0.10", published.NewVersion);
        var repaired = DataChannel.ParseIndex(await File.ReadAllTextAsync(IndexPath(repo)));
        Assert.True(repaired != null, "the repaired index is not readable by the app's index reader");
        Assert.Equal(1, repaired!.CurrentDataFormatVersion);
        Assert.False((await service.CompareAsync()).HasAnyChanges, $"{drift} drift survived a publish");
    }

    [Fact]
    public async Task An_index_naming_the_live_format_is_not_a_change()
    {
        // Keeps the theory above honest: IndexNeedsRepair must not be true by
        // construction, or "a drifted index is publishable" would prove nothing. Compared
        // by parsed fields rather than rendered bytes, so an index committed with the
        // other line ending is still in sync.
        var repo = NewRepo();
        WritePublishedChannel(ChannelDir(repo, 1), 1, "1.0.10", PublishedNewDb);
        WriteEndpoint(AssetsDir(repo), "1.0.10", PublishedNewDb);
        await File.WriteAllTextAsync(
            IndexPath(repo), "{\r\n  \"schemaVersion\": 1,\r\n  \"currentDataFormatVersion\": 1\r\n}\r\n");
        using var service = new DataPublishService(NewSource(PublishedNewDb), repo);

        var comparison = await service.CompareAsync();

        Assert.Null(comparison.IndexDriftReason);
        Assert.False(comparison.IndexNeedsRepair);
        Assert.False(comparison.DbWillPublish);
        Assert.False(comparison.HasAnyChanges);
    }

    [Fact]
    public async Task A_publish_of_new_data_leaves_a_correct_index_byte_for_byte()
    {
        // A checkout with core.autocrlf set has a carriage return on every line. A write of
        // the same content with other line ends made git list a file with an empty diff.
        var repo = NewRepo();
        WritePublishedChannel(ChannelDir(repo, 1), 1, "1.0.10", OldDb);
        await File.WriteAllTextAsync(
            IndexPath(repo), "{\r\n  \"schemaVersion\": 1,\r\n  \"currentDataFormatVersion\": 1\r\n}\r\n");
        var before = await File.ReadAllBytesAsync(IndexPath(repo));
        using var service = new DataPublishService(NewSource(NewDb), repo);

        var comparison = await service.CompareAsync();
        Assert.True(comparison.DbChanged);
        var published = await service.PublishAsync(comparison, "1.0.11");

        Assert.True(published.Success, published.ErrorMessage);
        Assert.Equal(before, await File.ReadAllBytesAsync(IndexPath(repo)));
        Assert.DoesNotContain("data/index.json", published.CopiedFiles);
        // The console prints this count, so it has to name each file that the publish wrote.
        Assert.Equal(
            new[] { "data/v1/tarkov_data.db", "data/v1/manifest.json", "data/v1/db_version.txt" },
            published.CopiedFiles);
        Assert.Equal(3, published.FilesCopied);
    }

    #endregion

    #region Version tokens the app can read

    [Theory]
    [InlineData("1.0 beta")]
    [InlineData("1.0.11 (hotfix)")]
    [InlineData("1.0.11\tfinal")]
    public async Task A_version_token_no_client_can_read_is_publishable_drift(string token)
    {
        // The premise, pinned through the app's own reader: a manifest carrying this token
        // is one every install refuses outright, so the endpoint stops updating the whole
        // fleet and CI goes red. Both endpoint documents agree on the token, so nothing
        // else in the comparison has anything to report.
        var repo = NewRepo();
        var channel = ChannelDir(repo, 1);
        WritePublishedChannel(channel, 1, token, PublishedNewDb);
        WriteEndpoint(AssetsDir(repo), token, PublishedNewDb);
        WriteIndex(repo, 1);

        Assert.Null(DataChannel.ParseManifest(
            await File.ReadAllTextAsync(Path.Combine(channel, ManifestFile))));

        using var service = new DataPublishService(NewSource(PublishedNewDb), repo);

        var comparison = await service.CompareAsync();

        Assert.False(comparison.DbChanged);
        Assert.True(comparison.ManifestNeedsRepair, "a token the app's own reader rejects must be publishable");
        Assert.Contains("no client can read", comparison.ManifestDriftReason);
        Assert.True(comparison.HasAnyChanges);
        // The broken token must not be carried forward, or every repair would republish
        // the same unreadable channel and the tool could never clear itself.
        Assert.Null(comparison.PublishedVersion);
        Assert.Equal("1.0.11", comparison.ResolvePublishVersion("1.0.11"));

        var published = await service.PublishAsync(comparison, "1.0.11");

        Assert.True(published.Success, published.ErrorMessage);
        Assert.Equal("1.0.11", published.NewVersion);
        Assert.Equal("1.0.11", ReadManifest(channel).Version);
        Assert.Equal("1.0.11", await File.ReadAllTextAsync(Path.Combine(channel, VersionFile)));
        Assert.Equal(token, await File.ReadAllTextAsync(Path.Combine(AssetsDir(repo), VersionFile)));
        Assert.False((await service.CompareAsync()).HasAnyChanges);
    }

    [Fact]
    public async Task A_publish_refuses_a_token_the_app_cannot_read()
    {
        // The command line takes the token as free text, so this is one keystroke away.
        // Writing it would leave a manifest the app's reader rejects: every install stops
        // updating, CI goes red, and the tool would then report the channel it had just
        // written as healthy, with no way out of the tool.
        var repo = NewRepo();
        var channel = ChannelDir(repo, 1);
        WritePublishedChannel(channel, 1, "1.0.10", OldDb);
        WriteEndpoint(AssetsDir(repo), "1.0.10", OldDb);
        WriteIndex(repo, 1);
        var source = NewSource(NewDb);
        using var service = new DataPublishService(source, repo);

        var comparison = await service.CompareAsync();
        Assert.True(comparison.DbChanged, "the requested token is only used when the database is replaced");
        var sourceBefore = SourceBytes(source);

        var published = await service.PublishAsync(comparison, "1.0 beta");

        Assert.False(published.Success);
        Assert.Contains("not a version token", published.ErrorMessage);
        Assert.Contains("1.0 beta", published.ErrorMessage);
        // Refused before the first byte: nothing copied, and even the source database is
        // left unstamped, so the tree is exactly the one the publish started with.
        Assert.Empty(published.CopiedFiles);
        Assert.Equal(sourceBefore, SourceBytes(source));
        Assert.Equal(OldDb, await File.ReadAllBytesAsync(Path.Combine(channel, DatabaseFile)));
        Assert.Equal("1.0.10", await File.ReadAllTextAsync(Path.Combine(channel, VersionFile)));

        // And a token the app can read still publishes, so the refusal is about the token
        // rather than about this comparison.
        Assert.True((await service.PublishAsync(comparison, "1.0.11")).Success);
        Assert.Equal("1.0.11", ReadManifest(channel).Version);
    }

    [Theory]
    [InlineData("1.0.11")]
    [InlineData("2026.7.0-rc.1+build.5")]
    [InlineData("1.0 beta")]
    [InlineData("1.0.11\n2.0.0")]
    [InlineData("../v2/1.0.0")]
    public async Task A_token_the_editor_publishes_is_a_token_the_app_can_read(string token)
    {
        // The two allowlists live in projects that cannot reference each other, so this is
        // what keeps them one rule: whatever the editor agrees to write, the app's reader
        // has to accept, and whatever the editor refuses, the reader has to reject. A copy
        // that learns a rule the other never hears about is how the channel breaks.
        var repo = NewRepo();
        var channel = ChannelDir(repo, 1);
        WritePublishedChannel(channel, 1, "1.0.10", OldDb);
        WriteEndpoint(AssetsDir(repo), "1.0.10", OldDb);
        WriteIndex(repo, 1);
        using var service = new DataPublishService(NewSource(NewDb), repo);

        var comparison = await service.CompareAsync();
        Assert.True(comparison.DbChanged);

        var published = await service.PublishAsync(comparison, token);

        Assert.Equal(DataChannel.IsBareVersionToken(token), published.Success);
        if (published.Success)
        {
            // ReadManifest goes through the app's reader, so an accepted token is proven
            // readable rather than merely written.
            Assert.Equal(token, ReadManifest(channel).Version);
        }
    }

    #endregion

    #region No source database

    [Fact]
    public async Task A_publish_with_no_database_at_either_end_is_refused_before_it_writes_anything()
    {
        // An empty format directory (which a format bump creates) plus a source
        // without a database. The manifest step hashes the endpoint database, so this
        // publish cannot finish; failing at the end used to leave icons copied, no
        // manifest, no version stamp and no index.
        var repo = NewRepo();
        Directory.CreateDirectory(ChannelDir(repo, 1));
        var source = NewSource(null);
        WriteMapConfig(repo, "{\"maps\":[]}");
        using var service = new DataPublishService(source, repo);

        var comparison = await service.CompareAsync();

        Assert.False(comparison.Success);
        Assert.Contains("No database to publish", comparison.ErrorMessage);

        // Driven past the comparison with work queued that a publish would otherwise copy
        // first, the publish still refuses before touching the tree.
        var forced = new DataPublishService.ComparisonResult
        {
            Success = true,
            LiveDataFormatVersion = 1,
            ChannelDirPath = ChannelDir(repo, 1),
            DbExists = false,
            MapConfigsChanged = true,
        };
        var published = await service.PublishAsync(forced, "1.0.11");

        Assert.False(published.Success);
        Assert.Contains("No database to publish", published.ErrorMessage);
        // One rule, one wording: the comparison and the publish must not be able to
        // explain the same refusal differently.
        Assert.Equal(comparison.ErrorMessage, published.ErrorMessage);
        Assert.Empty(published.CopiedFiles);
        Assert.False(File.Exists(Path.Combine(ChannelDir(repo, 1), ManifestFile)));
        Assert.False(File.Exists(Path.Combine(ChannelDir(repo, 1), VersionFile)));
        Assert.False(File.Exists(IndexPath(repo)));
        Assert.Equal("{}", File.ReadAllText(Path.Combine(AssetsDir(repo), "DB", "Data", "map_configs.json")));
    }

    [Fact]
    public async Task A_source_without_a_database_can_still_repair_the_endpoint_documents()
    {
        // The endpoint already holds a database, so the documents that describe it can be
        // rewritten from it. Nothing reaches for a source database that is not there.
        var repo = NewRepo();
        var channel = ChannelDir(repo, 1);
        WriteEndpoint(channel, "1.0.10", PublishedNewDb);
        WriteEndpoint(AssetsDir(repo), "1.0.10", PublishedNewDb);
        using var service = new DataPublishService(NewSource(null), repo);

        var comparison = await service.CompareAsync();

        Assert.True(comparison.Success);
        Assert.False(comparison.DbExists);
        Assert.False(comparison.DbChanged);
        Assert.True(comparison.ManifestNeedsRepair);
        var published = await service.PublishAsync(comparison, "1.0.11");

        Assert.True(published.Success, published.ErrorMessage);
        Assert.Equal(TestDigest.Sha256Digest(PublishedNewDb), ReadManifest(channel).Database.Digest);
        Assert.Equal(PublishedNewDb, await File.ReadAllBytesAsync(Path.Combine(channel, DatabaseFile)));
        Assert.Equal("1.0.10", await File.ReadAllTextAsync(Path.Combine(channel, VersionFile)));
    }

    [Fact]
    public async Task A_publish_without_a_source_stamps_the_endpoint_database()
    {
        // The endpoint copy is the database this publish describes, so it is the one that
        // has to carry the data format stamp. The app refuses a payload without one, on
        // the stated grounds that every publish writes one before hashing, so leaving it
        // unstamped makes every install re-fetch the whole payload hourly forever while
        // the tool reports nothing to publish.
        var repo = NewRepo();
        var channel = ChannelDir(repo, 1);
        var unstamped = NewDb;
        WritePublishedChannel(channel, 1, "1.0.10", unstamped);
        WriteEndpoint(AssetsDir(repo), "1.0.10", unstamped);
        using var service = new DataPublishService(NewSource(null), repo);

        var comparison = await service.CompareAsync();

        Assert.True(comparison.Success, comparison.ErrorMessage);
        Assert.False(comparison.DbExists);
        Assert.True(comparison.ManifestNeedsRepair, "an unstamped endpoint database is a payload every client refuses");
        Assert.Contains("data format stamp", comparison.ManifestDriftReason);
        Assert.True(comparison.HasAnyChanges);

        var published = await service.PublishAsync(comparison, "1.0.11");

        Assert.True(published.Success, published.ErrorMessage);
        var channelDb = Path.Combine(channel, DatabaseFile);
        Assert.Equal(1, TestSqlite.ReadDataFormatStamp(channelDb));
        // Stamping rewrites the file, so the manifest has to describe the stamped bytes
        // rather than the ones that were there when the comparison ran.
        var publishedBytes = await File.ReadAllBytesAsync(channelDb);
        Assert.Equal(TestDigest.Sha256Digest(publishedBytes), ReadManifest(channel).Database.Digest);
        Assert.Equal(publishedBytes.LongLength, ReadManifest(channel).Database.Size);
        Assert.Equal("1.0.10", published.NewVersion); // a repair, not a new release
        Assert.False((await service.CompareAsync()).HasAnyChanges, "the stamped endpoint is fully described");
    }

    #endregion

    #region Unusable source databases

    [Fact]
    public async Task A_source_that_is_not_a_database_fails_the_comparison()
    {
        var repo = NewRepo();
        WritePublishedChannel(ChannelDir(repo, 1), 1, "1.0.10", PublishedNewDb);
        WriteEndpoint(AssetsDir(repo), "1.0.10", PublishedNewDb);
        var source = NewSource(null);
        await File.WriteAllTextAsync(Path.Combine(source, DatabaseFile), "this is not a database");
        using var service = new DataPublishService(source, repo);

        var comparison = await service.CompareAsync();

        Assert.False(comparison.Success);
        Assert.Contains("not a database SQLite can open", comparison.ErrorMessage);
        Assert.Contains("Rebuild the database", comparison.ErrorMessage);
    }

    [Fact]
    public async Task A_source_held_by_another_writer_says_so_instead_of_blaming_the_data()
    {
        // The editor can be open on this very database, so a lock is
        // routine and transient. Telling the operator to rebuild a perfectly good database
        // is the wrong remedy for it.
        var repo = NewRepo();
        WritePublishedChannel(ChannelDir(repo, 1), 1, "1.0.10", OldDb);
        WriteEndpoint(AssetsDir(repo), "1.0.10", OldDb);
        var source = NewSource(NewDb);
        using var service = new DataPublishService(source, repo);

        var comparison = await service.CompareAsync();
        Assert.True(comparison.Success, comparison.ErrorMessage);
        Assert.True(comparison.DbChanged);

        // Hold a write transaction open across the publish, which is what the stamp needs.
        await using var writer = new SqliteConnection($"Data Source={Path.Combine(source, DatabaseFile)}");
        await writer.OpenAsync();
        await using (var begin = writer.CreateCommand())
        {
            begin.CommandText = "BEGIN EXCLUSIVE";
            await begin.ExecuteNonQueryAsync();
        }

        var published = await service.PublishAsync(comparison, "1.0.11");

        Assert.False(published.Success);
        Assert.Contains("in use by another connection", published.ErrorMessage);
        Assert.Contains("run the step 'compare' or 'publish' again", published.ErrorMessage);
        Assert.DoesNotContain("Rebuild the database", published.ErrorMessage);
        // Refused before it wrote anything, so the endpoint still serves what it did.
        Assert.Equal(OldDb, await File.ReadAllBytesAsync(Path.Combine(ChannelDir(repo, 1), DatabaseFile)));
        Assert.Equal("1.0.10", await File.ReadAllTextAsync(Path.Combine(ChannelDir(repo, 1), VersionFile)));
    }

    /// <summary>
    /// A database whose rows all carry the number of the transaction that wrote them last. It
    /// is 16 MB with one row on each page, so a commit rewrites the whole file, and a copy takes
    /// long enough for a commit to land inside.
    /// </summary>
    private static byte[] NewGenerationDatabase() => TestSqlite.BuildDatabase(
        "PRAGMA user_version = 1;"
        + "CREATE TABLE Generation (Id INTEGER PRIMARY KEY, Number INTEGER NOT NULL, Padding TEXT NOT NULL);"
        + "WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 4000) "
        + "INSERT INTO Generation SELECT i, 0, printf('%.3600c', 'p') FROM n;");

    private static List<long> GenerationsIn(string databasePath)
    {
        using var connection = new SqliteConnection($"Data Source={databasePath};Mode=ReadOnly;Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT DISTINCT Number FROM Generation ORDER BY Number";
        using var reader = command.ExecuteReader();
        var generations = new List<long>();
        while (reader.Read()) generations.Add(reader.GetInt64(0));
        return generations;
    }

    [Fact]
    public async Task A_publish_beside_a_program_that_commits_holds_rows_of_one_transaction()
    {
        // The editor can be open on the work database in another window. A copy that a commit
        // interrupts holds pages of two transactions, and its digest still matches.
        var repo = NewRepo();
        WritePublishedChannel(ChannelDir(repo, 1), 1, "1.0.10", OldDb);
        var source = NewSource(NewGenerationDatabase());
        using var service = new DataPublishService(source, repo);
        var comparison = await service.CompareAsync();
        Assert.True(comparison.Success, comparison.ErrorMessage);

        using var stop = new CancellationTokenSource();
        var writer = Task.Run(async () =>
        {
            var commits = 0;
            await using var connection = new SqliteConnection(
                $"Data Source={Path.Combine(source, DatabaseFile)};Pooling=False");
            await connection.OpenAsync();
            // The journal stays off the disk, so most of a commit is the write to the database.
            // That is the part that a copy can meet.
            await using (var settings = connection.CreateCommand())
            {
                settings.CommandText = "PRAGMA journal_mode = MEMORY; PRAGMA synchronous = OFF;";
                await settings.ExecuteNonQueryAsync();
            }

            while (!stop.IsCancellationRequested)
            {
                await using var command = connection.CreateCommand();
                command.CommandText = "BEGIN IMMEDIATE; UPDATE Generation SET Number = Number + 1; COMMIT;";
                await command.ExecuteNonQueryAsync();
                commits++;
                await Task.Delay(5);
            }

            return commits;
        });

        var published = new List<(DataPublishService.PublishResult Result, List<long> Generations)>();
        try
        {
            for (var run = 0; run < 12; run++)
            {
                var result = await service.PublishAsync(comparison, "1.0.11");
                published.Add((result, GenerationsIn(Path.Combine(ChannelDir(repo, 1), DatabaseFile))));
            }
        }
        finally
        {
            stop.Cancel();
        }

        Assert.True(await writer > 1, "the other program committed nothing, so this tested nothing");
        Assert.All(published, publish =>
        {
            Assert.True(publish.Result.Success, publish.Result.ErrorMessage);
            Assert.Single(publish.Generations);
        });
    }

    [Theory]
    [InlineData("Checking publish constraints...")]
    [InlineData("Copying database...")]
    public async Task No_program_can_commit_to_the_source_while_a_publish_checks_and_copies_it(string step)
    {
        var repo = NewRepo();
        WritePublishedChannel(ChannelDir(repo, 1), 1, "1.0.10", OldDb);
        var source = NewSource(PublishedNewDb);
        using var service = new DataPublishService(source, repo);
        var comparison = await service.CompareAsync();

        // Open and idle before the publish starts, as an editor window is.
        await using var editor = new SqliteConnection(
            $"Data Source={Path.Combine(source, DatabaseFile)};Pooling=False;Default Timeout=1");
        await editor.OpenAsync();
        int Commit()
        {
            using var command = editor.CreateCommand();
            command.CommandText = "INSERT INTO Marker VALUES ('edited')";
            try
            {
                command.ExecuteNonQuery();
                return 0;
            }
            catch (SqliteException ex)
            {
                return ex.SqliteErrorCode;
            }
        }

        int? duringThePublish = null;
        var published = await service.PublishAsync(comparison, "1.0.11", message =>
        {
            if (message == step) duringThePublish = Commit();
        });

        Assert.Equal(5, duringThePublish); // SQLITE_BUSY
        Assert.True(published.Success, published.ErrorMessage);
        Assert.Equal(PublishedNewDb, await File.ReadAllBytesAsync(Path.Combine(ChannelDir(repo, 1), DatabaseFile)));
        // The publish lets the database go when it is done.
        Assert.Equal(0, Commit());
    }

    [Theory]
    // Another program still has the database open, so its newest rows are only in the -wal file.
    [InlineData(true)]
    // The program closed it, and SQLite moved the rows into the database.
    [InlineData(false)]
    public async Task A_source_in_WAL_mode_is_refused_with_the_way_out(bool open)
    {
        var repo = NewRepo();
        WritePublishedChannel(ChannelDir(repo, 1), 1, "1.0.10", OldDb);
        var source = NewSource(PublishedNewDb);
        var database = Path.Combine(source, DatabaseFile);
        using var service = new DataPublishService(source, repo);
        var beforeTheSwitch = await service.CompareAsync();
        Assert.True(beforeTheSwitch.Success, beforeTheSwitch.ErrorMessage);

        await using (var tool = new SqliteConnection($"Data Source={database};Pooling=False"))
        {
            await tool.OpenAsync();
            await using var command = tool.CreateCommand();
            command.CommandText = "PRAGMA journal_mode = WAL; INSERT INTO Marker VALUES ('edited');";
            await command.ExecuteNonQueryAsync();
            if (!open) await tool.CloseAsync();

            var comparison = await service.CompareAsync();
            // A comparison from before the switch must not let the publish through either.
            var published = await service.PublishAsync(beforeTheSwitch, "1.0.11");

            Assert.False(comparison.Success);
            Assert.False(published.Success);
            Assert.All(new[] { comparison.ErrorMessage, published.ErrorMessage }, message =>
            {
                Assert.Contains("WAL mode", message);
                Assert.Contains("PRAGMA journal_mode = DELETE", message);
            });
        }

        Assert.Equal(OldDb, await File.ReadAllBytesAsync(Path.Combine(ChannelDir(repo, 1), DatabaseFile)));

        // The way out that the message names.
        TestSqlite.BuildDatabaseAt(database, "PRAGMA journal_mode = DELETE;");
        var after = await service.CompareAsync();
        Assert.True(after.Success, after.ErrorMessage);
    }

    [Fact]
    public async Task A_publish_of_a_comparison_without_a_channel_names_the_step_to_run_again()
    {
        using var service = new DataPublishService(NewSource(NewDb), NewRepo());

        var published = await service.PublishAsync(new DataPublishService.ComparisonResult(), "1.0.11");

        Assert.False(published.Success);
        Assert.Contains("run the step 'compare' again", published.ErrorMessage);
    }

    #endregion

    #region Publishing a later format

    [Fact]
    public async Task Publishing_a_later_schema_leaves_the_superseded_endpoints_alone()
    {
        // Once schema 2 is live, schema 1 and the legacy Assets endpoint are history: a publish
        // must not touch either, or builds pinned to 1 would be handed data built for 2.
        var repo = NewRepo();
        WriteEndpoint(ChannelDir(repo, 1), "1.0.10", OldDb);
        WriteEndpoint(AssetsDir(repo), "1.0.10", OldDb);
        WriteEndpoint(ChannelDir(repo, 2), "2.0.0", OldDb);
        var source = NewSource(NewDb);
        using var service = new DataPublishService(source, repo);

        var comparison = await service.CompareAsync();
        Assert.Equal(2, comparison.LiveDataFormatVersion);

        var published = await service.PublishAsync(comparison, "2.0.1");

        Assert.True(published.Success, published.ErrorMessage);
        Assert.Equal(SourceBytes(source), await File.ReadAllBytesAsync(Path.Combine(ChannelDir(repo, 2), DatabaseFile)));
        Assert.Equal("2.0.1", await File.ReadAllTextAsync(Path.Combine(ChannelDir(repo, 2), VersionFile)));
        Assert.Equal(2, ReadManifest(ChannelDir(repo, 2)).DataFormatVersion);

        // Superseded endpoints are history: byte for byte, nothing about v1 moves. This
        // is what lets a left-behind build keep serving its last compatible data, and
        // why the index rather than an edit here is how it learns it was left behind.
        Assert.Equal(OldDb, await File.ReadAllBytesAsync(Path.Combine(ChannelDir(repo, 1), DatabaseFile)));
        Assert.Equal("1.0.10", await File.ReadAllTextAsync(Path.Combine(ChannelDir(repo, 1), VersionFile)));
        Assert.Equal(OldDb, await File.ReadAllBytesAsync(Path.Combine(AssetsDir(repo), DatabaseFile)));
        Assert.Equal("1.0.10", await File.ReadAllTextAsync(Path.Combine(AssetsDir(repo), VersionFile)));

        // And the index now names the new schema, which is the only thing that changed
        // outside data/v2.
        var index = DataChannel.ParseIndex(
            await File.ReadAllTextAsync(IndexPath(repo)));
        Assert.Equal(2, index!.CurrentDataFormatVersion);
    }

    #endregion

    #region Asset groups

    /// <summary>Writes one file into an asset folder, creating the folder if it is not there.</summary>
    private static void WriteAsset(string dir, string fileName, string content)
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, fileName), content);
    }

    // Where each asset group lives on either side. Spelled out here rather than derived
    // from the service, so a test cannot follow the service into a wrong folder.
    // The map files are tracked files of the repository, and the icons come from the source.
    private static string MapSvgSource(string repoRoot) => Path.Combine(repoRoot, "TarkovDBEditor", "Resources", "Maps");
    private static string MapSvgTarget(string repoRoot) => Path.Combine(AssetsDir(repoRoot), "DB", "Maps");
    private static string MarkerIconSource(string repoRoot) => Path.Combine(repoRoot, "TarkovDBEditor", "Resources", "Icons");
    private static string MarkerIconTarget(string repoRoot) => Path.Combine(AssetsDir(repoRoot), "DB", "Icons");
    private static string ItemIconSource(string sourceDir) => Path.Combine(sourceDir, "wiki_data", "icons");
    private static string ItemIconTarget(string repoRoot) => Path.Combine(AssetsDir(repoRoot), "icons");
    private static string HideoutIconSource(string sourceDir) => Path.Combine(sourceDir, "icons", "hideout");
    private static string HideoutIconTarget(string repoRoot) => Path.Combine(AssetsDir(repoRoot), "icons", "hideout");

    /// <summary>
    /// A repository whose database endpoint has nothing to publish, so the asset groups
    /// are the only thing a comparison can find. Returns the source to write assets
    /// into.
    /// </summary>
    private string PublishedRepoWithSource(string repo)
    {
        WritePublishedChannel(ChannelDir(repo, 1), 1, "1.0.10", PublishedNewDb);
        WriteEndpoint(AssetsDir(repo), "1.0.10", PublishedNewDb);
        WriteIndex(repo, 1);
        return NewSource(PublishedNewDb);
    }

    /// <summary>
    /// <see cref="PublishedRepoWithSource"/> for a database that holds the named items. An item
    /// icon publishes only when its item is in the database.
    /// </summary>
    private string PublishedRepoWithItems(string repo, params string[] itemIds)
    {
        var database = WithItems(PublishedNewDb, itemIds);
        WritePublishedChannel(ChannelDir(repo, 1), 1, "1.0.10", database);
        WriteEndpoint(AssetsDir(repo), "1.0.10", database);
        WriteIndex(repo, 1);
        return NewSource(database);
    }

    private static byte[] WithItems(byte[] database, params string[] itemIds) => TestSqlite.BuildDatabase(
        "CREATE TABLE Items (Id TEXT PRIMARY KEY, Name TEXT NOT NULL);"
            + string.Concat(itemIds.Select(id => $"INSERT INTO Items VALUES ('{id}', 'Item {id}');")),
        seed: database);

    [Fact]
    public async Task An_asset_group_counts_what_is_added_updated_and_unchanged()
    {
        var repo = NewRepo();
        var source = PublishedRepoWithSource(repo);
        var svgSource = MapSvgSource(repo);
        var svgTarget = MapSvgTarget(repo);

        WriteAsset(svgSource, "added.svg", "<svg>new</svg>");
        // Different length, so the size check alone decides this one.
        WriteAsset(svgSource, "resized.svg", "<svg>a much longer map than the published one</svg>");
        WriteAsset(svgTarget, "resized.svg", "<svg>old</svg>");
        // Same length, different bytes: only the hash tells these apart, and a comparison
        // that stopped at the size would publish nothing for a map that really changed.
        WriteAsset(svgSource, "rewritten.svg", "<svg>aaaa</svg>");
        WriteAsset(svgTarget, "rewritten.svg", "<svg>bbbb</svg>");
        WriteAsset(svgSource, "unchanged.svg", "<svg>same</svg>");
        WriteAsset(svgTarget, "unchanged.svg", "<svg>same</svg>");
        // Neither of these belongs to the group: one is not the group's file type, and the
        // other exists only on the target side, where this tool never deletes.
        WriteAsset(svgSource, "notes.txt", "not a map");
        WriteAsset(svgTarget, "retired.svg", "<svg>gone</svg>");

        using var service = new DataPublishService(source, repo);
        var comparison = await service.CompareAsync();

        Assert.True(comparison.Success, comparison.ErrorMessage);
        Assert.Equal(1, comparison.MapSvg.Added);
        Assert.Equal(2, comparison.MapSvg.Updated);
        Assert.Equal(1, comparison.MapSvg.Unchanged);
        // Unchanged files are counted but deliberately not listed, and the list is what a
        // publish copies from, so an unchanged file in it would be a needless rewrite.
        Assert.Equal(
            new[] { "added.svg", "resized.svg", "rewritten.svg" },
            comparison.MapSvg.Changes.Select(c => c.FileName).OrderBy(name => name, StringComparer.Ordinal));
        Assert.Equal(
            DataPublishService.ChangeType.Added,
            comparison.MapSvg.Changes.Single(c => c.FileName == "added.svg").Type);
        Assert.All(
            comparison.MapSvg.Changes.Where(c => c.FileName != "added.svg"),
            change => Assert.Equal(DataPublishService.ChangeType.Updated, change.Type));
        // The database endpoint is fully published here, so the asset group is the whole
        // answer: one count per changed file, and nothing for the unchanged one.
        Assert.True(comparison.HasAnyChanges);
        Assert.Equal(3, comparison.TotalChanges);
    }

    [Fact]
    public async Task Each_asset_group_reads_its_own_folder_and_file_type()
    {
        // One added file per group, each with a sibling of the wrong type beside it: a
        // group that read another group's folder, or dropped its pattern, would count more
        // than one.
        var repo = NewRepo();
        var source = PublishedRepoWithItems(repo, "item");

        WriteAsset(MapSvgSource(repo), "map.svg", "<svg/>");
        WriteAsset(MapSvgSource(repo), "map.png", "not a map");
        WriteAsset(MarkerIconSource(repo), "marker.webp", "marker");
        WriteAsset(MarkerIconSource(repo), "marker.png", "not a marker icon");
        WriteAsset(ItemIconSource(source), "item.png", "item");
        WriteAsset(ItemIconSource(source), "item.webp", "not an item icon");
        WriteAsset(HideoutIconSource(source), "station.png", "station");
        WriteAsset(HideoutIconSource(source), "station.svg", "not a hideout icon");

        using var service = new DataPublishService(source, repo);
        var comparison = await service.CompareAsync();

        Assert.True(comparison.Success, comparison.ErrorMessage);
        Assert.Equal(1, comparison.MapSvg.Added);
        Assert.Equal(1, comparison.MarkerIcon.Added);
        Assert.Equal(1, comparison.ItemIcon.Added);
        Assert.Equal(1, comparison.HideoutIcon.Added);
        Assert.Equal(new[] { "map.svg" }, comparison.MapSvg.Changes.Select(c => c.FileName));
        Assert.Equal(new[] { "marker.webp" }, comparison.MarkerIcon.Changes.Select(c => c.FileName));
        Assert.Equal(new[] { "item.png" }, comparison.ItemIcon.Changes.Select(c => c.FileName));
        Assert.Equal(new[] { "station.png" }, comparison.HideoutIcon.Changes.Select(c => c.FileName));
        Assert.Equal(4, comparison.TotalChanges);
    }

    [Fact]
    public async Task An_icon_group_whose_source_folder_is_missing_counts_nothing()
    {
        // The work directory legitimately has no folder for an icon group until the step that
        // fills it has run once. That is nothing to publish, not a comparison failure and not a
        // change.
        var repo = NewRepo();
        var source = PublishedRepoWithSource(repo);

        using var service = new DataPublishService(source, repo);
        var comparison = await service.CompareAsync();

        Assert.True(comparison.Success, comparison.ErrorMessage);
        foreach (var group in new[] { comparison.ItemIcon, comparison.HideoutIcon })
        {
            Assert.Equal((0, 0, 0), (group.Added, group.Updated, group.Unchanged));
            Assert.Empty(group.Changes);
        }
        Assert.False(comparison.HasAnyChanges);
        Assert.Equal(0, comparison.TotalChanges);
    }

    [Theory]
    [InlineData("Maps")]
    [InlineData("Icons")]
    [InlineData("Data/map_configs.json")]
    public async Task A_missing_map_source_of_the_repository_fails_the_comparison(string source)
    {
        // These files are tracked and no step writes them, so a missing one is a wrong path. A
        // comparison that counts nothing would report edited map files as unchanged.
        var repo = NewRepo();
        var work = PublishedRepoWithSource(repo);
        var path = Path.Combine(new[] { repo, "TarkovDBEditor", "Resources" }.Concat(source.Split('/')).ToArray());
        if (Directory.Exists(path)) Directory.Delete(path);
        else File.Delete(path);

        using var service = new DataPublishService(work, repo);
        var comparison = await service.CompareAsync();

        Assert.False(comparison.Success);
        Assert.Contains($"missing in the repository: {path}", comparison.ErrorMessage);
    }

    [Fact]
    public async Task A_publish_copies_the_changed_asset_files_and_leaves_the_rest_alone()
    {
        var repo = NewRepo();
        var source = PublishedRepoWithSource(repo);

        WriteAsset(MapSvgSource(repo), "added.svg", "<svg>new</svg>");
        WriteAsset(MapSvgSource(repo), "updated.svg", "<svg>rewritten</svg>");
        WriteAsset(MapSvgTarget(repo), "updated.svg", "<svg>old</svg>");
        WriteAsset(MapSvgSource(repo), "unchanged.svg", "<svg>same</svg>");
        WriteAsset(MapSvgTarget(repo), "unchanged.svg", "<svg>same</svg>");
        WriteAsset(MarkerIconSource(repo), "marker.webp", "marker");
        WriteAsset(HideoutIconSource(source), "station.png", "station");

        using var service = new DataPublishService(source, repo);
        var comparison = await service.CompareAsync();
        var published = await service.PublishAsync(comparison, "1.0.11");

        Assert.True(published.Success, published.ErrorMessage);
        Assert.Equal("<svg>new</svg>", await File.ReadAllTextAsync(Path.Combine(MapSvgTarget(repo), "added.svg")));
        Assert.Equal("<svg>rewritten</svg>", await File.ReadAllTextAsync(Path.Combine(MapSvgTarget(repo), "updated.svg")));
        Assert.Equal("marker", await File.ReadAllTextAsync(Path.Combine(MarkerIconTarget(repo), "marker.webp")));
        Assert.Equal("station", await File.ReadAllTextAsync(Path.Combine(HideoutIconTarget(repo), "station.png")));
        // Only the changed files are copied: an unchanged file rewritten anyway would be a
        // needless line in the commit that publishes this.
        Assert.Contains("DB/Maps/added.svg", published.CopiedFiles);
        Assert.Contains("DB/Maps/updated.svg", published.CopiedFiles);
        Assert.DoesNotContain("DB/Maps/unchanged.svg", published.CopiedFiles);
        Assert.Equal(2, published.IconsCopied); // the marker icon and the hideout icon

        // And the tool agrees it is done: nothing pending, in either direction.
        Assert.False((await service.CompareAsync()).HasAnyChanges);
    }

    [Fact]
    public async Task An_item_icon_without_an_item_row_is_left_out_and_named()
    {
        // The refresh removes the row of an item and leaves its icon file. When somebody
        // deletes the icon in the repository, a publish must not bring it back.
        var repo = NewRepo();
        var source = PublishedRepoWithItems(repo, "new", "changed", "same");
        var target = ItemIconTarget(repo);

        WriteAsset(ItemIconSource(source), "new.png", "new");
        WriteAsset(ItemIconSource(source), "changed.png", "rewritten");
        WriteAsset(target, "changed.png", "old");
        WriteAsset(ItemIconSource(source), "same.png", "same");
        WriteAsset(target, "same.png", "same");
        // No item row: one file the repository lacks, one that differs there, one that is equal.
        WriteAsset(ItemIconSource(source), "removed.png", "removed");
        WriteAsset(ItemIconSource(source), "gone-changed.png", "rewritten");
        WriteAsset(target, "gone-changed.png", "old");
        WriteAsset(ItemIconSource(source), "gone-same.png", "same");
        WriteAsset(target, "gone-same.png", "same");

        using var service = new DataPublishService(source, repo);
        var comparison = await service.CompareAsync();

        Assert.True(comparison.Success, comparison.ErrorMessage);
        Assert.Equal(new[] { "gone-changed.png", "removed.png" }, comparison.ItemIconsWithoutItem);
        Assert.Equal((1, 1, 2), (comparison.ItemIcon.Added, comparison.ItemIcon.Updated, comparison.ItemIcon.Unchanged));
        Assert.Equal(2, comparison.TotalChanges);

        var published = await service.PublishAsync(comparison, "1.0.11");

        Assert.True(published.Success, published.ErrorMessage);
        Assert.Equal(2, published.IconsCopied);
        Assert.Equal("new", await File.ReadAllTextAsync(Path.Combine(target, "new.png")));
        Assert.Equal("rewritten", await File.ReadAllTextAsync(Path.Combine(target, "changed.png")));
        Assert.False(File.Exists(Path.Combine(target, "removed.png")));
        Assert.Equal("old", await File.ReadAllTextAsync(Path.Combine(target, "gone-changed.png")));

        // The files that were left out stay named, and they are nothing to publish.
        var afterwards = await service.CompareAsync();
        Assert.False(afterwards.HasAnyChanges);
        Assert.Equal(new[] { "gone-changed.png", "removed.png" }, afterwards.ItemIconsWithoutItem);
    }

    [Fact]
    public async Task The_items_of_the_new_database_decide_which_icons_publish()
    {
        // The published database still has the item that this refresh removed, and it does not
        // have the item that this refresh added yet.
        var repo = NewRepo();
        WritePublishedChannel(ChannelDir(repo, 1), 1, "1.0.10", WithItems(PublishedNewDb, "removed"));
        WriteIndex(repo, 1);
        var source = NewSource(WithItems(PublishedNewDb, "added"));
        WriteAsset(ItemIconSource(source), "removed.png", "removed");
        WriteAsset(ItemIconSource(source), "added.png", "added");

        using var service = new DataPublishService(source, repo);
        var comparison = await service.CompareAsync();

        Assert.True(comparison.Success, comparison.ErrorMessage);
        Assert.Equal(new[] { "added.png" }, comparison.ItemIcon.Changes.Select(c => c.FileName));
        Assert.Equal(new[] { "removed.png" }, comparison.ItemIconsWithoutItem);
    }

    [Fact]
    public async Task Without_a_source_database_the_items_of_the_endpoint_decide()
    {
        var repo = NewRepo();
        WritePublishedChannel(ChannelDir(repo, 1), 1, "1.0.10", WithItems(PublishedNewDb, "kept"));
        WriteIndex(repo, 1);
        var source = NewSource(null);
        WriteAsset(ItemIconSource(source), "kept.png", "kept");
        WriteAsset(ItemIconSource(source), "removed.png", "removed");

        using var service = new DataPublishService(source, repo);
        var comparison = await service.CompareAsync();

        Assert.True(comparison.Success, comparison.ErrorMessage);
        Assert.Equal(new[] { "kept.png" }, comparison.ItemIcon.Changes.Select(c => c.FileName));
        Assert.Equal(new[] { "removed.png" }, comparison.ItemIconsWithoutItem);
    }

    [Fact]
    public async Task Map_files_beside_the_source_database_are_not_read()
    {
        // The build output of the editor holds a copy of these files, and a copy can be older
        // than the tracked files.
        var repo = NewRepo();
        var source = PublishedRepoWithSource(repo);
        WriteAsset(Path.Combine(source, "Resources", "Maps"), "map.svg", "<svg/>");
        WriteAsset(Path.Combine(source, "Resources", "Icons"), "marker.webp", "marker");
        WriteAsset(Path.Combine(source, "Resources", "Data"), "map_configs.json", "{\"maps\":[]}");

        using var service = new DataPublishService(source, repo);

        Assert.False((await service.CompareAsync()).HasAnyChanges);
    }

    #endregion

    #region Republishing under the token the channel already serves

    /// <summary>
    /// <see cref="PublishedNewDb"/> after an editor session that wrote to it and left the
    /// published data exactly as it found it: the row goes in and comes straight back out,
    /// so the rows are identical and the file's bytes are not. That is the shape of a
    /// re-import of unchanged cached data, and it is what makes the tool's byte comparison
    /// report a changed database with nothing new to say. Bumping the version token for it
    /// sends every install in the field after a database it already has.
    /// </summary>
    private byte[] RecommittedNewDb => _recommittedNewDb ??= TestSqlite.BuildDatabase(
        "INSERT INTO Marker VALUES ('scratch'); DELETE FROM Marker WHERE Name = 'scratch';", seed: PublishedNewDb);

    private byte[]? _recommittedNewDb;

    [Fact]
    public async Task Republishing_the_current_bytes_keeps_the_token_the_channel_already_serves()
    {
        var repo = NewRepo();
        var channel = ChannelDir(repo, 1);
        WritePublishedChannel(channel, 1, "1.0.10", PublishedNewDb);
        WriteEndpoint(AssetsDir(repo), "1.0.10", PublishedNewDb);
        WriteIndex(repo, 1);
        var source = NewSource(RecommittedNewDb);
        // The fixture has to be a real byte change, or nothing below is being tested.
        Assert.NotEqual(PublishedNewDb, RecommittedNewDb);

        using var service = new DataPublishService(source, repo);
        var comparison = await service.CompareAsync();

        Assert.True(comparison.Success, comparison.ErrorMessage);
        Assert.True(comparison.DbChanged, "the bytes really did change");

        // The operator requests the token that the channel already serves.
        var published = await service.PublishAsync(comparison, comparison.PublishedVersion!);

        Assert.True(published.Success, published.ErrorMessage);
        Assert.Equal("1.0.10", published.NewVersion);
        // The channel database is rewritten while the legacy endpoint stays frozen.
        Assert.Equal(SourceBytes(source), await File.ReadAllBytesAsync(Path.Combine(channel, DatabaseFile)));
        // And the token every install decides on stays exactly where it was, which is the
        // whole point: no install downloads 6.89 MB of data it already has.
        Assert.Equal("1.0.10", await File.ReadAllTextAsync(Path.Combine(channel, VersionFile)));
        Assert.Equal("1.0.10", await File.ReadAllTextAsync(Path.Combine(AssetsDir(repo), VersionFile)));
        Assert.Equal(PublishedNewDb, await File.ReadAllBytesAsync(Path.Combine(AssetsDir(repo), DatabaseFile)));

        var manifest = ReadManifest(channel);
        Assert.Equal("1.0.10", manifest.Version);
        // The manifest still describes what is actually served, so a fresh install that
        // does download verifies against the bytes now there rather than the old ones.
        Assert.Equal(TestDigest.Sha256Digest(SourceBytes(source)), manifest.Database.Digest);
        Assert.Equal(SourceBytes(source).LongLength, manifest.Database.Size);

        // Nothing left pending: the republish is a complete publish, not a half one.
        Assert.False((await service.CompareAsync()).HasAnyChanges);
    }

    [Fact]
    public void The_requested_token_is_used_only_for_new_data_or_a_channel_without_one()
    {
        // Nothing published anywhere: there is no token to carry forward.
        var firstPublish = new DataPublishService.ComparisonResult { DbChanged = true };
        Assert.Null(firstPublish.PublishedVersion);
        Assert.Equal("1.0.11", firstPublish.ResolvePublishVersion("1.0.11"));

        // The database is not being replaced, so the token is kept whatever is requested.
        var assetsOnly = new DataPublishService.ComparisonResult { CurrentVersion = "1.0.10" };
        Assert.Equal("1.0.10", assetsOnly.ResolvePublishVersion("1.0.11"));

        // New database bytes with a token behind them: both tokens are reachable.
        var newData = new DataPublishService.ComparisonResult { DbChanged = true, CurrentVersion = "1.0.10" };
        Assert.Equal("1.0.11", newData.ResolvePublishVersion("1.0.11"));
        Assert.Equal("1.0.10", newData.ResolvePublishVersion(newData.PublishedVersion!));

        // The manifest's token counts too: a half-applied publish that lost
        // db_version.txt still has a token every install is bookmarked against.
        var versionFileGone = new DataPublishService.ComparisonResult { DbChanged = true, ManifestVersion = "1.0.10" };
        Assert.Equal("1.0.10", versionFileGone.ResolvePublishVersion(versionFileGone.PublishedVersion!));

        // A token no client can read is not one to carry forward.
        var unreadable = new DataPublishService.ComparisonResult { DbChanged = true, CurrentVersion = "1.0 (beta)" };
        Assert.Null(unreadable.PublishedVersion);
    }

    [Fact]
    public void A_group_with_nothing_to_survey_counts_and_lists_nothing()
    {
        var empty = DataPublishService.FileGroupComparison.Empty;

        Assert.Empty(empty.Changes);
        Assert.Equal(0, empty.ChangeCount);
        Assert.False(empty.HasChanges);

        // Unchanged files are counted, but never toward the work a publish has to do.
        var unchangedOnly = new DataPublishService.FileGroupComparison(
            Array.Empty<DataPublishService.FileChangeInfo>(), Added: 0, Updated: 0, Unchanged: 7);
        Assert.False(unchangedOnly.HasChanges);
        Assert.Equal(0, unchangedOnly.ChangeCount);

        var changed = new DataPublishService.FileGroupComparison(
            new[] { new DataPublishService.FileChangeInfo { FileName = "one.svg" } },
            Added: 1, Updated: 2, Unchanged: 4);
        Assert.True(changed.HasChanges);
        Assert.Equal(3, changed.ChangeCount);
    }

    #endregion
}
