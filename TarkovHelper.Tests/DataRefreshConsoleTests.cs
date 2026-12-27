using System.IO;
using System.Text.Json;
using DataRefresh;
using TarkovDBEditor.Services;

namespace TarkovHelper.Tests;

/// <summary>
/// The console program of a data refresh, on a work directory and a small repository of its own.
/// The steps that download run by hand (see the Test Strategy of
/// 2026-12-27-data-refresh-console.design.md), so nothing here reads a live site.
/// </summary>
public sealed class DataRefreshConsoleTests : IDisposable
{
    private const string PublishedVersion = "1.0.10";
    private const string NewVersion = "1.0.11";

    private readonly TempStoreRoot _temp = new("datarefresh");
    private readonly string _repo;
    private readonly string _work;

    public DataRefreshConsoleTests()
    {
        _repo = NewRepository();
        // Not created here: a step that fails must not create it.
        _work = Path.Combine(_temp.Root, "work");
    }

    public void Dispose() => _temp.Dispose();

    #region Command line

    [Theory]
    [InlineData("Unknown step: comapre", "{work}", "prepare", "comapre")]
    [InlineData("The work directory is missing")]
    [InlineData("The work directory is missing", "--version", "1.0.11")]
    [InlineData("Put the work directory before it", "prepare", "compare")]
    [InlineData("No step is given", "{work}")]
    [InlineData("--version needs a token", "{work}", "prepare", "publish", "--version")]
    [InlineData("--version needs a token", "{work}", "prepare", "--version", "--repo", "{repo}")]
    [InlineData("\"1.3.2 beta\" is not a version token", "{work}", "prepare", "publish", "--version", "1.3.2 beta")]
    [InlineData("\"1.3/2\" is not a version token", "{work}", "prepare", "publish", "--version", "1.3/2")]
    [InlineData("--repo needs a path", "{work}", "prepare", "--repo")]
    [InlineData("Unknown option: --verison", "{work}", "prepare", "--verison", "1.0.11")]
    [InlineData("is not the root of the repository", "{work}", "prepare", "--repo", "{repo}/data")]
    [InlineData("because the path has a semicolon", "{work}/refresh;1.3", "prepare", "compare")]
    // No step of these command lines uses the option.
    [InlineData("\"1.3/2\" is not a version token", "{work}", "prepare", "compare", "--version", "1.3/2")]
    [InlineData("is not the root of the repository", "{work}", "hideout", "--repo", "{repo}/data")]
    [InlineData("is not the root of the repository", "{work}", "fetch", "--repo", "{repo}/data")]
    public async Task A_wrong_command_line_runs_no_step(string message, params string[] args)
    {
        var run = await RunAsync(args
            .Select(arg => arg.Replace("{work}", _work).Replace("{repo}", _repo))
            .ToArray());

        Assert.Equal(2, run.Code);
        Assert.Contains(message, run.Error);
        Assert.Contains("Usage: DataRefresh <work-dir> <step>", run.Error);
        Assert.Equal("", run.Output);
        Assert.False(Directory.Exists(_work), "a step ran");
    }

    [Fact]
    public async Task A_step_that_needs_the_repository_is_refused_outside_of_one()
    {
        var run = await RunInAsync(_temp.NewFolder("elsewhere"), _work, "prepare");

        Assert.Equal(2, run.Code);
        Assert.Contains("No repository found", run.Error);
        Assert.False(Directory.Exists(_work), "a step ran");
    }

    [Fact]
    public async Task A_repository_with_a_semicolon_in_its_path_is_refused()
    {
        var repo = Path.Combine(_temp.Root, "repo;1.3");
        Directory.CreateDirectory(Path.Combine(repo, "data"));
        File.WriteAllText(Path.Combine(repo, "TarkovHelper.sln"), "");

        foreach (var run in new[]
        {
            await RunInAsync(_repo, _work, "prepare", "--repo", repo),
            await RunInAsync(repo, _work, "prepare"),
        })
        {
            Assert.Equal(2, run.Code);
            Assert.Contains($"cannot open a database below {repo}, because the path has a semicolon", run.Error);
            Assert.False(Directory.Exists(_work), "a step ran");
        }
    }

    [Fact]
    public async Task The_repository_is_found_from_a_folder_inside_it()
    {
        // The folder of the app holds a solution file of the same name, which is not the root.
        var app = Path.Combine(_repo, "TarkovHelper");
        File.WriteAllText(Path.Combine(app, "TarkovHelper.sln"), "");

        var run = await RunInAsync(app, _work, "prepare");

        Assert.True(run.Code == 0, run.Error);
        TestFiles.AssertSameBytes(PublishedDatabase, WorkDatabase);
    }

