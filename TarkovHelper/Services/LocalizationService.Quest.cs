using TarkovHelper.Models;

namespace TarkovHelper.Services;

/// <summary>
/// Quest-related localization strings for LocalizationService.
/// Includes: In-Progress Quest Input, the Quest List Page, the quest detail sections, etc.
/// </summary>
public partial class LocalizationService
{
    #region Quest Name Localization

    /// <summary>
    /// Returns a quest's name in the current language, falling back to the English name when the
    /// localized name is missing/blank. Single entry point for quest-name display across the app.
    /// </summary>
    public string GetQuestName(TarkovTask task) => GetQuestName(CurrentLanguage, task);

    /// <summary>Pure, testable core of <see cref="GetQuestName(TarkovTask)"/>.</summary>
    public static string GetQuestName(AppLanguage lang, TarkovTask task) => lang switch
    {
        AppLanguage.KO => string.IsNullOrWhiteSpace(task.NameKo) ? task.Name : task.NameKo!,
        AppLanguage.JA => string.IsNullOrWhiteSpace(task.NameJa) ? task.Name : task.NameJa!,
        _ => task.Name
    };

    /// <summary>
    /// Returns the quest name plus an optional English subtitle for KO/JA list display.
    /// EN: (Name, "", false). KO/JA with a translation: (localized, Name, true). Otherwise (Name, "", false).
    /// </summary>
    public (string DisplayName, string Subtitle, bool ShowSubtitle) GetQuestDisplayName(TarkovTask task)
        => GetQuestDisplayName(CurrentLanguage, task);

    /// <summary>Pure, testable core of <see cref="GetQuestDisplayName(TarkovTask)"/>.</summary>
    public static (string DisplayName, string Subtitle, bool ShowSubtitle) GetQuestDisplayName(AppLanguage lang, TarkovTask task)
    {
        if (lang == AppLanguage.EN)
            return (task.Name, string.Empty, false);

        var localized = lang switch
        {
            AppLanguage.KO => task.NameKo,
            AppLanguage.JA => task.NameJa,
            _ => null
        };

        return string.IsNullOrWhiteSpace(localized)
            ? (task.Name, string.Empty, false)
            : (localized!, task.Name, true);
    }

    #endregion

    #region In-Progress Quest Input

    public string InProgressQuestInputButton => CurrentLanguage switch
    {
        AppLanguage.KO => "진행중 퀘스트 입력",
        AppLanguage.JA => "進行中クエスト入力",
        _ => "Enter In-Progress Quests"
    };

    public string InProgressQuestInputTitle => CurrentLanguage switch
    {
        AppLanguage.KO => "진행중 퀘스트 입력",
        AppLanguage.JA => "進行中クエスト入力",
        _ => "Enter In-Progress Quests"
    };

    public string QuestSelection => CurrentLanguage switch
    {
        AppLanguage.KO => "퀘스트 선택",
        AppLanguage.JA => "クエスト選択",
        _ => "Quest Selection"
    };

    public string SearchQuestsPlaceholder => CurrentLanguage switch
    {
        AppLanguage.KO => "퀘스트 검색...",
        AppLanguage.JA => "クエスト検索...",
        _ => "Search quests..."
    };

    public string TraderFilter => CurrentLanguage switch
    {
        AppLanguage.KO => "트레이더:",
        AppLanguage.JA => "トレーダー:",
        _ => "Trader:"
    };

    public string AllTraders => CurrentLanguage switch
    {
        AppLanguage.KO => "전체",
        AppLanguage.JA => "全て",
        _ => "All"
    };

    /// <summary>
    /// Detail-panel notice shown when the displayed quest is not in the filtered
    /// quest list (see QuestListPage.UpdateFilteredOutNotice).
    /// </summary>
    public string QuestHiddenByFilters => CurrentLanguage switch
    {
        AppLanguage.KO => "이 퀘스트는 현재 필터에서 목록에 표시되지 않습니다.",
        AppLanguage.JA => "このクエストは現在のフィルターではリストに表示されていません。",
        _ => "This quest is hidden by the current filters."
    };

