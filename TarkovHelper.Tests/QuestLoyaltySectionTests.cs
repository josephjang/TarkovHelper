using System.IO;
using System.Threading.Tasks;
using TarkovDBEditor.Services;

namespace TarkovHelper.Tests;

/// <summary>
/// The section that a refresh publishes for each quest: what the wiki field says, and which
/// quests without a level are main tasks (R1 and R2 of
/// 2026-12-26-quest-loyalty-sections.requirements.md).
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

        Assert.Equal(new WikiLoyaltyRequirement(HasField: true, level, UnexpectedText: null), field);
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

        Assert.False(field.HasField);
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
