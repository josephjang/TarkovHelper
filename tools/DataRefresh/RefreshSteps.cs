using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using TarkovDBEditor.Services;

namespace DataRefresh;

/// <summary>
/// The steps of a data refresh, on one work directory. Each step hands the work directory to the
/// services of the pipeline as their base path, so no step reads or writes data beside the
/// program. Design: docs/decisions/2026-12-27-data-refresh-console.design.md.
/// </summary>
public sealed class RefreshSteps
{
    private const string Prepare = "prepare";
    private const string Fetch = "fetch";
    private const string Refresh = "refresh";
    private const string Hideout = "hideout";
    private const string Compare = "compare";
    private const string Publish = "publish";

    private const string AfterInterruption =
        "If an earlier publish from this work directory stopped halfway, restore data/ and "
        + "TarkovHelper/Assets with git, and run the same command again.";

    /// <summary>Every step, in the order of a complete refresh.</summary>
    public static readonly IReadOnlyList<string> Names =
        new[] { Prepare, Fetch, Refresh, Hideout, Compare, Publish };

    private readonly string _workDirectory;
    private readonly string? _repositoryRoot;
    private readonly string? _version;
    private readonly TextWriter _output;
    private readonly TextWriter _error;

    /// <summary>The downloads of one step report from several threads.</summary>
    private readonly object _writeGate = new();

    /// <param name="repositoryRoot">
    /// Null only when no step of the run needs one, see <see cref="NeedsRepository"/>.
    /// </param>
    /// <param name="version">The version token of the command line, or null without one.</param>
    public RefreshSteps(
        string workDirectory, string? repositoryRoot, string? version, TextWriter output, TextWriter error)
    {
        _workDirectory = workDirectory;
        _repositoryRoot = repositoryRoot;
        _version = version;
        _output = output;
        _error = error;
    }

    private string WikiDataDirectory => Path.Combine(_workDirectory, "wiki_data");
    private string DatabasePath => Path.Combine(_workDirectory, DataPublishService.DatabaseFileName);

    /// <summary>
    /// The digests of the published databases that this work directory builds on, one on each line:
    /// the one that <c>prepare</c> copied, and each one that a publish from here wrote. All of them
    /// stay, because git can put back the files from before a publish.
    /// </summary>
    private string StartDatabaseRecordPath => Path.Combine(_workDirectory, "start_database.sha256");

    private string RepositoryRoot => _repositoryRoot
        ?? throw new InvalidOperationException("This step needs the root of the repository.");

    public static bool NeedsRepository(string step) => step is Prepare or Compare or Publish;

    /// <summary>
    /// Runs the steps in the order given. Returns false at the first step that fails, after it
    /// wrote the whole message of the failure. The later steps do not run.
    /// </summary>
    public async Task<bool> RunAsync(IEnumerable<string> steps)
    {
        foreach (var step in steps)
        {
            try
            {
                await RunStepAsync(step);
            }
            catch (Exception ex)
            {
                lock (_writeGate) _error.WriteLine($"DataRefresh: the step {step} failed.\n{Describe(ex)}");
                return false;
            }
        }

        return true;
    }

    private Task RunStepAsync(string step) => step switch
    {
        Prepare => PrepareAsync(),
        Fetch => FetchAsync(),
        Refresh => RefreshAsync(),
        Hideout => HideoutAsync(),
        Compare => CompareAsync(),
        Publish => PublishAsync(),
        _ => throw new ArgumentOutOfRangeException(nameof(step), step, "Unknown step."),
    };

    #region prepare