    /// <summary>Button beside <see cref="QuestHiddenByFilters"/>: resets the filters.</summary>
    public string ShowInList => CurrentLanguage switch
    {
        AppLanguage.KO => "목록에 표시",
        AppLanguage.JA => "リストに表示",
        _ => "Show in list"
    };

    public string PrerequisitesPreview => CurrentLanguage switch
    {
        AppLanguage.KO => "선행 퀘스트 미리보기",
        AppLanguage.JA => "先行クエストプレビュー",
        _ => "Prerequisites Preview"
    };

    public string PrerequisitesDescription => CurrentLanguage switch
    {
        AppLanguage.KO => "체크된 퀘스트의 선행 퀘스트가 여기에 표시됩니다.\n적용 시 자동으로 완료 처리됩니다.",
        AppLanguage.JA => "選択されたクエストの先行クエストがここに表示されます。\n適用時に自動完了されます。",
        _ => "Prerequisites of selected quests will be shown here.\nThese will be auto-completed on apply."
    };

    public string SelectedQuestsCount => CurrentLanguage switch
    {
        AppLanguage.KO => "선택된 퀘스트: {0}개",
        AppLanguage.JA => "選択されたクエスト: {0}件",
        _ => "Selected quests: {0}"
    };

    public string PrerequisitesToComplete => CurrentLanguage switch
    {
        AppLanguage.KO => "자동 완료될 선행 퀘스트: {0}개",
        AppLanguage.JA => "自動完了される先行クエスト: {0}件",
        _ => "Prerequisites to complete: {0}"
    };

    public string QuestDataNotLoaded => CurrentLanguage switch
    {
        AppLanguage.KO => "퀘스트 데이터가 로드되지 않았습니다. 먼저 데이터를 새로고침 해주세요.",
        AppLanguage.JA => "クエストデータがロードされていません。まずデータを更新してください。",
        _ => "Quest data is not loaded. Please refresh data first."
    };

    public string NoQuestsSelected => CurrentLanguage switch
    {
        AppLanguage.KO => "선택된 퀘스트가 없습니다.",
        AppLanguage.JA => "選択されたクエストがありません。",
        _ => "No quests selected."
    };

    public string QuestsAppliedSuccess => CurrentLanguage switch
    {
        AppLanguage.KO => "{0}개의 퀘스트가 Active로 설정되고, {1}개의 선행 퀘스트가 완료 처리되었습니다.",
        AppLanguage.JA => "{0}件のクエストがActiveに設定され、{1}件の先行クエストが完了処理されました。",
        _ => "{0} quest(s) set to Active, {1} prerequisite(s) marked as completed."
    };

    #endregion

    #region Quest List Page

    /// <summary>
    /// Empty-state title shown in the quest list when the current filters match zero
    /// quests (see QuestListPage.ApplyFilters / PnlEmptyState).
    /// </summary>
    public string QuestListEmptyTitle => CurrentLanguage switch
    {
        AppLanguage.KO => "조건에 맞는 퀘스트가 없습니다",
        AppLanguage.JA => "条件に一致するクエストがありません",
        _ => "No quests match the current filters"
    };

    /// <summary>Empty-state hint line under <see cref="QuestListEmptyTitle"/>.</summary>
    public string QuestListEmptyHint => CurrentLanguage switch
    {
        AppLanguage.KO => "검색어 또는 필터를 조정해 보세요",
        AppLanguage.JA => "検索語またはフィルターを調整してください",
        _ => "Adjust the search text or the filters above"
    };

    /// <summary>Empty-state button: resets every filter (QuestListPage.ResetFilters).</summary>
    public string ResetFiltersButton => CurrentLanguage switch
    {
        AppLanguage.KO => "필터 초기화",
        AppLanguage.JA => "フィルターをリセット",
        _ => "Reset Filters"
    };

    /// <summary>The closed map filter while no option is selected.</summary>
    public string MapFilterAllMaps => CurrentLanguage switch
    {
        AppLanguage.KO => "모든 맵",
        AppLanguage.JA => "すべてのマップ",
        _ => "All Maps"
    };

    /// <summary>The option of the map filter for the quests without a map.</summary>
    public string MapFilterAnyLocation => CurrentLanguage switch
    {
        AppLanguage.KO => "위치 무관",
        AppLanguage.JA => "場所指定なし",
        _ => "Any location"
    };

