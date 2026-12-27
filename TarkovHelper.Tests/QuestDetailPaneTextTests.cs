using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Data.Sqlite;
using TarkovHelper.Models;
using TarkovHelper.Services;

namespace TarkovHelper.Tests;

/// <summary>
/// The words of the quest detail pane (2026-12-27-quest-detail-pane.md, R14 and R18). The pane
/// used to write English literals beside a localized quest name. It also named a trader in English
/// above a Requirements line that named the same trader in Korean.
/// </summary>
public sealed class QuestDetailPaneTextTests
{
    private static readonly XNamespace Presentation =
        "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml2006 =
        "http://schemas.microsoft.com/winfx/2006/xaml";

    #region The strings

    /// <summary>
    /// The table of R14, byte for byte: these are the approved words, so a change of one is a
    /// decision and not an edit.
    /// </summary>
    [Theory]
    [InlineData("QuestDetailEmpty", "Select a quest to view details", "퀘스트를 선택하면 상세 정보가 표시됩니다", "クエストを選択すると詳細が表示されます")]
    [InlineData("QuestDetailWikiButton", "Wiki", "위키", "Wiki")]
    [InlineData("QuestDetailCompleteButton", "Mark Complete", "완료 처리", "完了にする")]
    [InlineData("Reset", "Reset", "리셋", "リセット")]
    [InlineData("QuestDetailTraderLabel", "Trader:", "트레이더:", "トレーダー:")]
    [InlineData("QuestDetailStatusLabel", "Status:", "상태:", "ステータス:")]
    [InlineData("MapLabel", "Map:", "맵:", "マップ:")]
    [InlineData("QuestDetailObjectives", "Objectives", "목표", "目標")]
    [InlineData("QuestDetailOptional", "Optional", "선택 사항", "任意")]
    [InlineData("QuestDetailRequiredItems", "Required Items", "필요 아이템", "必要アイテム")]
    [InlineData("QuestDetailRequirements", "Requirements", "요구 조건", "必要条件")]
    [InlineData("QuestDetailPrerequisites", "Prerequisites", "선행 퀘스트", "先行クエスト")]
    [InlineData("QuestDetailOrGroup", "OR Group", "OR 그룹", "ORグループ")]
    [InlineData("QuestDetailNextQuests", "Next Quests", "후속 퀘스트", "後続クエスト")]
    [InlineData("QuestDetailFailsWarning", "Completing this quest fails these quests:", "이 퀘스트를 완료하면 아래 퀘스트가 실패 처리됩니다.", "このクエストを完了すると、以下のクエストは失敗になります。")]
    [InlineData("QuestDetailOtherChoices", "Other Choices", "다른 선택", "他の選択肢")]
    [InlineData("QuestDetailMutuallyExclusive", "Mutually Exclusive", "상호 배타적", "相互排他")]
    public void Every_text_has_its_approved_words_in_each_language(
        string key, string english, string korean, string japanese)
    {
        var property = typeof(LocalizationService).GetProperty(key);
        Assert.True(property != null, $"LocalizationService has no property '{key}'");

        string In(AppLanguage language)
            => (string)property!.GetValue(TestLocalization.WithLanguage(language))!;

        Assert.Equal(english, In(AppLanguage.EN));
        Assert.Equal(korean, In(AppLanguage.KO));
        Assert.Equal(japanese, In(AppLanguage.JA));
    }

    [Theory]
    [InlineData("Handover", "Hand over", "제출", "納品")]
    [InlineData("Required", "Required", "필요", "必要")]
    [InlineData("Optional", "Optional", "선택 사항", "任意")]
    // A kind that a later publish adds has no words yet. It shows as the data spells it.
    [InlineData("Plant", "Plant", "Plant", "Plant")]
    [InlineData("", "", "", "")]
    public void An_item_row_says_what_the_quest_does_with_the_item(
        string kind, string english, string korean, string japanese)
    {
        Assert.Equal(english, TestLocalization.WithLanguage(AppLanguage.EN).GetQuestItemKind(kind));
        Assert.Equal(korean, TestLocalization.WithLanguage(AppLanguage.KO).GetQuestItemKind(kind));
        Assert.Equal(japanese, TestLocalization.WithLanguage(AppLanguage.JA).GetQuestItemKind(kind));
    }

