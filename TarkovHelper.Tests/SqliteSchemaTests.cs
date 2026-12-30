using Microsoft.Data.Sqlite;
using static TarkovHelper.Services.SqliteSchema;

namespace TarkovHelper.Tests;

/// <summary>
/// The two checks that every service reading tarkov_data.db uses to find out what a published
/// database has.
/// </summary>
public sealed class SqliteSchemaTests
{
    private static SqliteConnection Database()
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        using var create = connection.CreateCommand();
        create.CommandText =
            "CREATE TABLE Quests (Id TEXT PRIMARY KEY, NameKO TEXT); CREATE VIEW QuestView AS SELECT Id FROM Quests";
        create.ExecuteNonQuery();
        return connection;
    }

    [Theory]
    [InlineData("Quests", true)]
    [InlineData("quests", false)]
    [InlineData("Items", false)]
    [InlineData("QuestView", false)]
    public async Task A_table_is_found_by_its_exact_name(string tableName, bool expected)
    {
        await using var connection = Database();

        Assert.Equal(expected, await TableExistsAsync(connection, tableName));
    }

    [Theory]
    [InlineData("Quests", "NameKO", true)]
    // QuestObjectiveDbService asks for NameKo, and the published column is NameKO.
    [InlineData("Quests", "NameKo", true)]
    [InlineData("Quests", "NameJa", false)]
    [InlineData("Items", "NameKO", false)]
    public async Task A_column_is_found_in_any_case(string tableName, string columnName, bool expected)
    {
        await using var connection = Database();

        Assert.Equal(expected, await ColumnExistsAsync(connection, tableName, columnName));
    }
}