    /// <summary>The closed map filter while several options are selected. {0} = their number.</summary>
    public string MapFilterSelectedFormat => CurrentLanguage switch
    {
        AppLanguage.KO => "{0}개 선택",
        AppLanguage.JA => "{0}件選択",
        _ => "{0} selected"
    };

    /// <summary>The command below the options of the map filter: deselects all of them.</summary>
    public string MapFilterClear => CurrentLanguage switch
    {
        AppLanguage.KO => "선택 해제",
        AppLanguage.JA => "選択解除",
        _ => "Clear"
    };

    #endregion

    #region Loyalty Sections

    /// <summary>
    /// A section's name in the quest list's headers. The Korean names are the ones on the game's
    /// task screen.
    /// </summary>
    public static string GetLoyaltySectionName(AppLanguage language, LoyaltySection section)
        => (section, language) switch
        {
            (LoyaltySection.Main, AppLanguage.KO) => "주요 임무",
            (LoyaltySection.Main, AppLanguage.JA) => "メインタスク",
            (LoyaltySection.Main, _) => "Main tasks",
            (LoyaltySection.Other, AppLanguage.KO) => "기타",
            (LoyaltySection.Other, AppLanguage.JA) => "その他",
            (LoyaltySection.Other, _) => "Other",
            (_, AppLanguage.KO) => $"우호도 레벨 {(int)section}",
            (_, AppLanguage.JA) => $"ロイヤルティレベル {(int)section}",
            _ => $"Loyalty level {(int)section}",
        };

    /// <summary>
    /// A section's name where space is short: the map's chips, and the label before a quest name
    /// in the map's drawer. The four levels are LL1 to LL4 in every language.
    /// </summary>
    public static string GetLoyaltySectionShortName(AppLanguage language, LoyaltySection section)
        => section is LoyaltySection.Main or LoyaltySection.Other
            ? GetLoyaltySectionName(language, section)
            : $"LL{(int)section}";

    /// <summary>The quest list's checkbox that groups the quests under section headers.</summary>
    public string GroupBySection => CurrentLanguage switch
    {
        AppLanguage.KO => "섹션별로 묶기",
        AppLanguage.JA => "セクション別に表示",
        _ => "Group by section"
    };

    /// <summary>Stands before a section header's done and total counts ("Done 3/75").</summary>
    public static string GetSectionDoneLabel(AppLanguage language) => language switch
    {
        AppLanguage.KO => "완료",
        AppLanguage.JA => "完了",
        _ => "Done"
    };

    /// <summary>Stands before a section header's count of Active quests ("Active 70").</summary>
    public static string GetSectionActiveLabel(AppLanguage language) => language switch
    {
        AppLanguage.KO => "진행 중",
        AppLanguage.JA => "進行中",
        _ => "Active"
    };

    #endregion

    #region Quest Complete Cascade Confirmation

    // Strings for QuestCompleteConfirmDialog (shown before a completion whose
    // cascade would auto-complete prerequisites or auto-fail alternatives).
    // The dialog's Cancel button reuses the Core "Cancel" property.

    public string CascadeConfirmTitle => CurrentLanguage switch
    {
        AppLanguage.KO => "퀘스트 완료 확인",
        AppLanguage.JA => "クエスト完了の確認",
        _ => "Confirm Quest Completion"
    };

    /// <summary>{0} = the clicked quest's localized name.</summary>
    public string CascadeConfirmQuestFormat => CurrentLanguage switch
    {
        AppLanguage.KO => "'{0}' 완료 시 아래 퀘스트도 함께 변경됩니다.",
        AppLanguage.JA => "「{0}」を完了すると、以下のクエストも変更されます。",
        _ => "Completing '{0}' will also change the quests below."
    };

    /// <summary>{0} = number of prerequisites that will be auto-completed.</summary>
    public string CascadeCompletedHeaderFormat => CurrentLanguage switch
    {
        AppLanguage.KO => "함께 완료될 퀘스트 ({0}개)",
        AppLanguage.JA => "同時に完了されるクエスト ({0}件)",
        _ => "Will also be completed ({0})"
    };

