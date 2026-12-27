using System.IO;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using TarkovDBEditor.Services;

namespace TarkovHelper.Tests;

/// <summary>
/// The section that a refresh publishes for each quest: what the wiki field says, and which
/// quests without a level are main tasks (R1 and R2 of
/// 2026-12-26-quest-loyalty-sections.requirements.md). Also the check of the result against the
/// JSON API (R4).
/// </summary>
public sealed class QuestLoyaltySectionTests
{
    private const string PraporId = "54cb50c76803fa8b248b4571";
    private const string RefId = "6617beeaa9cfa777ca915b7c";

    #region The wiki field

    [Theory]
    [InlineData("1", 1)]
    [InlineData("4", 4)]
    [InlineData(" 2 ", 2)]
    public void A_level_in_the_field_is_read(string text, int level)
    {
        var field = WikiQuestService.ExtractLoyaltyRequirement(RefreshPipelineFixture.Page(llRequirement: text));

        Assert.Equal(new WikiLoyaltyRequirement(IsEmptyField: false, level, UnexpectedText: null), field);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void An_empty_field_is_not_a_missing_one(string text)
    {
        var field = WikiQuestService.ExtractLoyaltyRequirement(RefreshPipelineFixture.Page(llRequirement: text));

        Assert.Equal(WikiLoyaltyRequirement.Empty, field);
        Assert.NotEqual(WikiLoyaltyRequirement.Missing, field);
    }

    [Fact]
    public void A_page_without_the_field_reads_as_missing()
    {
        Assert.Equal(
            WikiLoyaltyRequirement.Missing,
            WikiQuestService.ExtractLoyaltyRequirement(RefreshPipelineFixture.Page(llRequirement: null)));
        Assert.Equal(WikiLoyaltyRequirement.Missing, WikiQuestService.ExtractLoyaltyRequirement(""));
    }

    [Theory]
    [InlineData("5")]
    [InlineData("0")]
    [InlineData("LL2")]
    [InlineData("<!-- 2 -->")]
    public void Any_other_text_reads_as_missing_and_is_kept_for_the_log(string text)
    {
        var field = WikiQuestService.ExtractLoyaltyRequirement(RefreshPipelineFixture.Page(llRequirement: text));

        Assert.False(field.IsEmptyField);
        Assert.Null(field.Level);
        Assert.Equal(text, field.UnexpectedText);
    }

    [Fact]
    public void An_empty_field_does_not_take_the_text_of_the_next_line()
    {
        var page = "{{Infobox quest\r\n|LL requirement  =\r\n|previous = 3\r\n}}";

        Assert.Equal(WikiLoyaltyRequirement.Empty, WikiQuestService.ExtractLoyaltyRequirement(page));
    }

    #endregion

    #region The published value

    [Fact]
    public async Task A_level_and_an_empty_field_become_a_level_and_a_main_task()
    {
        using var fixture = Fixture(
            ("Easy Work", "1"), ("Hard Work", "4"), ("The Story", ""));

        await RefreshAsync(fixture);

        var sections = fixture.ReadQuestColumn("LoyaltySection");
        Assert.Equal("LL1", sections["Easy Work"]);
        Assert.Equal("LL4", sections["Hard Work"]);
        Assert.Equal("Main", sections["The Story"]);
    }

    [Fact]
    public async Task A_page_without_the_field_has_no_section_although_its_trader_has_levels()
    {
        using var fixture = Fixture(("Easy Work", "1"), ("No Field", null));

        await RefreshAsync(fixture);

        Assert.Null(fixture.ReadQuestColumn("LoyaltySection")["No Field"]);
    }

    [Fact]
    public async Task An_empty_field_of_a_trader_without_levels_gives_no_section()
    {
        using var fixture = new RefreshPipelineFixture()
            .WithWikiPages(
                ("Easy Work", RefreshPipelineFixture.Page(llRequirement: "1")),
                ("Arena Work", RefreshPipelineFixture.Page(trader: "Ref", llRequirement: "")))
            .WithTasks(
                RefreshPipelineFixture.Task("task-1", "Easy Work"),
                RefreshPipelineFixture.Task("task-2", "Arena Work", traderId: RefId))
            .WithTraders((PraporId, "Prapor"), (RefId, "Ref"))
            .WithDatabase(("Easy Work", "task-1"), ("Arena Work", "task-2"));

        await RefreshAsync(fixture);

        var sections = fixture.ReadQuestColumn("LoyaltySection");
        Assert.Equal("LL1", sections["Easy Work"]);
        Assert.Null(sections["Arena Work"]);
    }

    [Fact]
    public async Task A_quest_that_the_api_does_not_serve_is_never_a_main_task()
    {
        using var fixture = new RefreshPipelineFixture()
            .WithWikiPages(
                ("Easy Work", RefreshPipelineFixture.Page(llRequirement: "1")),
                ("Season Story", RefreshPipelineFixture.SeasonalPage(llRequirement: "")),
                ("Season Work", RefreshPipelineFixture.SeasonalPage(llRequirement: "3")))
            .WithTasks(RefreshPipelineFixture.Task("task-1", "Easy Work"))
            .WithTraders((PraporId, "Prapor"))
            .WithDatabase(("Easy Work", "task-1"));

        await RefreshAsync(fixture);

        var sections = fixture.ReadQuestColumn("LoyaltySection");
        Assert.Null(sections["Season Story"]);
        Assert.Equal("LL3", sections["Season Work"]);
    }

    [Fact]
    public async Task A_refresh_clears_the_section_of_a_page_that_lost_its_field()
    {
        using var fixture = Fixture(("Easy Work", "1"), ("Hard Work", "4"));
        await RefreshAsync(fixture);

        fixture.WithWikiPages(
            ("Easy Work", RefreshPipelineFixture.Page(llRequirement: "1")),
            ("Hard Work", RefreshPipelineFixture.Page(llRequirement: null)));
        await RefreshAsync(fixture);

        Assert.Null(fixture.ReadQuestColumn("LoyaltySection")["Hard Work"]);
    }

    [Fact]
    public async Task Unexpected_field_text_is_named_in_the_run_log()
    {
        using var fixture = Fixture(("Easy Work", "1"), ("Odd Work", "5"));

        var result = await RefreshAsync(fixture);

        Assert.Null(fixture.ReadQuestColumn("LoyaltySection")["Odd Work"]);
        Assert.Contains("[LL REQUIREMENT] 'Odd Work' holds '5'", File.ReadAllText(result.LogPath!));
    }

    [Fact]
    public async Task The_editor_shows_the_column()
    {
        using var fixture = Fixture(("Easy Work", "1"), ("Hard Work", "4"));

        await RefreshAsync(fixture);

        var schema = Assert.Single(fixture.Query("SELECT SchemaJson FROM _schema_meta WHERE TableName = 'Quests'"))[0];
        Assert.Contains("LoyaltySection", schema);
    }

    #endregion

    #region The check against the JSON API

    [Fact]
    public async Task Quests_that_share_a_variable_and_a_section_agree()
    {
        using var fixture = CheckFixture(
            ("Easy One", "1", "Prapor", "v1"), ("Easy Two", "1", "Prapor", "v1"),
            ("Hard One", "4", "Prapor", "v4"), ("Hard Two", "4", "Prapor", "v4"),
            ("Alone", "2", "Prapor", "v2"), ("No Variable", "3", "Prapor", null));

        var log = File.ReadAllText((await RefreshAsync(fixture)).LogPath!);

        Assert.Contains(
            "Loyalty sections compared with the JSON API: 4 quests in 2 groups (1 not comparable). Groups that disagree: 0",
            log);
        Assert.DoesNotContain("[SECTION DISAGREES]", log);
    }

    [Fact]
    public async Task A_quest_that_differs_from_its_group_is_named_and_keeps_its_value()
    {
        // The shape of The Tarkov Butcher: its page lacks the field, and its variable is the one
        // of the LL2 quests.
        using var fixture = CheckFixture(
            ("Work One", "2", "Prapor", "v2"), ("Work Two", "2", "Prapor", "v2"),
            ("The Butcher", null, "Prapor", "v2"));

        var log = File.ReadAllText((await RefreshAsync(fixture)).LogPath!);

        Assert.Contains(
            "[SECTION DISAGREES] 'The Butcher' (Prapor, no section): "
            + "the other quests that wait for variable v2 are Prapor, LL2.",
            log);
        Assert.Contains("Groups that disagree: 1", log);
        Assert.Null(fixture.ReadQuestColumn("LoyaltySection")["The Butcher"]);
    }

    [Fact]
    public async Task A_group_with_quests_of_two_traders_disagrees()
    {
        using var fixture = CheckFixture(
            ("Work One", "2", "Prapor", "v2"), ("Work Two", "2", "Prapor", "v2"),
            ("Arena Work", "2", "Ref", "v2"));

        var log = File.ReadAllText((await RefreshAsync(fixture)).LogPath!);

        Assert.Contains("[SECTION DISAGREES] 'Arena Work' (Ref, LL2)", log);
    }

    [Fact]
    public async Task A_group_without_a_majority_names_all_its_quests()
    {
        using var fixture = CheckFixture(
            ("Work One", "1", "Prapor", "v2"), ("Work Two", "2", "Prapor", "v2"));

        var log = File.ReadAllText((await RefreshAsync(fixture)).LogPath!);

        Assert.Contains("[SECTION DISAGREES] 'Work One' (Prapor, LL1), 'Work Two' (Prapor, LL2)", log);
    }

    [Fact]
    public async Task The_report_reaches_the_log_that_the_diff_tool_reads()
    {
        using var fixture = CheckFixture(
            ("Work One", "2", "Prapor", "v2"), ("Work Two", "2", "Prapor", "v2"),
            ("Odd Work", "5", "Prapor", "v2"));

        await RefreshAsync(fixture);

        var path = Assert.Single(Directory.GetFiles(Path.Combine(fixture.WikiDataDir, "logs"), "refresh_*.json"));
        var log = JsonNode.Parse(File.ReadAllText(path))!;
        Assert.Equal(3, (int)log["loyaltySectionCheck"]!["QuestsCompared"]!);
        Assert.Equal(
            "Odd Work",
            (string)log["loyaltySectionCheck"]!["Disagreements"]![0]!["Quests"]![0]!["Quest"]!);
        Assert.Equal("5", (string)log["unexpectedLoyaltyFields"]![0]!["Text"]!);
    }

    [Theory]
    // No two quests share a variable, which is what reading the wrong id gives.
    [InlineData("v1", "v2", "1")]
    // The task cache carries no variables.
    [InlineData(null, null, "1")]
    // The pages lost the field, so every group agrees on nothing.
    [InlineData("v1", "v1", null)]
    public async Task A_run_that_compares_no_quest_fails_before_it_writes(
        string? firstVariable, string? secondVariable, string? llRequirement)
    {
        using var fixture = CheckFixture(
            ("Work One", llRequirement, "Prapor", firstVariable),
            ("Work Two", llRequirement, "Prapor", secondVariable));

        var result = await fixture.RefreshAsync(addComparablePair: false);

        Assert.False(result.Success);
        Assert.Contains("compared the loyalty section of no quest", result.ErrorMessage);
        Assert.False(fixture.TableExists("QuestTraderRequirements"));
    }

    private static RefreshPipelineFixture CheckFixture(
        params (string Title, string? LlRequirement, string Trader, string? Variable)[] quests)
    {
        string TraderId(string name) => name == "Ref" ? RefId : PraporId;
        return new RefreshPipelineFixture()
            .WithWikiPages(quests
                .Select(q => (q.Title, RefreshPipelineFixture.Page(q.Trader, llRequirement: q.LlRequirement)))
                .ToArray())
            .WithTasks(quests
                .Select((q, i) => RefreshPipelineFixture.Task(
                    $"task-{i}", q.Title, TraderId(q.Trader),
                    variables: q.Variable == null ? Array.Empty<string>() : new[] { q.Variable }))
                .ToArray())
            .WithTraders((PraporId, "Prapor"), (RefId, "Ref"))
            .WithDatabase(quests.Select((q, i) => (q.Title, (string?)$"task-{i}")).ToArray());
    }

    #endregion

    /// <summary>One quest of Prapor for each page, each served by the JSON API.</summary>
    private static RefreshPipelineFixture Fixture(params (string Title, string? LlRequirement)[] quests) =>
        new RefreshPipelineFixture()
            .WithWikiPages(quests
                .Select(q => (q.Title, RefreshPipelineFixture.Page(llRequirement: q.LlRequirement)))
                .ToArray())
            .WithTasks(quests
                .Select((q, i) => RefreshPipelineFixture.Task($"task-{i}", q.Title))
                .ToArray())
            .WithTraders((PraporId, "Prapor"))
            .WithDatabase(quests.Select((q, i) => (q.Title, (string?)$"task-{i}")).ToArray());

    private static async Task<RefreshResult> RefreshAsync(RefreshPipelineFixture fixture)
    {
        var result = await fixture.RefreshAsync();
        Assert.True(result.Success, result.ErrorMessage);
        return result;
    }
}