    [Fact]
    public async Task The_steps_run_in_the_order_given_and_stop_at_the_first_failure()
    {
        var run = await RunAsync(_work, "compare", "prepare");

        Assert.Equal(1, run.Code);
        Assert.Contains("the step compare failed", run.Error);
        Assert.Equal("", run.Output);
        Assert.False(Directory.Exists(_work), "the step after the failure ran");
    }

    [Fact]
    public async Task A_failure_of_a_service_ends_the_run_with_its_whole_message()
    {
        // The hideout service reads the caches only, and this work directory has none.
        var run = await RunAsync(_work, "prepare", "hideout", "compare");

        Assert.Equal(1, run.Code);
        Assert.Contains("the step hideout failed", run.Error);
        Assert.Contains("tarkov.dev hideout cache is empty or missing. Run the step 'fetch' first.", run.Error);
        Assert.DoesNotContain("[compare]", run.Output);
    }

    [Theory]
    [InlineData("refresh")]
    [InlineData("hideout")]
    [InlineData("compare")]
    [InlineData("publish")]
    public async Task A_step_without_a_database_names_prepare_and_writes_nothing(string step)
    {
        var before = Snapshot(_repo);

        var run = await RunAsync(_work, step, "--version", NewVersion);

        Assert.Equal(1, run.Code);
        Assert.Contains("Run the step 'prepare' first", run.Error);
        Assert.False(Directory.Exists(_work), "the step wrote into the work directory");
        Assert.Equal(before, Snapshot(_repo));
    }

    #endregion

    #region prepare

    [Fact]
    public async Task Prepare_without_a_published_database_names_what_is_missing()
    {
        File.Delete(PublishedDatabase);
        var withoutDatabase = await RunAsync(_work, "prepare");
        Directory.Delete(Path.Combine(_repo, "data", "v1"), recursive: true);
        var withoutChannel = await RunAsync(_work, "prepare");

        Assert.Equal((1, 1), (withoutDatabase.Code, withoutChannel.Code));
        Assert.Contains($"The published database is missing: {PublishedDatabase}", withoutDatabase.Error);
        Assert.Contains(
            $"No data/v<N> directory found under {Path.Combine(_repo, "data")}.", withoutChannel.Error);
        Assert.False(Directory.Exists(_work), "prepare wrote before it found the published database");
    }

    [Fact]
    public async Task Prepare_copies_the_published_database_and_both_icon_groups()
    {
        var run = await RunAsync(_work, "prepare");

        Assert.True(run.Code == 0, run.Error);
        TestFiles.AssertSameBytes(PublishedDatabase, WorkDatabase);
        Assert.Equal(
            new[]
            {
                "icons/hideout/station.png", "start_database.sha256", "tarkov_data.db",
                "wiki_data/icons/bolts.png", "wiki_data/icons/nuts.png",
            },
            Snapshot(_work).Keys);
        Assert.Equal("bolts", File.ReadAllText(WorkIcon("bolts")));
        Assert.Equal("station", File.ReadAllText(Path.Combine(_work, "icons", "hideout", "station.png")));
        Assert.Equal(
            TestDigest.Sha256Hex(PublishedDatabase),
            File.ReadAllText(Path.Combine(_work, "start_database.sha256")).Trim());
    }

    [Fact]
    public async Task Prepare_copies_the_database_of_the_highest_data_format()
    {
        var later = Path.Combine(_repo, "data", "v2");
        Directory.CreateDirectory(later);
        File.WriteAllBytes(Path.Combine(later, "tarkov_data.db"), NewDatabase("later", format: 2));

        var run = await RunAsync(_work, "prepare");

        Assert.True(run.Code == 0, run.Error);
        TestFiles.AssertSameBytes(Path.Combine(later, "tarkov_data.db"), WorkDatabase);
    }

    [Fact]
    public async Task Prepare_never_replaces_a_database()
    {
        Assert.Equal(0, (await RunAsync(_work, "prepare")).Code);
        ChangeWorkDatabase();
        File.WriteAllText(WorkIcon("bolts"), "corrected by hand");
        var before = Snapshot(_work);

        var run = await RunAsync(_work, "prepare");

        Assert.Equal(1, run.Code);
        Assert.Contains("exists already", run.Error);
        Assert.Equal(before, Snapshot(_work));
    }