    /// <summary>{0} = number of mutually exclusive alternatives that will be auto-failed.</summary>
    public string CascadeFailedHeaderFormat => CurrentLanguage switch
    {
        AppLanguage.KO => "실패 처리될 퀘스트 ({0}개)",
        AppLanguage.JA => "失敗になるクエスト ({0}件)",
        _ => "Will be FAILED ({0})"
    };

    public string CascadeFailedNote => CurrentLanguage switch
    {
        AppLanguage.KO => "상호 배타적인 퀘스트이므로 실패로 처리됩니다.",
        AppLanguage.JA => "相互排他のクエストのため、失敗として処理されます。",
        _ => "These quests are mutually exclusive and will be marked as failed."
    };

    public string CascadeConfirmButton => CurrentLanguage switch
    {
        AppLanguage.KO => "퀘스트 완료",
        AppLanguage.JA => "クエストを完了",
        _ => "Complete Quest"
    };

    #endregion

    #region Log Sync Summary

    // The sync dialog reports what was written rather than asking the player to confirm it.
    // With attribution derived from the logs, the profiles a run wrote to are the one thing a
    // player cannot work out for themselves, so the summary always names them (PRD R2).

    public string SyncSummaryTitle => CurrentLanguage switch
    {
        AppLanguage.KO => "퀘스트 동기화 완료",
        AppLanguage.JA => "クエスト同期完了",
        _ => "Quest Sync Complete"
    };

    public string SyncAppliedHeader => CurrentLanguage switch
    {
        AppLanguage.KO => "프로필별 반영 결과",
        AppLanguage.JA => "プロフィール別の反映結果",
        _ => "Applied by profile"
    };

    /// <summary>
    /// {0} = number of quest records written to one profile. Phrased to avoid a singular/plural
    /// split, which none of the three languages can express from one format string.
    /// </summary>
    public string SyncAppliedCountFormat => CurrentLanguage switch
    {
        AppLanguage.KO => "{0}개 반영",
        AppLanguage.JA => "{0}件 反映",
        _ => "{0} recorded"
    };

    public string SyncAppliedNone => CurrentLanguage switch
    {
        AppLanguage.KO => "변경된 퀘스트가 없습니다.",
        AppLanguage.JA => "変更されたクエストはありません。",
        _ => "No quests changed."
    };

    /// <summary>
    /// {0} = events found, {1} = already up to date, {2} = prerequisites auto-completed,
    /// {3} = quests still in progress, {4} = events with no game mode evidence,
    /// {5} = unmatched quest IDs, {6} = events from before a profile reset.
    /// </summary>
    public string SyncStatsFormat => CurrentLanguage switch
    {
        AppLanguage.KO =>
            "로그에서 발견된 이벤트: {0}\n" +
            "이미 최신 상태인 퀘스트: {1}\n" +
            "자동 완료된 선행 퀘스트: {2}\n" +
            "아직 진행중인 퀘스트: {3}\n" +
            "게임 모드를 알 수 없어 제외된 이벤트: {4}\n" +
            "매칭 실패한 퀘스트 ID: {5}\n" +
            "프로필 초기화 이전이라 제외된 이벤트: {6}",
        AppLanguage.JA =>
            "ログで見つかったイベント: {0}\n" +
            "すでに最新のクエスト: {1}\n" +
            "自動完了した前提クエスト: {2}\n" +
            "まだ進行中のクエスト: {3}\n" +
            "ゲームモードが不明で除外したイベント: {4}\n" +
            "マッチング失敗したクエストID: {5}\n" +
            "プロフィールリセット以前のため除外したイベント: {6}",
        _ =>
            "Events found in logs: {0}\n" +
            "Already up to date: {1}\n" +
            "Prerequisites auto-completed: {2}\n" +
            "Still in progress: {3}\n" +
            "Skipped, no game mode in logs: {4}\n" +
            "Unmatched quest IDs: {5}\n" +
            "Skipped, before a profile reset: {6}"
    };

    /// <summary>{0} = number of mutually exclusive groups awaiting a choice.</summary>
    public string SyncAlternativesHeaderFormat => CurrentLanguage switch
    {
        AppLanguage.KO => "선택이 필요한 퀘스트 - 그룹당 하나 선택 ({0}개 그룹)",
        AppLanguage.JA => "選択が必要なクエスト - グループごとに1つ選択 ({0}グループ)",
        _ => "Choose one per group ({0} groups)"
    };

