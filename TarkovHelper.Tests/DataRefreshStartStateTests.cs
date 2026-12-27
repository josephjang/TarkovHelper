using System.IO;

namespace TarkovHelper.Tests;

/// <summary>
/// What the steps of a data refresh do with a work directory that is not a fresh copy of the
/// published state: files that a killed run left, and a database that changed.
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

    #endregion

    #region Fixture

    private string PublishedDatabase => Path.Combine(_repo, "data", "v1", "tarkov_data.db");
    private string WorkDatabase => Path.Combine(_work, "tarkov_data.db");

    private async Task<(int Code, string Output, string Error)> RunAsync(params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var code = await DataRefresh.Program.RunAsync(args, _repo, output, error);
        return (code, output.ToString(), error.ToString());
    }

    /// <summary>The least of a repository that the steps accept: a channel and the asset folders.</summary>
    private string NewRepository()
    {
        var root = _temp.NewFolder("repo");
        File.WriteAllText(Path.Combine(root, "TarkovHelper.sln"), "");
        Directory.CreateDirectory(Path.Combine(root, "TarkovHelper", "Assets", "icons", "hideout"));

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