    [Fact]
    public async Task An_interrupted_prepare_leaves_no_database_and_can_run_again()
    {
        using (File.Open(RepoIcon("nuts"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal(1, (await RunAsync(_work, "prepare")).Code);
        }
        Assert.False(File.Exists(WorkDatabase), "a work directory with a database reads as complete");

        var run = await RunAsync(_work, "prepare");

        Assert.True(run.Code == 0, run.Error);
        Assert.True(File.Exists(WorkIcon("nuts")));
        TestFiles.AssertSameBytes(PublishedDatabase, WorkDatabase);
    }

    #endregion

    #region compare

    [Fact]
    public async Task Compare_after_prepare_finds_no_change_and_writes_nothing()
    {
        Assert.Equal(0, (await RunAsync(_work, "prepare")).Code);
        var repo = Snapshot(_repo);
        var work = Snapshot(_work);

        var run = await RunAsync(_work, "compare");

        Assert.True(run.Code == 0, run.Error);
        Assert.Contains("Database: no change", run.Output);
        Assert.Contains($"Published version: {PublishedVersion}", run.Output);
        Assert.Contains("Map configuration: no change", run.Output);
        Assert.Contains("Map drawings: 0 added, 0 updated, 1 unchanged", run.Output);
        Assert.Contains("Marker icons: 0 added, 0 updated, 1 unchanged", run.Output);
        Assert.Contains("Item icons: 0 added, 0 updated, 2 unchanged", run.Output);
        Assert.Contains("Hideout icons: 0 added, 0 updated, 1 unchanged", run.Output);
        Assert.Contains("Nothing to publish.", run.Output);
        Assert.Equal(repo, Snapshot(_repo));
        Assert.Equal(work, Snapshot(_work));
    }

    [Fact]
    public async Task Compare_names_each_file_that_a_publish_would_write()
    {
        Assert.Equal(0, (await RunAsync(_work, "prepare")).Code);
        ChangeWorkDatabase();
        File.WriteAllText(WorkIcon("bolts"), "a new picture");
        File.Delete(RepoIcon("nuts"));
        File.WriteAllText(WorkIcon("removed-item"), "removed");
        File.WriteAllText(Path.Combine(_repo, "TarkovDBEditor", "Resources", "Maps", "Customs.svg"), "<svg>new</svg>");
        File.WriteAllText(Path.Combine(_repo, "TarkovDBEditor", "Resources", "Data", "map_configs.json"), "{\"new\":1}");
        File.Delete(Path.Combine(_repo, "data", "index.json"));
        var before = Snapshot(_repo);

        var run = await RunAsync(_work, "compare");

        Assert.True(run.Code == 0, run.Error);
        Assert.Contains("Database: changed", run.Output);
        Assert.Contains("The index needs a repair: data/index.json is missing", run.Output);
        var named = NamedFiles(run.Output);
        Assert.Equal(
            new[]
            {
                "update: data/v1/tarkov_data.db",
                "update: data/v1/manifest.json",
                "update: data/v1/db_version.txt",
                "add: data/index.json",
                "update: TarkovHelper/Assets/DB/Data/map_configs.json",
                "update: TarkovHelper/Assets/DB/Maps/Customs.svg",
                "update: TarkovHelper/Assets/icons/bolts.png",
                "add: TarkovHelper/Assets/icons/nuts.png",
                "left out: removed-item.png (the database has no item for it)",
            },
            named);
        Assert.Equal(before, Snapshot(_repo));

        await AssertPublishWritesAsync(named.Where(line => !line.StartsWith("left out")), "--version", NewVersion);
    }

    [Fact]
    public async Task Compare_names_the_channel_documents_that_a_publish_of_icons_only_writes_again()
    {
        Assert.Equal(0, (await RunAsync(_work, "prepare")).Code);
        File.WriteAllText(WorkIcon("bolts"), "a new picture");

        var run = await RunAsync(_work, "compare");

        Assert.True(run.Code == 0, run.Error);
        var named = NamedFiles(run.Output);
        Assert.Equal(
            new[]
            {
                "update: data/v1/manifest.json",
                "update: data/v1/db_version.txt",
                "update: TarkovHelper/Assets/icons/bolts.png",
            },
            named);
        await AssertPublishWritesAsync(named);
    }

    [Fact]
    public async Task Compare_names_the_database_that_a_repair_of_the_index_copies_again()
    {
        Assert.Equal(0, (await RunAsync(_work, "prepare")).Code);
        File.Delete(Path.Combine(_repo, "data", "index.json"));

        var run = await RunAsync(_work, "compare");

        Assert.True(run.Code == 0, run.Error);
        Assert.Contains("Database: no change", run.Output);
        var named = NamedFiles(run.Output);
        Assert.Equal(
            new[]
            {
                "update: data/v1/tarkov_data.db",
                "update: data/v1/manifest.json",
                "update: data/v1/db_version.txt",
                "add: data/index.json",
            },
            named);
        await AssertPublishWritesAsync(named);
    }

    #endregion

    #region publish

    [Fact]
    public async Task Publish_of_a_changed_database_needs_a_version()
    {
        Assert.Equal(0, (await RunAsync(_work, "prepare")).Code);
        ChangeWorkDatabase();
        var before = Snapshot(_repo);

        var run = await RunAsync(_work, "publish");

        Assert.Equal(1, run.Code);
        Assert.Contains("--version <token>", run.Error);
        Assert.Equal(before, Snapshot(_repo));
    }

    [Theory]
    [InlineData(NewVersion)]
    // The maintainer can keep the token of a database whose data is the same.
    [InlineData(PublishedVersion)]
    public async Task Publish_writes_the_changed_database_under_the_version_given(string version)
    {
        Assert.Equal(0, (await RunAsync(_work, "prepare")).Code);
        ChangeWorkDatabase();
        var index = File.ReadAllBytes(Path.Combine(_repo, "data", "index.json"));

        var run = await RunAsync(_work, "publish", "--version", version);

        Assert.True(run.Code == 0, run.Error);
        TestFiles.AssertSameBytes(WorkDatabase, PublishedDatabase);
        AssertPublishedAs(version);
        Assert.Equal(index, File.ReadAllBytes(Path.Combine(_repo, "data", "index.json")));
    }

    [Theory]
    [InlineData]
    [InlineData("--version", PublishedVersion)]
    [InlineData("--version", NewVersion)]
    public async Task Publish_without_a_change_succeeds_and_writes_nothing(params string[] options)
    {
        Assert.Equal(0, (await RunAsync(_work, "prepare")).Code);
        var before = Snapshot(_repo);

        var run = await RunAsync(new[] { _work, "publish" }.Concat(options).ToArray());

        Assert.True(run.Code == 0, run.Error);
        Assert.Contains("Nothing to publish.", run.Output);
        Assert.Equal(before, Snapshot(_repo));
    }

    [Fact]
    public async Task A_publish_that_stopped_halfway_is_not_finished_under_the_old_version()
    {
        // The new database is in the channel, and the manifest still describes the old one. The
        // publish service would now keep the published token, and no install with that token
        // would ever download the new data.
        Assert.Equal(0, (await RunAsync(_work, "prepare")).Code);
        ChangeWorkDatabase();
        File.WriteAllText(WorkIcon("bolts"), "a new picture");
        using (File.Open(RepoIcon("bolts"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(1, (await RunAsync(_work, "publish", "--version", NewVersion)).Code);
        }
        TestFiles.AssertSameBytes(WorkDatabase, PublishedDatabase);
        var halfway = Snapshot(_repo);

        var again = await RunAsync(_work, "publish", "--version", NewVersion);
        var withoutToken = await RunAsync(_work, "publish");

        foreach (var run in new[] { again, withoutToken })
        {
            Assert.Equal(1, run.Code);
            Assert.Contains("the manifest needs a repair", run.Error);
            Assert.Contains("restore data/ and TarkovHelper/Assets with git", run.Error);
            Assert.Contains($"publish with --version {PublishedVersion}", run.Error);
        }
        Assert.Equal(halfway, Snapshot(_repo));

        // The published token says that only the manifest is wrong, and the publish repairs it.
        var repair = await RunAsync(_work, "publish", "--version", PublishedVersion);
        Assert.True(repair.Code == 0, repair.Error);
        AssertPublishedAs(PublishedVersion);
    }

    /// <summary>
    /// A publish that failed must not count as the new start of the work directory. The way on
    /// that the message names would then be refused.
    /// </summary>
    [Fact]
    public async Task A_publish_that_stopped_halfway_runs_again_after_the_old_files_are_back()
    {
        Assert.Equal(0, (await RunAsync(_work, "prepare")).Code);
        ChangeWorkDatabase();
        File.WriteAllText(WorkIcon("bolts"), "a new picture");
        var published = File.ReadAllBytes(PublishedDatabase);
        using (File.Open(RepoIcon("bolts"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(1, (await RunAsync(_work, "publish", "--version", NewVersion)).Code);
        }
        TestFiles.AssertSameBytes(WorkDatabase, PublishedDatabase);

        File.WriteAllBytes(PublishedDatabase, published);
        var run = await RunAsync(_work, "publish", "--version", NewVersion);

        Assert.True(run.Code == 0, run.Error);
        TestFiles.AssertSameBytes(WorkDatabase, PublishedDatabase);
        AssertPublishedAs(NewVersion);
    }

    [Fact]
    public async Task A_publish_of_icons_only_keeps_the_version_and_refuses_another_one()
    {
        Assert.Equal(0, (await RunAsync(_work, "prepare")).Code);
        File.WriteAllText(WorkIcon("bolts"), "a new picture");
        var before = Snapshot(_repo);

        var refused = await RunAsync(_work, "publish", "--version", NewVersion);

        Assert.Equal(1, refused.Code);
        Assert.Contains($"the version stays {PublishedVersion}", refused.Error);
        Assert.Equal(before, Snapshot(_repo));

        var run = await RunAsync(_work, "publish");
        Assert.True(run.Code == 0, run.Error);
        Assert.Equal("a new picture", File.ReadAllText(RepoIcon("bolts")));
        AssertPublishedAs(PublishedVersion);
    }

    [Fact]
    public async Task Publish_to_a_channel_without_a_version_needs_one()
    {
        Assert.Equal(0, (await RunAsync(_work, "prepare")).Code);
        File.Delete(Path.Combine(_repo, "data", "v1", "manifest.json"));
        File.Delete(Path.Combine(_repo, "data", "v1", "db_version.txt"));
        var before = Snapshot(_repo);

        var refused = await RunAsync(_work, "publish");

        Assert.Equal(1, refused.Code);
        Assert.Contains("has no version token", refused.Error);
        Assert.Equal(before, Snapshot(_repo));

        Assert.Equal(0, (await RunAsync(_work, "publish", "--version", NewVersion)).Code);
        AssertPublishedAs(NewVersion);
    }

    #endregion

    [Fact]
    public void The_library_and_the_console_program_refer_to_no_window_framework()
    {
        var windowFrameworks = new[]
        {
            "PresentationCore", "PresentationFramework", "WindowsBase", "System.Windows.Forms",
        };

        foreach (var assembly in new[] { typeof(DataPublishService).Assembly, typeof(RefreshSteps).Assembly })
        {
            var references = assembly.GetReferencedAssemblies().Select(reference => reference.Name!).ToList();
            Assert.NotEmpty(references);
            Assert.Empty(references.Intersect(windowFrameworks));
        }
    }

    #region Fixture

    private string PublishedDatabase => Path.Combine(_repo, "data", "v1", "tarkov_data.db");
    private string WorkDatabase => Path.Combine(_work, "tarkov_data.db");
    private string RepoIcon(string id) => Path.Combine(_repo, "TarkovHelper", "Assets", "icons", id + ".png");
    private string WorkIcon(string id) => Path.Combine(_work, "wiki_data", "icons", id + ".png");

    private Task<(int Code, string Output, string Error)> RunAsync(params string[] args) => RunInAsync(_repo, args);

    private static async Task<(int Code, string Output, string Error)> RunInAsync(
        string currentDirectory, params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = await DataRefresh.Program.RunAsync(args, currentDirectory, output, error);
        return (code, output.ToString(), error.ToString());
    }

    /// <summary>A repository whose channel and assets are fully published.</summary>
    private string NewRepository()
    {
        var root = _temp.NewFolder("repo");
        File.WriteAllText(Path.Combine(root, "TarkovHelper.sln"), "");

        var channel = Path.Combine(root, "data", "v1");
        Directory.CreateDirectory(channel);
        var database = NewDatabase("published", format: 1);
        File.WriteAllBytes(Path.Combine(channel, "tarkov_data.db"), database);
        File.WriteAllText(Path.Combine(channel, "db_version.txt"), PublishedVersion);
        File.WriteAllText(Path.Combine(channel, "manifest.json"), JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            dataFormatVersion = 1,
            version = PublishedVersion,
            database = new
            {
                file = "tarkov_data.db",
                digest = TestDigest.Sha256Digest(database),
                size = database.LongLength,
            },
        }));
        File.WriteAllText(
            Path.Combine(root, "data", "index.json"),
            "{\r\n  \"schemaVersion\": 1,\r\n  \"currentDataFormatVersion\": 1\r\n}\r\n");

        WriteFile(root, "TarkovHelper/Assets/icons/bolts.png", "bolts");
        WriteFile(root, "TarkovHelper/Assets/icons/nuts.png", "nuts");
        WriteFile(root, "TarkovHelper/Assets/icons/hideout/station.png", "station");
        foreach (var maps in new[] { "TarkovHelper/Assets/DB", "TarkovDBEditor/Resources" })
        {
            WriteFile(root, maps + "/Maps/Customs.svg", "<svg/>");
            WriteFile(root, maps + "/Icons/extract.webp", "extract");
            WriteFile(root, maps + "/Data/map_configs.json", "{}");
        }

        return root;
    }

    private static void WriteFile(string root, string relativePath, string content)
    {
        var path = Path.Combine(root, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private static byte[] NewDatabase(string marker, int format) => TestSqlite.BuildDatabase(
        "CREATE TABLE Items (Id TEXT PRIMARY KEY, Name TEXT NOT NULL);"
        + "INSERT INTO Items VALUES ('bolts', 'Bolts'), ('nuts', 'Nuts');"
        + $"CREATE TABLE Marker (Name TEXT); INSERT INTO Marker VALUES ('{marker}');"
        + $"PRAGMA user_version = {format};");

    private void ChangeWorkDatabase() =>
        TestSqlite.BuildDatabaseAt(WorkDatabase, "UPDATE Marker SET Name = 'candidate'");

    /// <summary>The channel serves this version, and its manifest describes its database.</summary>
    private void AssertPublishedAs(string version)
    {
        var channel = Path.Combine(_repo, "data", "v1");
        var manifest = TarkovHelper.Services.DataChannel.ParseManifest(
            File.ReadAllText(Path.Combine(channel, "manifest.json")));
        Assert.NotNull(manifest);
        Assert.Equal(version, manifest.Version);
        Assert.Equal(TestDigest.Sha256Digest(File.ReadAllBytes(PublishedDatabase)), manifest.Database.Digest);
        Assert.Equal(version, File.ReadAllText(Path.Combine(channel, "db_version.txt")));
    }

    /// <summary>Every file below a folder with the digest of its content, in name order.</summary>
    private static SortedDictionary<string, string> Snapshot(string root) =>
        EachFile(root, path => TestDigest.Sha256Digest(File.ReadAllBytes(path)));

    private static SortedDictionary<string, DateTime> WriteTimes(string root) =>
        EachFile(root, File.GetLastWriteTimeUtc);

    private static SortedDictionary<string, T> EachFile<T>(string root, Func<string, T> read)
    {
        var files = new SortedDictionary<string, T>(StringComparer.Ordinal);
        foreach (var path in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            files[Path.GetRelativePath(root, path).Replace('\\', '/')] = read(path);

        return files;
    }

    /// <summary>The lines of a comparison that name a file, without the time and the step.</summary>
    private static List<string> NamedFiles(string output) => output.Split('\n')
        .Where(line => line.Contains("  add: ") || line.Contains("  update: ") || line.Contains("  left out: "))
        .Select(line => line[(line.IndexOf(']') + 1)..].Trim())
        .ToList();

    /// <summary>
    /// Publishes, and checks that it writes exactly the files that the comparison named. The
    /// write time decides, because a publish also writes files whose content stays the same.
    /// </summary>
    private async Task AssertPublishWritesAsync(IEnumerable<string> named, params string[] options)
    {
        // A copy takes the write time of its source, so the sources keep their own time.
        var old = new DateTime(2001, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        foreach (var path in WriteTimes(_repo).Keys.Where(path => !path.StartsWith("TarkovDBEditor/")))
            File.SetLastWriteTimeUtc(Path.Combine(_repo, path), old);
        var before = WriteTimes(_repo);

        var run = await RunAsync(new[] { _work, "publish" }.Concat(options).ToArray());

        Assert.True(run.Code == 0, run.Error);
        Assert.Equal(
            named.Select(line => line[(line.IndexOf(' ') + 1)..]).Order(StringComparer.Ordinal),
            WriteTimes(_repo)
                .Where(file => !before.TryGetValue(file.Key, out var time) || time != file.Value)
                .Select(file => file.Key));
    }

    #endregion
}