    /// <summary>{0} = localized profile name, {1} = the mutually exclusive quest names.</summary>
    public string SyncAlternativeGroupFormat => CurrentLanguage switch
    {
        AppLanguage.KO => "{0}: {1} 중 하나 선택",
        AppLanguage.JA => "{0}: {1} から1つ選択",
        _ => "{0} - choose one: {1}"
    };

    public string SyncSummaryConfirmButton => CurrentLanguage switch
    {
        AppLanguage.KO => "확인",
        AppLanguage.JA => "確認",
        _ => "OK"
    };

    public string SyncSummarySkipButton => CurrentLanguage switch
    {
        AppLanguage.KO => "선택 건너뛰기",
        AppLanguage.JA => "選択をスキップ",
        _ => "Skip"
    };

    /// <summary>{0} = number of quest records written by the alternative-quest choices.</summary>
    public string SyncAlternativesAppliedFormat => CurrentLanguage switch
    {
        AppLanguage.KO => "선택한 퀘스트 {0}개가 반영되었습니다.",
        AppLanguage.JA => "選択したクエスト {0}件を反映しました。",
        _ => "{0} quest records were applied from your choices."
    };

    /// <summary>{0} = the localized names of the profiles whose write failed.</summary>
    public string SyncApplyFailedFormat => CurrentLanguage switch
    {
        AppLanguage.KO => "저장하지 못한 프로필: {0}. 로그를 확인한 뒤 다시 동기화해 주세요.",
        AppLanguage.JA => "保存できなかったプロフィール: {0}。ログを確認して再度同期してください。",
        _ => "Could not save to: {0}. Check the log and run the sync again."
    };

    #endregion

    #region Quest detail: labels, buttons and block titles

    // Every text that the detail pane writes itself. Quest names, item names and objectives come
    // from the data. "OR", "FIR", "LL" and the status words stay English in every language, so
    // they have no string here (2026-12-27-quest-detail-pane.md, R14).
    // The Reset button and the map label reuse the shared "Reset" and "MapLabel" properties.

    /// <summary>Stands in the pane while no quest is selected.</summary>
    public string QuestDetailEmpty => CurrentLanguage switch
    {
        AppLanguage.KO => "퀘스트를 선택하면 상세 정보가 표시됩니다",
        AppLanguage.JA => "クエストを選択すると詳細が表示されます",
        _ => "Select a quest to view details"
    };

    public string QuestDetailWikiButton => CurrentLanguage switch
    {
        AppLanguage.KO => "위키",
        _ => "Wiki"
    };

    public string QuestDetailCompleteButton => CurrentLanguage switch
    {
        AppLanguage.KO => "완료 처리",
        AppLanguage.JA => "完了にする",
        _ => "Mark Complete"
    };

    public string QuestDetailTraderLabel => CurrentLanguage switch
    {
        AppLanguage.KO => "트레이더:",
        AppLanguage.JA => "トレーダー:",
        _ => "Trader:"
    };

    public string QuestDetailStatusLabel => CurrentLanguage switch
    {
        AppLanguage.KO => "상태:",
        AppLanguage.JA => "ステータス:",
        _ => "Status:"
    };

    public string QuestDetailObjectives => CurrentLanguage switch
    {
        AppLanguage.KO => "목표",
        AppLanguage.JA => "目標",
        _ => "Objectives"
    };

    /// <summary>The badge of an objective that the quest does not need, and an item kind.</summary>
    public string QuestDetailOptional => CurrentLanguage switch
    {
        AppLanguage.KO => "선택 사항",
        AppLanguage.JA => "任意",
        _ => "Optional"
    };

    public string QuestDetailRequiredItems => CurrentLanguage switch
    {
        AppLanguage.KO => "필요 아이템",
        AppLanguage.JA => "必要アイテム",
        _ => "Required Items"
    };

    private string QuestItemHandOver => CurrentLanguage switch
    {
        AppLanguage.KO => "제출",
        AppLanguage.JA => "納品",
        _ => "Hand over"
    };

