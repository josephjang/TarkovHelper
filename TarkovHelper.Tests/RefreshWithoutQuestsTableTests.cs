using System.Threading.Tasks;
using Microsoft.Data.Sqlite;

namespace TarkovHelper.Tests;

/// <summary>
/// A refresh of a database that has no Quests table yet. The refresh reads the old quest
/// locations before it creates the table, so that read has to accept that the table is missing.
/// </summary>
public sealed class RefreshWithoutQuestsTableTests
{
    [Fact]
    public async Task The_first_refresh_creates_the_quests()
    {
        using var fixture = new RefreshPipelineFixture()
            .WithWikiPages(("Stirrup", RefreshPipelineFixture.Page()))
            .WithTasks(RefreshPipelineFixture.Task("5c0be13186f7746309d759c8", "Stirrup"))
            .WithTraders(("54cb50c76803fa8b248b4571", "Prapor"))
            .WithDatabase();

        using (var connection = new SqliteConnection($"Data Source={fixture.DatabasePath}"))
        {
            connection.Open();
            using var cmd = new SqliteCommand("DROP TABLE Quests", connection);
            cmd.ExecuteNonQuery();
        }

        SqliteConnection.ClearAllPools();

        var result = await fixture.RefreshAsync();

        Assert.True(result.Success, result.ErrorMessage);
        var row = Assert.Single(
            fixture.Query("SELECT Name FROM Quests"),
            r => !RefreshPipelineFixture.ComparablePair.Contains(r[0]));
        Assert.Equal("Stirrup", row[0]);
    }
}
