using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using TarkovHelper.Services;

namespace TarkovHelper.Tests;

/// <summary>
/// Completeness guard for the header/tab/settings strings added by the top-bar
/// redesign (LocalizationService.Header.cs): every key must resolve to a non-empty,
/// non-placeholder string in all three languages, and format keys must keep their
/// {0} slot. Also pins how the title-bar update pill assembles those strings
/// (<see cref="HeaderUpdatePill"/>), where the spoken name and the visible label
/// have to agree.
/// </summary>
public class LocalizationHeaderStringsTests
{
    private static readonly string[] HeaderKeys =
    {
        // Tabs
        "TabQuests", "TabHideout", "TabItems", "TabCollector", "TabMap",
        // Title bar
        "HeaderPvpZone", "HeaderPveZone", "HeaderPvpSeason",
        "HeaderPvpTooltip", "HeaderPveTooltip", "HeaderPvpSeasonTooltip",
        "HeaderActiveProfile", "HeaderProfileMenuTooltip", "HeaderProfileChangedFromLogsFormat",
        "HeaderProfileSourceManual", "HeaderProfileSourceAutomatic",
        "HeaderProfileSelected", "HeaderProfileUnselected",
        "HeaderProfileTooltip", "HeaderProfileName", "HeaderLevelShort", "HeaderVersionTooltipIdle",
        "HeaderVersionTooltipInstall", "HeaderVersionTooltipCheckFailed",
        "HeaderUpdateAvailableFormat", "HeaderChecking",
        // Superseded-build escalation of the update pill (feature-versioned-data-channel.md)
        "HeaderUpdateForDataLabel", "HeaderUpdateForDataTooltipFormat", "UpdateStatusDataEnded",
        // Sync status chip
        "SyncStatusOff", "SyncStatusWatching", "SyncStatusMatching", "SyncStatusInRaid",
        "SyncStatusTooltip",
        // Profile drawer
        "ProfileLevelLabel", "ProfileScavRepLabel", "ProfileDspLabel",
        "ProfileEditionLabel", "ProfilePrestigeLabel", "ProfileLoyaltyLabel",
        // Quest detail Requirements lines (LocalizationService.Quest.cs). They live in the other
        // partial but are checked by the same completeness rule, and the loyalty line arrived
        // beside two English literals that moved here with it
        // (feature-quest-loyalty-gating.spec.md).
        "RequirementEditionFormat", "RequirementExcludedEditionFormat", "RequirementPrestigeFormat",
        "RequirementFactionFormat",
        "RequirementLevelFormat", "RequirementScavKarmaFormat", "RequirementLoyaltyFormat",
        // Quest detail Kappa section and the Kappa quest list window
        // (feature-kappa-collector-1-1.spec.md, Design 4): one count, one label, app-wide.
        "KappaProgressHeading", "KappaCountFormat", "ShowKappaQuests", "KappaQuestListTitle",
        // Collector page (LocalizationService.Collector.cs), the page's first strings of its own
        "CollectorUnlockHeading", "CollectorIncludePrerequisites", "CollectorIncludePrerequisitesTip",
        "CollectorStatsFormat", "CollectorScopeWithPrerequisites", "CollectorScopeCollectorOnly",
        // Settings pre-existing rows (migrated from inline switches; the overlay
        // title reuses the Core "Settings" property)
        "Settings", "SettingsLogFolderLabel", "SettingsLogFolderDesc",
        "SettingsAutoDetectButton", "SettingsBrowseButton", "SettingsResetLogFolderButton",
        // Settings additions
        "SettingsLanguageLabel", "SettingsSupportLabel", "SettingsSupportDesc",
        "SettingsSupportButton", "SettingsUpdateLabel", "SettingsCurrentVersionFormat",
        "SettingsCheckUpdateButton", "SettingsUpdateToFormat", "UpdateStatusUpToDate",
        "UpdateStatusAvailable", "UpdateStatusFailed", "TimeJustNow",
        "TimeMinutesAgoFormat", "SettingsDangerZoneLabel", "SettingsResetProgressDesc",
        "SettingsResetProgressButton",
        // Profile reset dialog (feature-complete-profile-reset.md)
        "ProfileResetDialogTitle", "ProfileResetTargetFormat", "ProfileResetCategories",
        "ProfileResetSurvivorsNote", "ProfileResetRaidWarning", "ProfileResetConfirmButtonFormat",
        "ProfileResetWorking", "ProfileResetSuccessFormat", "ProfileResetFailedText",
        "ProfileResetAbandonedText",
    };