    private string QuestItemRequired => CurrentLanguage switch
    {
        AppLanguage.KO => "필요",
        AppLanguage.JA => "必要",
        _ => "Required"
    };

    /// <summary>
    /// What a quest does with an item, from the kind that the data gives. A kind that the app
    /// does not know shows as the data spells it.
    /// </summary>
    public string GetQuestItemKind(string requirement) => requirement.ToLowerInvariant() switch
    {
        "handover" => QuestItemHandOver,
        "required" => QuestItemRequired,
        "optional" => QuestDetailOptional,
        _ => requirement
    };

    public string QuestDetailRequirements => CurrentLanguage switch
    {
        AppLanguage.KO => "요구 조건",
        AppLanguage.JA => "必要条件",
        _ => "Requirements"
    };

    public string QuestDetailPrerequisites => CurrentLanguage switch
    {
        AppLanguage.KO => "선행 퀘스트",
        AppLanguage.JA => "先行クエスト",
        _ => "Prerequisites"
    };

    /// <summary>Heads the prerequisites of which one is enough.</summary>
    public string QuestDetailOrGroup => CurrentLanguage switch
    {
        AppLanguage.KO => "OR 그룹",
        AppLanguage.JA => "ORグループ",
        _ => "OR Group"
    };

    /// <summary>Heads the quests that have the shown quest as a prerequisite.</summary>
    public string QuestDetailNextQuests => CurrentLanguage switch
    {
        AppLanguage.KO => "후속 퀘스트",
        AppLanguage.JA => "後続クエスト",
        _ => "Next Quests"
    };

    /// <summary>
    /// The note of a row in Next Quests, where the shown quest is the condition. Empty for a plain
    /// completion, which is what a reader expects without a note.
    /// </summary>
    public string GetNextQuestNote(PrerequisiteCondition condition) => (condition, CurrentLanguage) switch
    {
        (PrerequisiteCondition.Accepted, AppLanguage.KO) => "이 퀘스트를 수락한 뒤",
        (PrerequisiteCondition.Accepted, AppLanguage.JA) => "このクエストの受注後",
        (PrerequisiteCondition.Accepted, _) => "after this quest is accepted",
        (PrerequisiteCondition.Failed, AppLanguage.KO) => "이 퀘스트가 실패한 뒤",
        (PrerequisiteCondition.Failed, AppLanguage.JA) => "このクエストの失敗後",
        (PrerequisiteCondition.Failed, _) => "after this quest fails",
        (PrerequisiteCondition.CompletedOrFailed, AppLanguage.KO) => "이 퀘스트를 완료하거나 실패한 뒤",
        (PrerequisiteCondition.CompletedOrFailed, AppLanguage.JA) => "このクエストの完了または失敗後",
        (PrerequisiteCondition.CompletedOrFailed, _) => "after this quest is completed or failed",
        _ => string.Empty
    };

    /// <summary>
    /// The note of a row in Prerequisites, where the listed quest is the condition. Empty as in
    /// <see cref="GetNextQuestNote"/>.
    /// </summary>
    public string GetPrerequisiteNote(PrerequisiteCondition condition) => (condition, CurrentLanguage) switch
    {
        (PrerequisiteCondition.Accepted, AppLanguage.KO) => "수락하면 충족",
        (PrerequisiteCondition.Accepted, AppLanguage.JA) => "受注で達成",
        (PrerequisiteCondition.Accepted, _) => "met when accepted",
        (PrerequisiteCondition.Failed, AppLanguage.KO) => "실패하면 충족",
        (PrerequisiteCondition.Failed, AppLanguage.JA) => "失敗で達成",
        (PrerequisiteCondition.Failed, _) => "met when failed",
        (PrerequisiteCondition.CompletedOrFailed, AppLanguage.KO) => "완료하거나 실패하면 충족",
        (PrerequisiteCondition.CompletedOrFailed, AppLanguage.JA) => "完了または失敗で達成",
        (PrerequisiteCondition.CompletedOrFailed, _) => "met when completed or failed",
        _ => string.Empty
    };

