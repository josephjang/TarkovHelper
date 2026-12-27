using Microsoft.Data.Sqlite;
using TarkovHelper.Models;
using TarkovHelper.Services;

namespace TarkovHelper.Tests;

/// <summary>
/// How the app reads a quest's section: the column when the database has it, nothing when it does
/// not, and no section for a text this build does not know (R5). Also the text form the settings
/// store a set of sections in.
/// </summary>
public sealed class LoyaltySectionReadTests
{
    /// <summary>
    /// An in-memory Quests table with the columns the base load names without checking, plus the
    /// section column when <paramref name="withColumn"/> asks for it.
    /// </summary>
    private static SqliteConnection Database(bool withColumn, params (string Name, string? Section)[] quests)
    {
        var connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();

        using (var create = connection.CreateCommand())
        {
            create.CommandText = $@"
                CREATE TABLE Quests (
                    Id TEXT PRIMARY KEY, Name TEXT, NameKO TEXT, NameJA TEXT,
                    Trader TEXT, Location TEXT, MinLevel INTEGER, MinScavKarma REAL,
                    KappaRequired INTEGER, Faction TEXT{(withColumn ? ", LoyaltySection TEXT" : "")})";
            create.ExecuteNonQuery();
        }

        foreach (var (name, section) in quests)
        {
            using var insert = connection.CreateCommand();
            insert.CommandText = withColumn
                ? "INSERT INTO Quests (Id, Name, Trader, LoyaltySection) VALUES ($name, $name, 'Prapor', $section)"
                : "INSERT INTO Quests (Id, Name, Trader) VALUES ($name, $name, 'Prapor')";
            insert.Parameters.AddWithValue("$name", name);
            if (withColumn) insert.Parameters.AddWithValue("$section", (object?)section ?? DBNull.Value);
            insert.ExecuteNonQuery();
        }

        return connection;
    }

    [Theory]
    [InlineData("LL1", LoyaltySection.LL1)]
    [InlineData("LL2", LoyaltySection.LL2)]
    [InlineData("LL3", LoyaltySection.LL3)]
    [InlineData("LL4", LoyaltySection.LL4)]
    [InlineData("Main", LoyaltySection.Main)]
    [InlineData(null, LoyaltySection.Other)]
    // Later data may add a value. A released build must show such a quest, not misplace it: "5"
    // is the case Enum.TryParse would read as Main.
    [InlineData("LL5", LoyaltySection.Other)]
    [InlineData("5", LoyaltySection.Other)]
    [InlineData("main", LoyaltySection.Other)]
    [InlineData("", LoyaltySection.Other)]
    public async Task The_published_value_is_read_as_a_section(string? published, LoyaltySection expected)
    {
        await using var connection = Database(withColumn: true, ("Debut", published));

        var (quests, hasLoyaltySections) = await QuestDbService.LoadBaseQuestsAsync(connection);

        Assert.Equal(expected, Assert.Single(quests).LoyaltySection);
        Assert.True(hasLoyaltySections);
    }

    [Fact]
    public async Task A_database_without_the_column_loads_its_quests_and_reports_no_sections()
    {
        await using var connection = Database(withColumn: false, ("Debut", null), ("Checking", null));

        var (quests, hasLoyaltySections) = await QuestDbService.LoadBaseQuestsAsync(connection);

        Assert.False(hasLoyaltySections);
        Assert.Equal(new[] { "Checking", "Debut" }, quests.Select(q => q.Name));
        Assert.All(quests, q => Assert.Equal(LoyaltySection.Other, q.LoyaltySection));
    }

    [Fact]
    public void The_order_is_the_games_and_holds_every_section_once()
    {
        Assert.Equal(
            new[]
            {
                LoyaltySection.LL1, LoyaltySection.LL2, LoyaltySection.LL3, LoyaltySection.LL4,
                LoyaltySection.Main, LoyaltySection.Other,
            },
            LoyaltySections.InOrder);
        Assert.Equal(Enum.GetValues<LoyaltySection>().Order(), LoyaltySections.InOrder.Order());
    }

    // The map's drawer sorts by this key, and the quest list and the chips read the list itself.
    [Fact]
    public void The_sort_key_of_a_section_is_its_position_in_the_order()
        => Assert.Equal(
            Enumerable.Range(0, LoyaltySections.InOrder.Count),
            LoyaltySections.InOrder.Select(LoyaltySections.Rank));

    [Fact]
    public void A_set_is_stored_as_the_published_names_in_display_order()
    {
        var stored = LoyaltySections.FormatSet(
            new HashSet<LoyaltySection> { LoyaltySection.Other, LoyaltySection.Main, LoyaltySection.LL2 });

        Assert.Equal("LL2,Main,Other", stored);
        Assert.Equal(
            new[] { LoyaltySection.LL2, LoyaltySection.Main, LoyaltySection.Other },
            LoyaltySections.ParseSet(stored).OrderBy(LoyaltySections.Rank));
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    // An unknown name is dropped. Reading it as Other would collapse or select a real section.
    [InlineData("LL9,LL1,3", "LL1")]
    [InlineData(" LL1 , LL1,,Main", "LL1,Main")]
    public void An_unknown_name_in_a_stored_set_is_ignored(string? stored, string expected)
        => Assert.Equal(expected, LoyaltySections.FormatSet(LoyaltySections.ParseSet(stored)));
}
