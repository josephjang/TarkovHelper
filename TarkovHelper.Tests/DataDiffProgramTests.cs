using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Data.Sqlite;

namespace TarkovHelper.Tests;

/// <summary>
/// The command line of the diff report tool, run as a process because its arguments and its output
/// file exist only there.
/// <para>
/// The report quotes Korean and Japanese names. Windows PowerShell 5.1 decodes the output of a
/// program before it writes a redirected file, so only a file that the tool writes itself is sure
/// to keep them.
/// </para>
/// <para>
/// In the scheduling-sensitive collection because each test blocks its thread until the process
/// that it started exits, and allows that process a limited time.
/// </para>
/// </summary>
[Collection(SchedulingSensitiveCollection.Name)]
public sealed class DataDiffProgramTests : IDisposable
{
    private const string KoreanName = "빵부스러기를 따라서";
    private const string JapaneseName = "パンくずを追って";

    private readonly string _directory;
    private readonly string _previous;
    private readonly string _candidate;

    public DataDiffProgramTests()
    {
        _directory = Path.Combine(Path.GetTempPath(), "datadiff-program-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
        _previous = Database("previous.db", null, null);
        _candidate = Database("candidate.db", KoreanName, JapaneseName);
    }

    [Fact]
    public void Out_writes_the_report_to_the_file_as_utf8_and_nothing_to_stdout()
    {
        var file = Path.Combine(_directory, "report.md");

        var run = RunTool(_previous, _candidate, "--out", file);

        Assert.True(run.ExitCode == 0, run.Error);
        Assert.Equal("", run.Output);
        var bytes = File.ReadAllBytes(file);
        Assert.False(bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble), "The report starts with a byte order mark.");
        var report = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        Assert.Contains(KoreanName, report);
        Assert.Contains(JapaneseName, report);
    }

    [Fact]
    public void Out_writes_the_same_report_that_stdout_gets_without_it()
    {
        var file = Path.Combine(_directory, "report.md");
        File.WriteAllText(file, new string('x', 100_000));

        var printed = RunTool(_previous, _candidate);
        var written = RunTool(_previous, _candidate, "--out", file);

        Assert.True(printed.ExitCode == 0, printed.Error);
        Assert.True(written.ExitCode == 0, written.Error);
        Assert.Contains(KoreanName, printed.Output);
        Assert.Equal(printed.Output, File.ReadAllText(file));
    }

    [Fact]
    public void Out_without_a_file_is_refused()
    {
        var run = RunTool(_previous, _candidate, "--out");

        Assert.Equal(1, run.ExitCode);
        Assert.Contains("--out needs a file.", run.Error);
        Assert.Equal("", run.Output);
    }

    [Fact]
    public void Out_into_a_folder_that_does_not_exist_fails_with_a_message()
    {
        var run = RunTool(_previous, _candidate, "--out", Path.Combine(_directory, "missing", "report.md"));

        Assert.Equal(1, run.ExitCode);
        Assert.StartsWith("DataDiff: ", run.Error);
        Assert.Equal("", run.Output);
    }

    [Fact]
    public void A_run_that_fails_leaves_an_earlier_report_as_it_was()
    {
        var file = Path.Combine(_directory, "report.md");
        File.WriteAllText(file, "earlier");
        var notADatabase = Path.Combine(_directory, "broken.db");
        File.WriteAllText(notADatabase, "This file is not a database.");

        var run = RunTool(_previous, notADatabase, "--out", file);

        Assert.Equal(1, run.ExitCode);
        Assert.Equal("earlier", File.ReadAllText(file));
    }

    /// <summary>Runs the tool that the project reference copied beside this assembly.</summary>
    private static (int ExitCode, string Output, string Error) RunTool(params string[] arguments)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "dotnet",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        psi.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "DataDiff.dll"));
        foreach (var argument in arguments)
            psi.ArgumentList.Add(argument);

        using var process = Process.Start(psi)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(60_000))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("DataDiff did not finish within 60 seconds.");
        }

        return (process.ExitCode, output.GetAwaiter().GetResult(), error.GetAwaiter().GetResult());
    }

    /// <summary>One quest in the part of the published shape that the report cannot do without.</summary>
    private string Database(string fileName, string? nameKo, string? nameJa)
    {
        var path = Path.Combine(_directory, fileName);
        using (var connection = new SqliteConnection($"Data Source={path}"))
        {
            connection.Open();
            using var cmd = connection.CreateCommand();
            cmd.CommandText = """
                CREATE TABLE Quests (Id TEXT PRIMARY KEY, BsgId TEXT, Name TEXT NOT NULL, NameKO TEXT, NameJA TEXT);
                CREATE TABLE Items (Id TEXT PRIMARY KEY, BsgId TEXT, Name TEXT NOT NULL);
                CREATE TABLE QuestRequirements (Id TEXT PRIMARY KEY, QuestId TEXT NOT NULL,
                    RequiredQuestId TEXT NOT NULL, RequirementType TEXT NOT NULL, GroupId INTEGER NOT NULL DEFAULT 0);
                CREATE TABLE QuestObjectives (Id TEXT PRIMARY KEY, QuestId TEXT NOT NULL,
                    SortOrder INTEGER NOT NULL, Description TEXT NOT NULL);
                CREATE TABLE HideoutItemRequirements (Id TEXT PRIMARY KEY, StationId TEXT NOT NULL,
                    Level INTEGER NOT NULL, ItemId TEXT NOT NULL, Count INTEGER NOT NULL);
                INSERT INTO Quests VALUES ('key-1', NULL, 'Following the Bread Crumbs', @NameKO, @NameJA);
                """;
            cmd.Parameters.AddWithValue("@NameKO", (object?)nameKo ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@NameJA", (object?)nameJa ?? DBNull.Value);
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();
        return path;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // A temp folder that outlives the run is not worth failing a test over.
        }
    }
}