    /// <summary>Stands above the quests that the completion of the shown quest fails.</summary>
    public string QuestDetailFailsWarning => CurrentLanguage switch
    {
        AppLanguage.KO => "이 퀘스트를 완료하면 아래 퀘스트가 실패 처리됩니다.",
        AppLanguage.JA => "このクエストを完了すると、以下のクエストは失敗になります。",
        _ => "Completing this quest fails these quests:"
    };

    public string QuestDetailOtherChoices => CurrentLanguage switch
    {
        AppLanguage.KO => "다른 선택",
        AppLanguage.JA => "他の選択肢",
        _ => "Other Choices"
    };

    /// <summary>The badge beside <see cref="QuestDetailOtherChoices"/>.</summary>
    public string QuestDetailMutuallyExclusive => CurrentLanguage switch
    {
        AppLanguage.KO => "상호 배타적",
        AppLanguage.JA => "相互排他",
        _ => "Mutually Exclusive"
    };

    #endregion

    #region Quest detail: Requirements section

    // The level and Scav Karma lines were English literals in QuestListPage from before the
    // localization pass. They moved here with the loyalty line.

    /// <summary>{0} = the edition the quest needs, "EOD" or "Unheard" as on its badge.</summary>
    public string RequirementEditionFormat => CurrentLanguage switch
    {
        AppLanguage.KO => "에디션: {0}",
        AppLanguage.JA => "エディション: {0}",
        _ => "Edition: {0}"
    };

    /// <summary>{0} = the edition whose owner cannot take the quest, named as above.</summary>
    public string RequirementExcludedEditionFormat => CurrentLanguage switch
    {
        AppLanguage.KO => "{0} 에디션은 진행할 수 없음",
        AppLanguage.JA => "{0}エディションは対象外",
        _ => "Not for the {0} edition"
    };

    /// <summary>{0} = required prestige level, {1} = the profile's current one.</summary>
    public string RequirementPrestigeFormat => CurrentLanguage switch
    {
        AppLanguage.KO => "프레스티지 {0} (현재: {1})",
        AppLanguage.JA => "プレステージ {0} (現在: {1})",
        _ => "Prestige {0} (Current: {1})"
    };

    /// <summary>{0} = "BEAR" or "USEC", as the game writes them in every language.</summary>
    public string RequirementFactionFormat => CurrentLanguage switch
    {
        AppLanguage.KO => "진영: {0}",
        AppLanguage.JA => "陣営: {0}",
        _ => "Faction: {0}"
    };

    /// <summary>{0} = required player level, {1} = the player's current level.</summary>
    public string RequirementLevelFormat => CurrentLanguage switch
    {
        AppLanguage.KO => "레벨 {0} (현재: {1})",
        AppLanguage.JA => "レベル {0} (現在: {1})",
        _ => "Level {0} (Current: {1})"
    };

    /// <summary>
    /// {0} = the comparison symbol, {1} = required karma, {2} = the player's current karma. The
    /// symbol is a slot rather than part of the text because the requirement can be "at most"
    /// (a bad-karma quest) as well as "at least".
    /// </summary>
    public string RequirementScavKarmaFormat => CurrentLanguage switch
    {
        AppLanguage.KO => "스캐브 카르마 {0} {1} (현재: {2})",
        AppLanguage.JA => "スカーヴカルマ {0} {1} (現在: {2})",
        _ => "Scav Karma {0} {1} (Current: {2})"
    };

    /// <summary>
    /// {0} = the trader's localized name, {1} = required loyalty level, {2} = the level entered
    /// for that trader. "LL" stays English, as the badge abbreviations and the status chips do.
    /// </summary>
    public string RequirementLoyaltyFormat => CurrentLanguage switch
    {
        AppLanguage.KO => "{0} LL{1} (현재: {2})",
        AppLanguage.JA => "{0} LL{1} (現在: {2})",
        _ => "{0} LL{1} (Current: {2})"
    };

