using System.IO;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace TarkovHelper.Tests;

/// <summary>
/// The log line of a map position that a refresh dropped. The refresh clears the points in the
/// database, so the line is where a person finds them to enter the position again.
/// </summary>
public sealed class DroppedPositionLogTests
{
    private const string PraporId = "54cb50c76803fa8b248b4571";
    private const string QuestId = "5c0be13186f7746309d759c8";
    private const string AreaPoints = "[{\"x\":1.5,\"y\":0,\"z\":-2}]";
    private const string OptionalPoints = "[{\"x\":9,\"y\":0,\"z\":9}]";

    [Theory]
    [InlineData(AreaPoints, OptionalPoints)]
    [InlineData(AreaPoints, null)]
    [InlineData(null, OptionalPoints)]
    public async Task A_dropped_position_is_logged_with_its_stored_points(string? area, string? optional)
    {
        using var fixture = await RefreshedFixtureAsync(area, optional);

        // The quest is on another map now, so its objective cannot keep the position.
        var line = await PositionLineAfterAsync(fixture, Page("Woods", "* Locate the [[ATM]]"));

        Assert.Equal(new[] { "", "" }, Assert.Single(
            fixture.Query("SELECT LocationPoints, OptionalPoints FROM QuestObjectives")));
        Assert.Contains("[POSITION Dropped] Stirrup", line);
        Assert.EndsWith($"; LocationPoints: {area ?? "none"}; OptionalPoints: {optional ?? "none"}", line);
    }

    [Fact]
    public async Task A_moved_position_is_logged_without_points_because_the_database_keeps_them()
    {
        using var fixture = await RefreshedFixtureAsync(AreaPoints, OptionalPoints);

        var line = await PositionLineAfterAsync(
            fixture, Page("Customs", "* Survive the raid", "* Locate the [[ATM]]"));

        Assert.Contains("[POSITION Moved] Stirrup", line);
        Assert.DoesNotContain("Points", line);
    }

    /// <summary>A quest with one objective on Customs that holds the given points.</summary>
    private static async Task<RefreshPipelineFixture> RefreshedFixtureAsync(string? area, string? optional)
    {
        var fixture = new RefreshPipelineFixture()
            .WithWikiPages(("Stirrup", Page("Customs", "* Locate the [[ATM]]")))
            .WithTasks(RefreshPipelineFixture.Task(QuestId, "Stirrup"))
            .WithTraders((PraporId, "Prapor"))
            .WithDatabase(("Stirrup", QuestId));

        var first = await fixture.RefreshAsync();
        Assert.True(first.Success, first.ErrorMessage);

        using (var connection = new SqliteConnection($"Data Source={fixture.DatabasePath}"))
        {
            connection.Open();
            using var cmd = new SqliteCommand(
                "UPDATE QuestObjectives SET LocationPoints = @Area, OptionalPoints = @Optional", connection);
            cmd.Parameters.AddWithValue("@Area", (object?)area ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@Optional", (object?)optional ?? DBNull.Value);
            Assert.Equal(1, cmd.ExecuteNonQuery());
        }

        SqliteConnection.ClearAllPools();
        return fixture;
    }

    /// <summary>Refreshes from an edited page and returns the one position line of the run log.</summary>
    private static async Task<string> PositionLineAfterAsync(RefreshPipelineFixture fixture, string page)
    {
        var result = await fixture.WithWikiPages(("Stirrup", page)).RefreshAsync();
        Assert.True(result.Success, result.ErrorMessage);
        return Assert.Single(File.ReadAllLines(result.LogPath!), line => line.Contains("[POSITION "));
    }

    private static string Page(string location, params string[] objectives) =>
        "{{Infobox quest\n|given by = [[Prapor]]\n|location = [[" + location + "]]\n}}\n"
        + "==Objectives==\n" + string.Join("\n", objectives) + "\n";
}