    /// <summary>
    /// The two blocks give one condition in two ways: in Next Quests the shown quest is the
    /// condition, and in Prerequisites the listed quest is.
    /// </summary>
    [Theory]
    [InlineData(PrerequisiteCondition.Accepted, AppLanguage.EN, "after this quest is accepted", "met when accepted")]
    [InlineData(PrerequisiteCondition.Accepted, AppLanguage.KO, "이 퀘스트를 수락한 뒤", "수락하면 충족")]
    [InlineData(PrerequisiteCondition.Accepted, AppLanguage.JA, "このクエストの受注後", "受注で達成")]
    [InlineData(PrerequisiteCondition.Failed, AppLanguage.EN, "after this quest fails", "met when failed")]
    [InlineData(PrerequisiteCondition.Failed, AppLanguage.KO, "이 퀘스트가 실패한 뒤", "실패하면 충족")]
    [InlineData(PrerequisiteCondition.Failed, AppLanguage.JA, "このクエストの失敗後", "失敗で達成")]
    [InlineData(PrerequisiteCondition.CompletedOrFailed, AppLanguage.EN, "after this quest is completed or failed", "met when completed or failed")]
    [InlineData(PrerequisiteCondition.CompletedOrFailed, AppLanguage.KO, "이 퀘스트를 완료하거나 실패한 뒤", "완료하거나 실패하면 충족")]
    [InlineData(PrerequisiteCondition.CompletedOrFailed, AppLanguage.JA, "このクエストの完了または失敗後", "完了または失敗で達成")]
    // The plain completion is what a reader expects, so it has no words.
    [InlineData(PrerequisiteCondition.Completed, AppLanguage.EN, "", "")]
    [InlineData(PrerequisiteCondition.Completed, AppLanguage.KO, "", "")]
    [InlineData(PrerequisiteCondition.Completed, AppLanguage.JA, "", "")]
    public void Every_note_has_its_approved_words_in_each_language(
        PrerequisiteCondition condition, AppLanguage language, string nextQuest, string prerequisite)
    {
        var loc = TestLocalization.WithLanguage(language);

        Assert.Equal(nextQuest, loc.GetNextQuestNote(condition));
        Assert.Equal(prerequisite, loc.GetPrerequisiteNote(condition));
    }

    #endregion

    #region The markup and the code that writes it

    /// <summary>
    /// The words that the markup of the pane may spell out, because they stay English in every
    /// language. Every other word comes from the localization service.
    /// </summary>
    private static readonly string[] SameInEveryLanguage = { "OR ", "FIR" };

    private static readonly string[] TextAttributes = { "Text", "Content", "Header", "ToolTip" };

    [Fact]
    public void The_markup_of_the_pane_spells_out_no_text_that_has_a_translation()
    {
        var literals = QuestDetailPaneMarkup.PaneElement().Descendants()
            .SelectMany(e => e.Attributes())
            .Where(a => TextAttributes.Contains(a.Name.LocalName) && !a.Value.StartsWith('{'))
            .Select(a => a.Value)
            // A sign, such as a check mark or a bracket, is not a word.
            .Where(text => text.Any(char.IsLetter))
            .Distinct()
            .Except(SameInEveryLanguage);

        Assert.Empty(literals);
    }

    /// <summary>
    /// A text control with a name and no text of its own is empty until the page writes to it. A
    /// title that nobody writes leaves a block without a heading, in every language.
    /// </summary>
    [Fact]
    public void Every_named_text_of_the_pane_is_written_by_the_page()
    {
        var page = SourceGuards.Read("TarkovHelper", "Pages", "QuestListPage.xaml.cs");
        var named = QuestDetailPaneMarkup.PaneElement().Descendants()
            .Where(e => e.Name == Presentation + "TextBlock" || e.Name == Presentation + "Button")
            .Where(e => !e.Attributes().Any(a => TextAttributes.Contains(a.Name.LocalName)))
            .Select(e => e.Attribute(Xaml2006 + "Name")?.Value)
            .OfType<string>()
            .ToList();

        Assert.Contains("TxtObjectivesHeader", named);
        Assert.Empty(named.Where(name => !Regex.IsMatch(page, $@"\b{name}\.(Text|Content) = ")));
    }

    /// <summary>
    /// A text that is the same for every quest has one place in the page. A block updater that
    /// writes one would hide it from a reader who adds or translates a title.
    /// </summary>
    [Fact]
    public void The_fixed_texts_of_the_pane_are_written_in_one_method()
    {
        var page = SourceGuards.Read("TarkovHelper", "Pages", "QuestListPage.xaml.cs");
        var rest = page.Replace(
            SourceGuards.MemberBody(page, "void UpdateDetailPaneTexts("), string.Empty, StringComparison.Ordinal);
        var named = QuestDetailPaneMarkup.PaneElement().Descendants()
            .Select(e => e.Attribute(Xaml2006 + "Name")?.Value)
            .OfType<string>();

        Assert.Empty(named.Where(name => Regex.IsMatch(rest, $@"\b{name}\.(Text|Content) = _loc\.\w+;")));
    }