    private static readonly string[] FormatKeys =
    {
        "HeaderProfileChangedFromLogsFormat", "HeaderVersionTooltipInstall", "HeaderUpdateAvailableFormat",
        "HeaderUpdateForDataTooltipFormat",
        "SettingsCurrentVersionFormat", "SettingsUpdateToFormat", "TimeMinutesAgoFormat",
        "ProfileResetTargetFormat", "ProfileResetSuccessFormat", "ProfileResetConfirmButtonFormat",
        "RequirementEditionFormat", "RequirementExcludedEditionFormat", "RequirementPrestigeFormat",
        "RequirementFactionFormat",
        "RequirementLevelFormat", "RequirementScavKarmaFormat", "RequirementLoyaltyFormat",
        "KappaCountFormat", "KappaQuestListTitle", "CollectorStatsFormat",
    };

    /// <summary>
    /// The Requirements lines and how many slots each of them fills. A translation that dropped
    /// {2} would silently print a requirement with no current value beside it, which reads as a
    /// met requirement.
    /// </summary>
    public static IEnumerable<object[]> RequirementFormatSlots() =>
        from language in new[] { AppLanguage.EN, AppLanguage.KO, AppLanguage.JA }
        from key in new[]
        {
            ("RequirementEditionFormat", 1),
            ("RequirementExcludedEditionFormat", 1),
            ("RequirementPrestigeFormat", 2),
            ("RequirementFactionFormat", 1),
            ("RequirementLevelFormat", 2),
            ("RequirementScavKarmaFormat", 3),
            ("RequirementLoyaltyFormat", 3),
        }
        select new object[] { language, key.Item1, key.Item2 };

    [Theory]
    [MemberData(nameof(RequirementFormatSlots))]
    public void Requirement_lines_keep_every_slot_in_every_language(
        AppLanguage language, string key, int slots)
        => AssertKeepsEverySlot(language, key, slots);

    /// <summary>
    /// The Kappa and Collector strings that carry slots, and how many. The count fills two
    /// ({0} done of {1}); a translation that dropped the total would print a bare number, which
    /// reads as the total. The stats line fills five, the last being the scope word, so a
    /// translation that dropped it would name no scope at all.
    /// </summary>
    public static IEnumerable<object[]> KappaCollectorFormatSlots() =>
        from language in new[] { AppLanguage.EN, AppLanguage.KO, AppLanguage.JA }
        from key in new[]
        {
            ("KappaCountFormat", 2),
            ("KappaQuestListTitle", 2),
            ("CollectorStatsFormat", 5),
        }
        select new object[] { language, key.Item1, key.Item2 };

    [Theory]
    [MemberData(nameof(KappaCollectorFormatSlots))]
    public void Kappa_and_Collector_lines_keep_every_slot_in_every_language(
        AppLanguage language, string key, int slots)
        => AssertKeepsEverySlot(language, key, slots);

    private static void AssertKeepsEverySlot(AppLanguage language, string key, int slots)
    {
        var value = GetString(TestLocalization.WithLanguage(language), key);

        for (var slot = 0; slot < slots; slot++)
        {
            Assert.Contains("{" + slot + "}", value);
        }
    }

    #region Kappa and Collector wording (feature-kappa-collector-1-1.md, R4, R6 and R7)

    // Two sets that name two different things, and the wording rules keep them apart. The
    // thirteen flagged quests include Collector itself, so they are not Collector's
    // prerequisites (those are twelve). The detail pane used to read "Prerequisites: (x/13
    // completed)" over the thirteen, and the Collector page's stats line "Kappa Quests Only"
    // over Collector's own items: each label borrowed the other set's name.

    /// <summary>The strings about the thirteen flagged quests: they say "Kappa quests", never "prerequisites" (R4).</summary>
    private static readonly string[] KappaCountKeys =
    {
        "KappaProgressHeading", "KappaCountFormat", "ShowKappaQuests", "KappaQuestListTitle",
        "CollectorUnlockHeading",
    };

    /// <summary>The strings about the item list's scope: Collector's own items and its twelve prerequisites' items. They say "prerequisites", never "Kappa" (R6).</summary>
    private static readonly string[] CollectorScopeKeys =
    {
        "CollectorIncludePrerequisites", "CollectorIncludePrerequisitesTip", "CollectorStatsFormat",
        "CollectorScopeWithPrerequisites", "CollectorScopeCollectorOnly",
    };

