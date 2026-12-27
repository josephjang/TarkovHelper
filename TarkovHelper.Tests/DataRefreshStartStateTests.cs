using System.IO;
using Microsoft.Data.Sqlite;

namespace TarkovHelper.Tests;

/// <summary>
/// What the steps of a data refresh do with a work directory that is not a fresh copy of the
/// published state: files that a killed run left, a database without quests, a database that
/// changed, and a copy of a database that is no longer the published one.
/// <see cref="DataRefreshConsoleTests"/> covers the command line and the usual order of the steps.
/// </summary>
public sealed class DataRefreshStartStateTests : IDisposable
{
    private const string PublishedVersion = "1.0.10";

    private readonly TempStoreRoot _temp = new("datarefresh-start");
    private readonly string _repo;
    private readonly string _work;

    public DataRefreshStartStateTests()
    {
        _repo = NewRepository();
        _work = _temp.NewFolder("work");
    }

    public void Dispose() => _temp.Dispose();

    #region prepare

    [Theory]
    [InlineData("-journal")]
    [InlineData("-wal")]
    [InlineData("-shm")]
    public async Task Prepare_deletes_the_side_file_of_a_deleted_database(string suffix)
    {
        File.WriteAllText(WorkDatabase + suffix, "pages of the deleted database");

        var run = await RunAsync(_work, "prepare");

        Assert.True(run.Code == 0, run.Error);
        TestFiles.AssertSameBytes(PublishedDatabase, WorkDatabase);
        Assert.False(File.Exists(WorkDatabase + suffix), "SQLite would apply the file to the new copy");
        Assert.Contains($"Deleted {WorkDatabase + suffix}", run.Output);
    }

    [Fact]
    public async Task Prepare_keeps_the_side_file_of_a_database_that_is_there()
    {
        File.WriteAllText(WorkDatabase, "a database");
        File.WriteAllText(WorkDatabase + "-journal", "its journal");

        var run = await RunAsync(_work, "prepare");

        Assert.Equal(1, run.Code);
        Assert.Contains("exists already", run.Error);
        Assert.Equal("a database", File.ReadAllText(WorkDatabase));
        Assert.Equal("its journal", File.ReadAllText(WorkDatabase + "-journal"));
    }