    /// <summary>
    /// Copies the published state into the work directory. The database is the last copy, so a
    /// work directory with a database has every icon and the record of its start too, and an
    /// interrupted run can run again.
    /// </summary>
    private async Task PrepareAsync()
    {
        var log = LogOf(Prepare);
        if (File.Exists(DatabasePath))
        {
            throw new StepFailedException(
                $"{DatabasePath} exists already, and it can hold corrections by hand. "
                + "Use another work directory, or delete the file to start again.");
        }

        DeleteSideFilesOfDeletedDatabase(log);

        using var publish = new DataPublishService(_workDirectory, RepositoryRoot);
        var published = publish.LiveDatabasePath
            ?? throw new StepFailedException($"No data/v<N> directory found under {publish.DataChannelPath}.");
        if (!File.Exists(published)) throw new StepFailedException($"The published database is missing: {published}");

        // The way back of a publish: from the published folder to the one that a comparison reads.
        foreach (var icons in publish.IconGroups) CopyIcons(icons.TargetDir, icons.SourceDir, icons.Label, log);

        var unfinished = DatabasePath + ".tmp";
        File.Copy(published, unfinished, overwrite: true);
        // Not appended: a record that is here belongs to a database that somebody deleted.
        await File.WriteAllTextAsync(StartDatabaseRecordPath, await DigestOfAsync(unfinished) + "\n");
        File.Move(unfinished, DatabasePath);
        log($"Copied {published} to {DatabasePath}");
    }

    /// <summary>
    /// A run that was killed leaves the journal of its transaction beside the database. SQLite
    /// would apply the journal of a deleted database to the new copy of the same name.
    /// </summary>
    private void DeleteSideFilesOfDeletedDatabase(Action<string> log)
    {
        foreach (var suffix in new[] { "-journal", "-wal", "-shm" })
        {
            var sideFile = DatabasePath + suffix;
            if (!File.Exists(sideFile)) continue;

            File.Delete(sideFile);
            log($"Deleted {sideFile}, which a deleted database left");
        }
    }