    [Theory]
    [InlineData(AppLanguage.EN, "Prerequisite", "Pre-Quest")]
    [InlineData(AppLanguage.KO, "선행", "사전 퀘스트")]
    [InlineData(AppLanguage.JA, "先行", "前提")]
    public void No_Kappa_count_string_calls_the_flagged_quests_prerequisites(
        AppLanguage language, string forbidden, string alsoForbidden)
    {
        var loc = TestLocalization.WithLanguage(language);

        foreach (var key in KappaCountKeys)
        {
            var value = GetString(loc, key);
            Assert.DoesNotContain(forbidden, value, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(alsoForbidden, value, StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>
    /// The scope strings name the twelve for what they are, and none of them borrows the other
    /// set's name or the old label: "Kappa" would say the list is the thirteen, which it never
    /// is, and "Pre-Quest" is the label this replaced.
    /// </summary>
    [Theory]
    [InlineData(AppLanguage.EN, "prerequisite")]
    [InlineData(AppLanguage.KO, "선행")]
    [InlineData(AppLanguage.JA, "先行")]
    public void The_scope_strings_say_prerequisites_and_never_Kappa(AppLanguage language, string prerequisites)
    {
        var loc = TestLocalization.WithLanguage(language);

        foreach (var key in CollectorScopeKeys)
        {
            var value = GetString(loc, key);
            Assert.DoesNotContain("Kappa", value, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("카파", value, StringComparison.Ordinal);
            Assert.DoesNotContain("Pre-Quest", value, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains(prerequisites, loc.CollectorIncludePrerequisites, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(prerequisites, loc.CollectorScopeWithPrerequisites, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The Kappa wording 1.1 left true (R7, PD4), pinned byte for byte so a broader "Kappa"
    /// rewording cannot ride in beside the texts that phase did change. Both live in markup
    /// rather than on the localization service, so they are pinned where they are written:
    /// the quest row's badge tooltip and the Kappa filter's label.
    /// </summary>
    [Theory]
    [InlineData("Pages/QuestListPage.xaml", "ToolTip=\"Required for Kappa Container\"")]
    [InlineData("Pages/QuestListPage.xaml", "x:Name=\"ChkKappaOnly\" Content=\"Kappa\"")]
    public void The_Kappa_badge_and_filter_keep_their_text(string relativePath, string literal)
    {
        var source = File.ReadAllText(Path.Combine(TestRepo.Root(), "TarkovHelper", relativePath));

        Assert.Contains(literal, source, StringComparison.Ordinal);
    }

    #endregion

    /// <summary>
    /// The profile tooltip and the reset dialog both enumerate what the profile owns, and both
    /// gained trader loyalty when the inputs did. A list that stopped naming it would tell the
    /// player a reset leaves their entered levels alone, which it does not.
    /// </summary>
    [Theory]
    [InlineData(AppLanguage.EN, "loyalty")]
    [InlineData(AppLanguage.KO, "충성도")]
    [InlineData(AppLanguage.JA, "ロイヤルティ")]
    public void The_profile_tooltip_and_the_reset_list_both_name_trader_loyalty(
        AppLanguage language, string word)
    {
        var loc = TestLocalization.WithLanguage(language);

        Assert.Contains(word, loc.HeaderProfileTooltip, StringComparison.Ordinal);
        Assert.Contains(word, loc.ProfileResetCategories, StringComparison.Ordinal);
    }

    /// <summary>
    /// The profile tooltip lists what the drawer always shows. The DSP selector shows only when a
    /// loaded quest has a decode count, so the tooltip does not name it. The reset list still
    /// does, because a reset clears the stored value whether the selector shows or not.
    /// </summary>
    [Theory]
    [InlineData(AppLanguage.EN)]
    [InlineData(AppLanguage.KO)]
    [InlineData(AppLanguage.JA)]
    public void Only_the_reset_list_names_the_DSP_count(AppLanguage language)
    {
        var loc = TestLocalization.WithLanguage(language);

        Assert.DoesNotContain("DSP", loc.HeaderProfileTooltip, StringComparison.Ordinal);
        Assert.Contains("DSP", loc.ProfileResetCategories, StringComparison.Ordinal);
    }

    /// <summary>
    /// The drawer's group headings. Translating a string is only half of shipping it: the
    /// loyalty heading was defined and translated into all three languages while no control
    /// ever rendered it, so the row of per-trader steppers shipped with no heading at all.
    /// This pins each heading to a TextBlock that exists in the XAML and is written from the
    /// localized property, which is what makes an unrendered string fail here.
    /// </summary>
    [Theory]
    [InlineData("ProfileLevelLabel")]
    [InlineData("ProfileScavRepLabel")]
    [InlineData("ProfileDspLabel")]
    [InlineData("ProfileEditionLabel")]
    [InlineData("ProfilePrestigeLabel")]
    [InlineData("ProfileLoyaltyLabel")]
    public void Every_profile_drawer_heading_is_rendered_by_a_control(string key)
    {
        var codeBehind = File.ReadAllText(
            Path.Combine(TestRepo.Root(), "TarkovHelper", "MainWindow.xaml.cs"));
        var markup = File.ReadAllText(
            Path.Combine(TestRepo.Root(), "TarkovHelper", "MainWindow.xaml"));

        var assignment = Regex.Match(codeBehind, $@"(?<control>\w+)\.Text = _loc\.{key};");
        Assert.True(assignment.Success,
            $"MainWindow.xaml.cs never assigns _loc.{key} to a control, so the string is " +
            "translated but never shown");

        var control = assignment.Groups["control"].Value;
        Assert.Contains($"x:Name=\"{control}\"", markup, StringComparison.Ordinal);
    }

    private static string GetString(LocalizationService loc, string key)
    {
        var prop = typeof(LocalizationService).GetProperty(key, BindingFlags.Public | BindingFlags.Instance);
        Assert.True(prop != null, $"LocalizationService has no public property '{key}'");
        return (string)prop!.GetValue(loc)!;
    }

    [Theory]
    [InlineData(AppLanguage.EN)]
    [InlineData(AppLanguage.KO)]
    [InlineData(AppLanguage.JA)]
    public void Every_header_key_is_nonempty_and_not_a_placeholder(AppLanguage language)
    {
        var loc = TestLocalization.WithLanguage(language);
        foreach (var key in HeaderKeys)
        {
            var value = GetString(loc, key);
            Assert.False(string.IsNullOrWhiteSpace(value), $"'{key}' is empty for {language}");
            Assert.DoesNotContain("TBD", value, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData(AppLanguage.EN)]
    [InlineData(AppLanguage.KO)]
    [InlineData(AppLanguage.JA)]
    public void Format_keys_keep_their_argument_slot(AppLanguage language)
    {
        var loc = TestLocalization.WithLanguage(language);
        foreach (var key in FormatKeys)
        {
            Assert.Contains("{0}", GetString(loc, key));
        }
    }

    // The abandoned-reset text exists precisely because it cannot promise what the failed text
    // promises ("nothing was removed"). A translation that copied one into the other would put
    // that promise back in front of a player whose transaction may well have committed.
    [Theory]
    [InlineData(AppLanguage.EN)]
    [InlineData(AppLanguage.KO)]
    [InlineData(AppLanguage.JA)]
    public void The_abandoned_reset_text_is_not_a_copy_of_the_failed_text(AppLanguage language)
    {
        var loc = TestLocalization.WithLanguage(language);

        Assert.NotEqual(loc.ProfileResetFailedText, loc.ProfileResetAbandonedText);
    }

    [Fact]
    public void Tab_labels_are_translated_for_korean_and_japanese()
    {
        var en = TestLocalization.WithLanguage(AppLanguage.EN);
        var ko = TestLocalization.WithLanguage(AppLanguage.KO);
        var ja = TestLocalization.WithLanguage(AppLanguage.JA);

        // Spot-check that the tab strip actually changes language (DSP/Lv are
        // legitimately language-invariant, so only tabs are asserted here).
        foreach (var key in new[] { "TabQuests", "TabHideout", "TabItems", "TabCollector", "TabMap" })
        {
            Assert.NotEqual(GetString(en, key), GetString(ko, key));
            Assert.NotEqual(GetString(en, key), GetString(ja, key));
        }
    }

    #region Update pill (title bar)

    private const string PillVersion = "v2026.8.0";

    // WCAG 2.5.3 Label in Name: speech input activates a control by the words printed on
    // it, so the pill's UIA Name must be its visible label and not the sentence-long
    // tooltip. Both pill branches, all three languages.
    [Theory]
    [InlineData(AppLanguage.EN, false)]
    [InlineData(AppLanguage.EN, true)]
    [InlineData(AppLanguage.KO, false)]
    [InlineData(AppLanguage.KO, true)]
    [InlineData(AppLanguage.JA, false)]
    [InlineData(AppLanguage.JA, true)]
    public void The_update_pill_name_is_its_visible_label(AppLanguage language, bool isSuperseded)
    {
        var loc = TestLocalization.WithLanguage(language);

        var pill = HeaderUpdatePill.For(loc, PillVersion, isSuperseded);

        Assert.False(string.IsNullOrWhiteSpace(pill.Label));
        Assert.Equal(pill.Label, pill.AutomationName);
    }

    // The explanation is not dropped when it stops being the name: it keeps its version
    // slot and moves to HelpText, the UIA slot for text too long to be a name.
    [Theory]
    [InlineData(AppLanguage.EN, false)]
    [InlineData(AppLanguage.EN, true)]
    [InlineData(AppLanguage.KO, false)]
    [InlineData(AppLanguage.KO, true)]
    [InlineData(AppLanguage.JA, false)]
    [InlineData(AppLanguage.JA, true)]
    public void The_update_pill_explanation_becomes_help_text(AppLanguage language, bool isSuperseded)
    {
        var loc = TestLocalization.WithLanguage(language);

        var pill = HeaderUpdatePill.For(loc, PillVersion, isSuperseded);

        Assert.Equal(pill.Description, pill.HelpText);
        Assert.Contains(PillVersion, pill.HelpText);
        Assert.NotEqual(pill.Label, pill.HelpText);
    }

    // The exact spoken strings, including the two the tooltip-as-name shape got wrong: JA
    // announced "クリックして更新 ... をインストール" over a pill reading "v2026.8.0 に更新", and a
    // superseded EN pill announced a whole paragraph over "Update for latest data".
    [Theory]
    [InlineData(AppLanguage.EN, false, "Update v2026.8.0")]
    [InlineData(AppLanguage.KO, false, "v2026.8.0 업데이트")]
    [InlineData(AppLanguage.JA, false, "v2026.8.0 に更新")]
    [InlineData(AppLanguage.EN, true, "Update for latest data")]
    [InlineData(AppLanguage.KO, true, "데이터 갱신하려면 업데이트")]
    [InlineData(AppLanguage.JA, true, "最新データには更新が必要")]
    public void The_update_pill_announces_the_words_on_the_button(
        AppLanguage language, bool isSuperseded, string expectedName)
    {
        var loc = TestLocalization.WithLanguage(language);

        var pill = HeaderUpdatePill.For(loc, PillVersion, isSuperseded);

        Assert.Equal(expectedName, pill.AutomationName);
    }

    // A superseded build must not read like ordinary optional maintenance: the escalation
    // is the whole point of the branch, so label and explanation both have to change.
    [Theory]
    [InlineData(AppLanguage.EN)]
    [InlineData(AppLanguage.KO)]
    [InlineData(AppLanguage.JA)]
    public void The_superseded_pill_differs_from_the_ordinary_one(AppLanguage language)
    {
        var loc = TestLocalization.WithLanguage(language);

        var ordinary = HeaderUpdatePill.For(loc, PillVersion, isSuperseded: false);
        var superseded = HeaderUpdatePill.For(loc, PillVersion, isSuperseded: true);

        Assert.NotEqual(ordinary.Label, superseded.Label);
        Assert.NotEqual(ordinary.Description, superseded.Description);
    }

    // The tone is the other half of that escalation and is decided here, beside the wording,
    // so MainWindow only renders it. Pinned in all three languages because it is the same
    // branch that picks the words: a future language-specific branch must not pick a tone
    // that disagrees with them.
    [Theory]
    [InlineData(AppLanguage.EN)]
    [InlineData(AppLanguage.KO)]
    [InlineData(AppLanguage.JA)]
    public void The_superseded_pill_asks_for_the_warning_tone(AppLanguage language)
    {
        var loc = TestLocalization.WithLanguage(language);

        Assert.Equal(HeaderUpdatePillTone.Success,
            HeaderUpdatePill.For(loc, PillVersion, isSuperseded: false).Tone);
        Assert.Equal(HeaderUpdatePillTone.Warning,
            HeaderUpdatePill.For(loc, PillVersion, isSuperseded: true).Tone);
    }

    [Fact]
    public void The_update_pill_rejects_a_missing_localization_source()
        => Assert.Throws<ArgumentNullException>(
            () => HeaderUpdatePill.For(null!, PillVersion, isSuperseded: false));

    #endregion

    [Theory]
    [InlineData(AppLanguage.EN, "PvP Zone", "PvE Zone", "PvP Season")]
    [InlineData(AppLanguage.KO, "PvP 존", "PvE 존", "시즌 PvP")]
    [InlineData(AppLanguage.JA, "PvP ゾーン", "PvE ゾーン", "PvP シーズン")]
    public void Profile_labels_match_the_game(
        AppLanguage language,
        string expectedPvp,
        string expectedPve,
        string expectedSeason)
    {
        var loc = TestLocalization.WithLanguage(language);

        Assert.Equal(expectedPvp, loc.HeaderPvpZone);
        Assert.Equal(expectedPve, loc.HeaderPveZone);
        Assert.Equal(expectedSeason, loc.HeaderPvpSeason);
    }
}