    [Fact]
    public async Task Prepare_copies_nothing_when_it_cannot_delete_a_side_file()
    {
        var journal = WorkDatabase + "-journal";
        File.WriteAllText(journal, "pages of the deleted database");

        using (File.Open(journal, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.Equal(1, (await RunAsync(_work, "prepare")).Code);
        }

        Assert.Equal(new[] { journal }, Directory.GetFileSystemEntries(_work));
    }

    #endregion

    #region refresh

    [Theory]
    [InlineData("CREATE TABLE Other (Id TEXT)")]
    [InlineData("CREATE TABLE Quests (Id TEXT PRIMARY KEY, Name TEXT, BsgId TEXT)")]
    public async Task Refresh_refuses_a_database_without_quests(string sql)
    {
        var before = TestSqlite.BuildDatabaseAt(WorkDatabase, sql);

        var run = await RunAsync(_work, "refresh");

        Assert.Equal(1, run.Code);
        Assert.Contains("The database has no quests", run.Error);
        Assert.Contains("run the step 'prepare' in a new work directory", run.Error);
        Assert.Equal(before, File.ReadAllBytes(WorkDatabase));
        Assert.Equal(new[] { WorkDatabase }, Directory.GetFileSystemEntries(_work));
    }

    [Fact]
    public async Task Refresh_refuses_an_empty_file()
    {
        File.WriteAllBytes(WorkDatabase, Array.Empty<byte>());

        var run = await RunAsync(_work, "refresh");

        Assert.Equal(1, run.Code);
        Assert.Contains("The database has no quests", run.Error);
        Assert.Empty(File.ReadAllBytes(WorkDatabase));
    }

    [Fact]
    public async Task Refresh_of_a_file_that_is_no_database_fails_with_the_message_of_SQLite()
    {
        File.WriteAllText(WorkDatabase, new string('x', 4096));

        var run = await RunAsync(_work, "refresh");

        Assert.Equal(1, run.Code);
        Assert.Contains("file is not a database", run.Error);
    }

    /// <summary>
    /// The refresh after a killed one rolls the journal back. The check for quests opens the
    /// database first, so it must be able to do the same.
    /// </summary>
    [Fact]
    public async Task Refresh_rolls_back_the_journal_of_a_killed_run()
    {
        WriteDatabaseOfAKilledRun();

        var run = await RunAsync(_work, "refresh");

        // The check for quests passed: this work directory has no caches, and the service says so.
        Assert.Equal(1, run.Code);
        Assert.Contains("Run the step 'fetch'", run.Error);
        Assert.False(File.Exists(WorkDatabase + "-journal"), "the journal was not rolled back");
    }

    #endregion

    #region publish

    [Theory]
    [InlineData(PublishedVersion, true)]
    [InlineData("1.0.11", false)]
    public async Task Publish_of_a_changed_database_says_before_it_writes_that_the_version_stays(
        string version, bool stays)
    {
        Assert.Equal(0, (await RunAsync(_work, "prepare")).Code);
        TestSqlite.BuildDatabaseAt(WorkDatabase, "INSERT INTO Items VALUES ('bolts', 'Bolts')");

        var run = await RunAsync(_work, "publish", "--version", version);

        Assert.True(run.Code == 0, run.Error);
        TestFiles.AssertSameBytes(WorkDatabase, PublishedDatabase);
        var notice = run.Output.IndexOf(
            $"The version stays {PublishedVersion} although the database changed. "
            + "Installs that have this version do not download the new database.", StringComparison.Ordinal);
        Assert.Equal(stays, notice >= 0);
        Assert.True(notice < run.Output.IndexOf("Copying database...", StringComparison.Ordinal), run.Output);
    }

    [Fact]
    public async Task Publish_without_a_changed_database_does_not_say_that_the_version_stays()
    {
        Assert.Equal(0, (await RunAsync(_work, "prepare")).Code);
        File.WriteAllText(Path.Combine(_work, "icons", "hideout", "station.png"), "a new picture");

        var run = await RunAsync(_work, "publish", "--version", PublishedVersion);

        Assert.True(run.Code == 0, run.Error);
        Assert.Contains("Published version", run.Output);
        Assert.DoesNotContain("The version stays", run.Output);
    }

    [Fact]
    public async Task Publish_refuses_to_replace_a_database_that_was_published_after_prepare()
    {
        var other = _temp.NewFolder("other");
        Assert.Equal(0, (await RunAsync(_work, "prepare")).Code);
        Assert.Equal(0, (await RunAsync(other, "prepare")).Code);
        TestSqlite.BuildDatabaseAt(
            Path.Combine(other, "tarkov_data.db"), "INSERT INTO Items VALUES ('nuts', 'Corrected by hand')");
        Assert.Equal(0, (await RunAsync(other, "publish", "--version", "1.0.11")).Code);
        TestSqlite.BuildDatabaseAt(WorkDatabase, "INSERT INTO Items VALUES ('bolts', 'Bolts')");
        var before = ChannelFiles();

        var run = await RunAsync(_work, "publish", "--version", "1.0.12");

        Assert.Equal(1, run.Code);
        Assert.Contains("is not one that this work directory started from or published", run.Error);
        Assert.Contains("Run the step 'prepare' in a new work directory", run.Error);
        Assert.Equal(before, ChannelFiles());
        TestFiles.AssertSameBytes(Path.Combine(other, "tarkov_data.db"), PublishedDatabase);
    }

    [Fact]
    public async Task Publish_can_run_again_from_the_work_directory_that_published_last()
    {
        Assert.Equal(0, (await RunAsync(_work, "prepare")).Code);
        foreach (var (item, version) in new[] { ("bolts", "1.0.11"), ("nuts", "1.0.12"), ("wires", "1.0.13") })
        {
            TestSqlite.BuildDatabaseAt(WorkDatabase, $"INSERT INTO Items VALUES ('{item}', '{item}')");

            var run = await RunAsync(_work, "publish", "--version", version);

            Assert.True(run.Code == 0, run.Error);
            TestFiles.AssertSameBytes(WorkDatabase, PublishedDatabase);
        }
    }

    /// <summary>
    /// The tests of the runbook run after the publish. When they fail, the maintainer puts the old
    /// files back with git, corrects the database and publishes again.
    /// </summary>
    [Fact]
    public async Task Publish_can_run_again_after_git_put_the_old_files_back()
    {
        Assert.Equal(0, (await RunAsync(_work, "prepare")).Code);
        var committed = SaveChannel();
        foreach (var item in new[] { "bolts", "nuts" })
        {
            TestSqlite.BuildDatabaseAt(WorkDatabase, $"INSERT INTO Items VALUES ('{item}', '{item}')");
            Assert.Equal(0, (await RunAsync(_work, "publish", "--version", "1.0.11")).Code);
            Restore(committed);
        }

        var run = await RunAsync(_work, "publish", "--version", "1.0.11");

        Assert.True(run.Code == 0, run.Error);
        TestFiles.AssertSameBytes(WorkDatabase, PublishedDatabase);
    }

    /// <summary>
    /// The state that a publish leaves when it is killed after its last file and before its record.
    /// The next publish finds nothing to do, and the one after it must not be refused.
    /// </summary>
    [Fact]
    public async Task Publish_records_a_database_that_a_killed_publish_did_not()
    {
        Assert.Equal(0, (await RunAsync(_work, "prepare")).Code);
        var record = Path.Combine(_work, "start_database.sha256");
        var before = File.ReadAllText(record);
        TestSqlite.BuildDatabaseAt(WorkDatabase, "INSERT INTO Items VALUES ('bolts', 'Bolts')");
        Assert.Equal(0, (await RunAsync(_work, "publish", "--version", "1.0.11")).Code);
        File.WriteAllText(record, before);

        var again = await RunAsync(_work, "publish", "--version", "1.0.11");
        Assert.True(again.Code == 0, again.Error);
        Assert.Contains("Nothing to publish", again.Output);
        TestSqlite.BuildDatabaseAt(WorkDatabase, "INSERT INTO Items VALUES ('nuts', 'Nuts')");
        var corrected = await RunAsync(_work, "publish", "--version", "1.0.12");

        Assert.True(corrected.Code == 0, corrected.Error);
        TestFiles.AssertSameBytes(WorkDatabase, PublishedDatabase);
    }

    [Fact]
    public async Task Prepare_forgets_the_record_of_a_deleted_database()
    {
        Assert.Equal(0, (await RunAsync(_work, "prepare")).Code);
        var record = Path.Combine(_work, "start_database.sha256");
        var first = File.ReadAllText(record);
        File.Delete(WorkDatabase);
        TestSqlite.BuildDatabaseAt(PublishedDatabase, "INSERT INTO Items VALUES ('nuts', 'Corrected by hand')");

        Assert.Equal(0, (await RunAsync(_work, "prepare")).Code);

        Assert.DoesNotContain(first.Trim(), File.ReadAllText(record));
        Assert.Equal(TestDigest.Sha256Hex(PublishedDatabase), File.ReadAllText(record).Trim());
    }

    [Fact]
    public async Task Publish_refuses_a_work_directory_without_a_record_of_its_start_database()
    {
        Assert.Equal(0, (await RunAsync(_work, "prepare")).Code);
        File.Delete(Path.Combine(_work, "start_database.sha256"));
        TestSqlite.BuildDatabaseAt(WorkDatabase, "INSERT INTO Items VALUES ('bolts', 'Bolts')");
        var before = ChannelFiles();

        var run = await RunAsync(_work, "publish", "--version", "1.0.11");

        Assert.Equal(1, run.Code);
        Assert.Contains("has no record of the published database that it started from", run.Error);
        Assert.Contains("Run the step 'prepare' in a new work directory", run.Error);
        Assert.Equal(before, ChannelFiles());
    }

    /// <summary>
    /// A person makes the folder of a new data format, see the data channel design. The first
    /// publish into it replaces no database, so it can lose nothing.
    /// </summary>
    [Fact]
    public async Task Publish_fills_the_empty_folder_of_a_new_data_format()
    {
        Assert.Equal(0, (await RunAsync(_work, "prepare")).Code);
        var later = Path.Combine(_repo, "data", "v2");
        Directory.CreateDirectory(later);

        var run = await RunAsync(_work, "publish", "--version", "2.0.0");

        Assert.True(run.Code == 0, run.Error);
        TestFiles.AssertSameBytes(WorkDatabase, Path.Combine(later, "tarkov_data.db"));
    }

    #endregion

    #region Fixture

    private string PublishedDatabase => Path.Combine(_repo, "data", "v1", "tarkov_data.db");
    private string WorkDatabase => Path.Combine(_work, "tarkov_data.db");

    /// <summary>Every file of the data channel with the digest of its content.</summary>
    private List<string> ChannelFiles() => Directory
        .EnumerateFiles(Path.Combine(_repo, "data"), "*", SearchOption.AllDirectories)
        .Order(StringComparer.Ordinal)
        .Select(path => $"{path} {TestDigest.Sha256Hex(path)}")
        .ToList();

    private Dictionary<string, byte[]> SaveChannel() => Directory
        .EnumerateFiles(Path.Combine(_repo, "data"), "*", SearchOption.AllDirectories)
        .ToDictionary(path => path, File.ReadAllBytes);

    private static void Restore(Dictionary<string, byte[]> files)
    {
        foreach (var (path, content) in files) File.WriteAllBytes(path, content);
    }

    private async Task<(int Code, string Output, string Error)> RunAsync(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = await DataRefresh.Program.RunAsync(args, _repo, output, error);
        return (code, output.ToString(), error.ToString());
    }

    /// <summary>
    /// Copies a database and its journal in the middle of a write transaction, which is the state
    /// that a killed process leaves.
    /// </summary>
    private void WriteDatabaseOfAKilledRun()
    {
        var running = Path.Combine(_temp.NewFolder("running"), "running.db");
        TestSqlite.BuildDatabaseAt(running,
            "CREATE TABLE Quests (Id TEXT PRIMARY KEY, Name TEXT, BsgId TEXT);"
            + "WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 2000) "
            + "INSERT INTO Quests SELECT 'quest' || i, hex(randomblob(50)), 'task' || i FROM n;");

        using var connection = new SqliteConnection($"Data Source={running};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        // The small cache makes SQLite write pages, and so the journal, before the commit.
        command.CommandText = "PRAGMA cache_size = 1; BEGIN; UPDATE Quests SET Name = 'after' || Name;";
        command.ExecuteNonQuery();
        CopyOpenFile(running, WorkDatabase);
        CopyOpenFile(running + "-journal", WorkDatabase + "-journal");
    }

    private static void CopyOpenFile(string source, string target)
    {
        using var from = File.Open(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var to = File.Create(target);
        from.CopyTo(to);
    }

    /// <summary>The least of a repository that the steps accept: a channel, the icon folders and the map files.</summary>
    private string NewRepository()
    {
        var root = _temp.NewFolder("repo");
        File.WriteAllText(Path.Combine(root, "TarkovHelper.sln"), "");
        Directory.CreateDirectory(Path.Combine(root, "TarkovHelper", "Assets", "icons", "hideout"));
        TestMapFiles.WritePublished(root);

        var channel = Path.Combine(root, "data", "v1");
        Directory.CreateDirectory(channel);
        TestSqlite.BuildDatabaseAt(
            Path.Combine(channel, "tarkov_data.db"),
            "CREATE TABLE Items (Id TEXT PRIMARY KEY, Name TEXT NOT NULL); PRAGMA user_version = 1;");
        File.WriteAllText(Path.Combine(channel, "db_version.txt"), PublishedVersion);
        return root;
    }

    #endregion
}