    private static void CopyIcons(string source, string target, string label, Action<string> log)
    {
        // A refresh downloads every icon that it does not find, so a missed copy would not show.
        if (!Directory.Exists(source)) throw new StepFailedException($"The folder of the {label} is missing: {source}");

        var files = Directory.GetFiles(source, "*.png", SearchOption.TopDirectoryOnly);
        log($"Copying {files.Length} {label}...");
        Directory.CreateDirectory(target);
        foreach (var file in files)
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);
    }

    #endregion

    #region fetch, refresh, hideout

    /// <summary>
    /// Fills the caches of the two sources at the same time: they are different hosts and
    /// different files. Both downloads run to their end, and the step then reports each failure.
    /// </summary>
    private async Task FetchAsync()
    {
        var failures = (await Task.WhenAll(FailureOf(CacheGameDataAsync), FailureOf(CrawlWikiQuestsAsync)))
            .OfType<string>()
            .ToList();
        if (failures.Count > 0) throw new StepFailedException(string.Join("\n", failures));
    }

    private static async Task<string?> FailureOf(Func<Task> download)
    {
        try
        {
            await download();
            return null;
        }
        catch (Exception ex)
        {
            return Describe(ex);
        }
    }

    private async Task CacheGameDataAsync()
    {
        var log = LogOf(Fetch);
        using var service = new TarkovDevDataService(WikiDataDirectory);
        var result = await service.CacheAllDataAsync(log);

        var failures = new List<string>();
        foreach (var part in result.Parts)
        {
            if (part.Success)
            {
                log(part.Kept
                    ? $"{part.Name}: unchanged at the source, kept {part.Count}"
                    : $"{part.Name}: {part.Count} cached");
                continue;
            }

            failures.Add($"{part.Name} did not arrive: {part.Error}"
                + (part.Kept ? $" (kept the file of {part.CachedAt:yyyy-MM-dd HH:mm})" : ""));
        }

        // The service keeps the previous file of a part that failed. A refresh from it would mix
        // the data of two days.
        if (failures.Count > 0) throw new StepFailedException(string.Join("\n", failures));
    }

    private async Task CrawlWikiQuestsAsync()
    {
        var log = LogOf(Fetch);
        using var service = new WikiQuestService(WikiDataDirectory);
        await service.LoadCacheAsync();
        var pages = await service.GetAllQuestPagesAsync(log);
        var update = await service.UpdateQuestCacheAsync(pages, log);
        await service.SaveCacheAsync();
        var export = await service.ExportQuestsAsync(Path.Combine(WikiDataDirectory, "wiki_quests.json"), log);
        log($"Quest pages: {export.TotalCount} ({update.NewQuests} new, {update.Updated} updated, "
            + $"{update.UpToDate} up to date, {export.SeasonalCount} seasonal)");
    }

    private async Task RefreshAsync()
    {
        RequireDatabase();
        await RequireQuestsAsync();
        var log = LogOf(Refresh);
        using var service = new RefreshDataService(_workDirectory);
        var result = await service.RefreshDataAsync(DatabasePath, log);
        if (!result.Success) throw new StepFailedException($"{result.ErrorMessage}\nLog: {result.LogPath}");

        log($"Items: {result.ItemsCount} updated");
        log($"Quests: {result.QuestsCount} updated");
        log($"Log: {result.LogPath}");
    }

    private async Task HideoutAsync()
    {
        RequireDatabase();
        var log = LogOf(Hideout);
        using var service = new HideoutDataService(_workDirectory);
        var result = await service.RefreshHideoutDataAsync(DatabasePath, downloadIcons: true, log);
        if (!result.Success) throw new StepFailedException($"{result.ErrorMessage}\nLog: {result.LogPath}");

        log($"Stations: {result.StationsCount}, levels: {result.LevelsCount}");
        log($"Requirements: {result.ItemRequirementsCount} items, {result.StationRequirementsCount} stations, "
            + $"{result.TraderRequirementsCount} traders, {result.SkillRequirementsCount} skills");
        log($"Icons: {result.IconsDownloaded} downloaded, {result.IconsFailed} failed, {result.IconsCached} there already");
        log($"Log: {result.LogPath}");
    }

    #endregion

    #region compare, publish

    private async Task CompareAsync()
    {
        RequireDatabase();
        using var service = new DataPublishService(_workDirectory, RepositoryRoot);
        await CompareAsync(service, LogOf(Compare));
    }

    /// <summary>
    /// Writes the files that the comparison of this same step found, so the comparison is never
    /// older than the publish.
    /// </summary>
    private async Task PublishAsync()
    {
        RequireDatabase();
        var log = LogOf(Publish);
        using var service = new DataPublishService(_workDirectory, RepositoryRoot);
        var comparison = await CompareAsync(service, log);

        // A publish that was killed after its last file did not record its database.
        if (comparison.TargetDbHash != null
            && comparison.TargetDbHash == comparison.SourceDbHash
            && File.Exists(StartDatabaseRecordPath))
        {
            await RecordPublishedDatabaseAsync(comparison);
        }

        if (!comparison.HasAnyChanges) return;

        var problem = await DescribeStartProblemAsync(comparison) ?? DescribeVersionProblem(comparison);
        if (problem != null) throw new StepFailedException(problem);

        // An install compares only the token. The maintainer can keep it on purpose, or repeat an
        // old command line by mistake.
        if (comparison.DbChanged && _version == comparison.PublishedVersion)
        {
            log($"The version stays {_version} although the database changed. "
                + "Installs that have this version do not download the new database.");
        }

        // The rule above leaves the token out only when there is a published one to keep.
        var result = await service.PublishAsync(comparison, _version ?? comparison.PublishedVersion!, log);
        if (!result.Success) throw new StepFailedException(result.ErrorMessage ?? "The publish failed.");

        await RecordPublishedDatabaseAsync(comparison);
        log($"Published version {result.NewVersion}: {result.FilesCopied} files, {result.IconsCopied} icons");
        log("Commit the files of data/ together. A manifest must never describe another database.");
    }

    /// <summary>
    /// Why this work directory must not replace the published database, or null when it may. The
    /// publish replaces the whole file, so it would silently undo every change that somebody
    /// published since this work directory was copied.
    /// </summary>
    private async Task<string?> DescribeStartProblemAsync(DataPublishService.ComparisonResult comparison)
    {
        const string StartAgain =
            $"Nothing was written. Run the step '{Prepare}' in a new work directory, and repeat the later steps "
            + "and the corrections by hand there.";

        if (!File.Exists(StartDatabaseRecordPath))
        {
            return "The work directory has no record of the published database that it started from: "
                + $"{StartDatabaseRecordPath}. A publish could undo changes that were published since then.\n"
                + StartAgain;
        }

        // A new data format has no published database yet, so there is nothing to undo. A publish
        // that stopped halfway leaves the database of this work directory in the channel, and
        // the version rule below handles that state.
        if (comparison.TargetDbHash == null || comparison.TargetDbHash == comparison.SourceDbHash) return null;

        var published = PublishedDatabaseOf(comparison);
        var known = await File.ReadAllLinesAsync(StartDatabaseRecordPath);
        if (known.Contains(await DigestOfAsync(published))) return null;

        return "The published database is not one that this work directory started from or published: "
            + $"{published}. A publish would undo the changes that were published since then.\n"
            + StartAgain + "\n"
            + AfterInterruption;
    }

    private async Task RecordPublishedDatabaseAsync(DataPublishService.ComparisonResult comparison) =>
        await File.AppendAllTextAsync(
            StartDatabaseRecordPath, await DigestOfAsync(PublishedDatabaseOf(comparison)) + "\n");

    private static async Task<string> DigestOfAsync(string path)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream)).ToLowerInvariant();
    }

    private static string PublishedDatabaseOf(DataPublishService.ComparisonResult comparison) =>
        Path.Combine(comparison.ChannelDirPath!, DataPublishService.DatabaseFileName);

    /// <summary>
    /// Why the version token of the command line does not fit what the comparison found, or null
    /// when it fits.
    /// <para>
    /// <see cref="DataPublishService.PublishAsync"/> keeps the published token when the database
    /// did not change. It writes the database first and the manifest last, so a publish that
    /// stopped between them leaves new data under the old token, and a second run would keep that
    /// token. An install compares only the token, so it would never download the data. This check
    /// therefore refuses each token that the publish would not write.
    /// </para>
    /// </summary>
    private string? DescribeVersionProblem(DataPublishService.ComparisonResult comparison)
    {
        if (_version != null && comparison.ResolvePublishVersion(_version) == _version) return null;

        var published = comparison.PublishedVersion;
        if (_version == null && (comparison.DbChanged || published == null))
        {
            return (comparison.DbChanged ? "The database changed" : "The data channel has no version token")
                + ", so the publish needs a version token. Give it with --version <token>.";
        }

        if (comparison.ManifestNeedsRepair)
        {
            return $"The database did not change, but the manifest needs a repair: {comparison.ManifestDriftReason}.\n"
                + AfterInterruption + "\n"
                + $"If {published} is the right version and only the manifest is damaged, "
                + $"publish with --version {published}.";
        }

        if (_version == null) return null;
        return $"The database did not change, so the version stays {published} and cannot become {_version}.\n"
            + AfterInterruption + "\n"
            + $"To publish the other files, give --version {published} or no version.";
    }

    /// <summary>Compares and prints the result. Fails when the comparison fails.</summary>
    private async Task<DataPublishService.ComparisonResult> CompareAsync(
        DataPublishService service, Action<string> log)
    {
        var comparison = await service.CompareAsync(log);
        if (!comparison.Success) throw new StepFailedException(comparison.ErrorMessage ?? "The comparison failed.");

        foreach (var line in Report(comparison)) log(line);
        return comparison;
    }

    private IEnumerable<string> Report(DataPublishService.ComparisonResult comparison)
    {
        var channel = InRepository(comparison.ChannelDirPath!);
        var published = comparison.TargetDbHash == null ? "none" : FormatSize(comparison.TargetDbSize);
        yield return $"Database: {(comparison.DbChanged ? "changed" : "no change")} "
            + $"(work directory {FormatSize(comparison.SourceDbSize)}, {channel} {published})";
        yield return $"Published version: {comparison.PublishedVersion ?? "none"}";
        if (comparison.ManifestNeedsRepair) yield return $"The manifest needs a repair: {comparison.ManifestDriftReason}";
        if (comparison.IndexNeedsRepair) yield return $"The index needs a repair: {comparison.IndexDriftReason}";
        foreach (var file in comparison.EndpointFiles) yield return DescribeFile(file);

        yield return $"Map configuration: {(comparison.MapConfigsChanged ? "changed" : "no change")}";
        if (comparison.MapConfigsChanged) yield return DescribeFile(InRepository(comparison.MapConfigsTargetPath!));

        foreach (var line in ReportGroup("Map drawings", comparison.MapSvg)) yield return line;
        foreach (var line in ReportGroup("Marker icons", comparison.MarkerIcon)) yield return line;
        foreach (var line in ReportGroup("Item icons", comparison.ItemIcon)) yield return line;
        foreach (var name in comparison.ItemIconsWithoutItem)
            yield return $"  left out: {name} (the database has no item for it)";
        foreach (var line in ReportGroup("Hideout icons", comparison.HideoutIcon)) yield return line;

        yield return comparison.HasAnyChanges
            ? $"Changes to publish: {comparison.TotalChanges}"
            : "Nothing to publish.";
    }

    private IEnumerable<string> ReportGroup(string label, DataPublishService.FileGroupComparison group)
    {
        yield return $"{label}: {group.Added} added, {group.Updated} updated, {group.Unchanged} unchanged";
        foreach (var change in group.Changes.OrderBy(change => change.FileName, StringComparer.Ordinal))
            yield return DescribeFile(InRepository(change.TargetPath));
    }

    /// <summary>A path below the root of the repository, as the report prints it.</summary>
    private string InRepository(string path) =>
        Path.GetRelativePath(RepositoryRoot, path).Replace('\\', '/');

    /// <summary>One file that a publish writes, by its path in the repository.</summary>
    private string DescribeFile(string relativePath) =>
        $"  {(File.Exists(Path.Combine(RepositoryRoot, relativePath)) ? "update" : "add")}: {relativePath}";

    private static string FormatSize(long bytes) =>
        (bytes / (1024.0 * 1024.0)).ToString("F1", CultureInfo.InvariantCulture) + " MB";

    #endregion

    /// <summary>
    /// The services accept a missing database. A refresh would then find no previous quest and
    /// give each quest a new key, and a comparison would report no change for a wrong path.
    /// </summary>
    private void RequireDatabase()
    {
        if (File.Exists(DatabasePath)) return;

        throw new StepFailedException(
            $"The work directory has no database: {DatabasePath}. Run the step '{Prepare}' first.");
    }

    /// <summary>
    /// A refresh of a database without quests has the same result as one without a database: each
    /// quest gets a new key. The services accept it, because the tests build a database from
    /// nothing.
    /// </summary>
    private async Task RequireQuestsAsync()
    {
        // Not ReadOnly: a killed run leaves a journal, and SQLite must write to roll it back.
        await using var connection = new SqliteConnection($"Data Source={DatabasePath};Mode=ReadWrite;Pooling=False");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'Quests'";
        if (Convert.ToInt64(await command.ExecuteScalarAsync()) > 0)
        {
            command.CommandText = "SELECT COUNT(*) FROM Quests";
            if (Convert.ToInt64(await command.ExecuteScalarAsync()) > 0) return;
        }

        throw new StepFailedException(
            $"The database has no quests: {DatabasePath}. A refresh would give each quest a new key, and the "
            + "recorded progress of each renamed quest would be lost. Start from the published database: run the "
            + $"step '{Prepare}' in a new work directory.");
    }

    /// <summary>Prints each message as one line with the time and the step.</summary>
    private Action<string> LogOf(string step) => message =>
    {
        lock (_writeGate) _output.WriteLine($"{DateTime.Now:HH:mm:ss} [{step}] {message}");
    };

    /// <summary>The message of a failure and of each failure that caused it.</summary>
    private static string Describe(Exception ex)
    {
        var messages = new List<string>();
        for (var current = ex; current != null; current = current.InnerException)
        {
            if (!messages.Contains(current.Message)) messages.Add(current.Message);
        }

        return string.Join("\n", messages);
    }

    private sealed class StepFailedException : Exception
    {
        public StepFailedException(string message) : base(message) { }
    }
}