    /// <summary>
    /// A trader's name in the app's language, for the loyalty inputs, the badge and the
    /// Requirements lines.
    /// <para>
    /// Resolved through the Traders table by id, because that is where the KO and JA names live;
    /// <paramref name="fallback"/> (the requirement row's own English nickname) covers a trader
    /// the table has no row for, and the English name covers a trader whose row carries no
    /// translation, which is most of them in JA today.
    /// </para>
    /// </summary>
    /// <param name="fallback">
    /// The caller's own name for the trader. A blank one is replaced by the id: the published
    /// nickname column is NOT NULL but permits '', and a blank label names nothing.
    /// </param>
    public string GetTraderDisplayName(string traderId, string fallback)
    {
        if (string.IsNullOrWhiteSpace(fallback)) fallback = traderId;

        return GetTraderName(
            CurrentLanguage, TraderDbService.Instance.GetTraderById(traderId), fallback);
    }

    /// <summary>
    /// The name of the trader who gives <paramref name="quest"/>, in the app's language. A quest
    /// row names its trader by the English nickname and carries no id, so this one looks the
    /// trader up by that name. The fallbacks are the same as in
    /// <see cref="GetTraderDisplayName(string, string)"/>.
    /// </summary>
    public string GetQuestTraderDisplayName(TarkovTask quest)
        => string.IsNullOrWhiteSpace(quest.Trader)
            ? string.Empty
            : GetTraderName(
                CurrentLanguage, TraderDbService.Instance.GetTraderByName(quest.Trader), quest.Trader);

    /// <summary>
    /// Pure, testable core of the trader names: the translation, then the English name, then
    /// <paramref name="fallback"/>.
    /// </summary>
    internal static string GetTraderName(AppLanguage language, TarkovTrader? trader, string fallback)
    {
        if (trader == null) return fallback;

        var localized = language switch
        {
            AppLanguage.KO => trader.NameKo,
            AppLanguage.JA => trader.NameJa,
            _ => trader.Name
        };

        if (!string.IsNullOrWhiteSpace(localized)) return localized!;
        return string.IsNullOrWhiteSpace(trader.Name) ? fallback : trader.Name;
    }

    /// <summary>
    /// A loyalty requirement's trader in the app's language, falling back to the nickname the row
    /// itself carries. The one resolver the quest badge, the Requirements lines and the Collector
    /// unlock panel share; the two pages each spelled this unwrapping themselves.
    /// </summary>
    public string GetTraderDisplayName(QuestTraderRequirement requirement)
        => GetTraderDisplayName(requirement.TraderId, requirement.TraderName);

    #endregion

    #region Quest detail: Kappa section

    // The detail pane's Kappa section (shown for Collector) and the Kappa quest list window it
    // opens, which the Collector page opens too. One count, one label, app-wide: the flagged
    // quests are "Kappa quests", never "prerequisites". Collector's prerequisites and the
    // flagged quests are different sets, and the old literal "Prerequisites: (x/13 completed)"
    // sent a player who had done all the prerequisites looking for the one they missed
    // (feature-kappa-collector-1-1.md, R4 and PD2). "Kappa" renders as "카파" in KO and stays
    // "Kappa" in JA.

    public string KappaProgressHeading => CurrentLanguage switch
    {
        AppLanguage.KO => "카파 퀘스트",
        AppLanguage.JA => "Kappaクエスト",
        _ => "Kappa quests"
    };

    /// <summary>
    /// {0} = flagged quests done, {1} = flagged quests in total. The same string on the detail
    /// pane and on the Collector page, so the two never differ in wording either.
    /// </summary>
    public string KappaCountFormat => CurrentLanguage switch
    {
        AppLanguage.KO => "카파 퀘스트 {0}/{1} 완료",
        AppLanguage.JA => "Kappaクエスト {0}/{1} 完了",
        _ => "{0}/{1} Kappa quests completed"
    };

    /// <summary>The button that opens the Kappa quest list, on both pages.</summary>
    public string ShowKappaQuests => CurrentLanguage switch
    {
        AppLanguage.KO => "카파 퀘스트 보기",
        AppLanguage.JA => "Kappaクエストを表示",
        _ => "Show Kappa quests"
    };

    /// <summary>The list window's header. {0} = done, {1} = total, as <see cref="KappaCountFormat"/>.</summary>
    public string KappaQuestListTitle => CurrentLanguage switch
    {
        AppLanguage.KO => "카파 퀘스트 ({0}/{1})",
        AppLanguage.JA => "Kappaクエスト ({0}/{1})",
        _ => "Kappa quests ({0}/{1})"
    };

    #endregion
}