    /// <summary>
    /// The words must be right at three moments. The first is when the tab opens for the first
    /// time, before a quest is selected. The second is a language change while the tab shows. The
    /// third is a return to the tab after a change that the unsubscribed page did not hear. The
    /// first and the third are the same event, and only its first statement comes before both the
    /// early return and the first await.
    /// </summary>
    [Fact]
    public void The_texts_are_written_when_the_tab_opens_and_when_the_language_changes()
    {
        var page = SourceGuards.Read("TarkovHelper", "Pages", "QuestListPage.xaml.cs");

        var loaded = Regex.Replace(
            SourceGuards.MemberBody(page, "void QuestListPage_Loaded("), @"//[^\n]*", string.Empty);
        Assert.Matches(@"^\{\s*UpdateFixedTexts\(\);", loaded);

        Assert.Contains(
            "UpdateFixedTexts();",
            SourceGuards.MemberBody(page, "void OnLanguageChanged("),
            StringComparison.Ordinal);
        Assert.Contains(
            "UpdateDetailPaneTexts();",
            SourceGuards.MemberBody(page, "void UpdateFixedTexts("),
            StringComparison.Ordinal);
    }

    /// <summary>
    /// The rows of the list cache the quest names, and the pane builds its names again. A return
    /// that keeps the old rows leaves the list in the old language beside a pane in the new one.
    /// The return therefore builds the rows again. A refresh of the names and the statuses is not
    /// enough, because the page can also have missed a database update that changes the quests.
    /// </summary>
    [Fact]
    public void A_return_to_the_tab_builds_the_rows_again()
    {
        var page = SourceGuards.Read("TarkovHelper", "Pages", "QuestListPage.xaml.cs");
        var loaded = Regex.Replace(
            SourceGuards.MemberBody(page, "void QuestListPage_Loaded("), @"//[^\n]*", string.Empty);

        var returned = SourceGuards.MemberBody(loaded, "if (_isUnloaded)");
        Assert.Matches(@"if \(_isDataLoaded\) ReloadFromDatabase\(\);", returned);
        Assert.Contains(
            "CreateQuestViewModel(t, pass)", SourceGuards.MemberBody(page, "void LoadQuests("), StringComparison.Ordinal);
    }

    #endregion

    #region Trader names

    private static readonly TarkovTrader Skier = new()
    {
        Id = LoyaltyFixtures.Skier, Name = "Skier", NameKo = "스키어", NameJa = null,
    };

    [Theory]
    [InlineData(AppLanguage.EN, "Skier")]
    [InlineData(AppLanguage.KO, "스키어")]
    // Without a Japanese name the trader keeps the English one.
    [InlineData(AppLanguage.JA, "Skier")]
    public void A_trader_has_the_name_of_the_apps_language_or_the_English_one(
        AppLanguage language, string expected)
        => Assert.Equal(expected, LocalizationService.GetTraderName(language, Skier, "fallback"));

    [Fact]
    public void A_trader_that_the_table_does_not_have_keeps_the_name_of_the_quest()
        => Assert.Equal(
            "New Trader", LocalizationService.GetTraderName(AppLanguage.KO, null, "New Trader"));

    [Fact]
    public void The_pane_never_shows_the_English_trader_of_a_quest_directly()
    {
        var page = SourceGuards.Read("TarkovHelper", "Pages", "QuestListPage.xaml.cs");

        Assert.DoesNotMatch(@"TxtDetailTrader\.Text = \w+\.Trader;", page);
        Assert.DoesNotMatch(@"TraderName = \w+\.Trader\b", page);
    }

    /// <summary>
    /// A quest names its trader by nickname only. A nickname that the Traders table spells in
    /// another way would leave that trader in English in the fixed part, silently.
    /// </summary>
    [Fact]
    public void Every_quest_giver_of_the_published_data_is_found_by_name()
    {
        using var connection = new SqliteConnection($"Data Source={TestSeed.DatabasePath};Mode=ReadOnly");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText =
            @"SELECT DISTINCT q.Trader FROM Quests q
              WHERE q.Trader IS NOT NULL AND q.Trader <> ''
                AND NOT EXISTS (SELECT 1 FROM Traders t
                                WHERE t.Name = q.Trader COLLATE NOCASE
                                  AND t.NameKO IS NOT NULL AND t.NameKO <> '')";
        var missing = new List<string>();
        using var reader = command.ExecuteReader();
        while (reader.Read()) missing.Add(reader.GetString(0));

        Assert.Empty(missing);
    }

    #endregion
}
