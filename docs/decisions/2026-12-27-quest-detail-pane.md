# Change Proposal: Quest detail pane

## Summary

The Quests tab shows the selected quest in a detail pane at the right of the
list. Today the pane puts its content in one fixed order for every quest. This
change orders the content by the status of the quest. What holds the quest comes
first when the quest cannot be started, and what to do comes first otherwise.
The warning that completing a quest fails another quest moves to the fixed top
part, below the action buttons. The objectives show in full, every row wraps,
and a new block lists the quests that the shown quest leads to. The texts of the
pane and its trader names get the language of the app, and two elements that
never show are removed. Quest status, the completion confirmation and the quest
list do not change.

## Problem

The detail pane of `QuestListPage` has two parts. The top part is fixed: the
quest name, the action buttons, the trader, the status badge and the map. The
bottom part scrolls. It holds titled groups of content, which this document
calls blocks. The word section stays reserved for the loyalty sections of the
quest list. A block without content does not show. The order of the blocks is
the same for every quest:

1. Required Items
2. Kappa quests, on the Collector quest only
3. Requirements: the player level, the Scav karma and the trader loyalty levels
4. Objectives
5. Guide
6. Prerequisites
7. Other Choices: the quests that fail when the shown quest is completed

The counts below come from the published database (db_version 1.3.1), which
holds 465 quests. 464 quests have objectives, 271 have required items, 211 have
a line in Requirements and 169 have a prerequisite.

A player opens the pane with different questions. The fixed order answers some
of them late, and some of them not at all.

**What opens this quest?** A player who selects a quest that cannot be started
wants the conditions that hold it. The pane shows the required items first and
the objectives before the prerequisites. 98 quests have both a prerequisite and
required items. For each of them the prerequisites come after the item rows and
after the objectives.

Three conditions have no line in the pane at all: the game edition, the prestige
level and the faction. They make a quest Unavailable, and 52 quests have one of
them: 13 an edition, 3 a prestige level and 36 a faction. Take a player at level
15 without the EOD edition who opens Airmail. Requirements shows one line, the
level, in the color of a met requirement. Only the badge "EOD" names the cause.

**Does this quest fail another quest?** 12 quests have other choices. Completing
one of them marks the others Failed, and the game does not let the player undo
that choice. The pane states this in its last block.
`feature-quest-complete-cascade-confirm.md` added a confirmation at the click.
It recorded the same weakness: the block is "further down the detail panel that
the user may never have scrolled to". The confirmation comes at the click. It
does not help a player who plans which of the two quests to do. In the left
pane of Figure 1 the warning comes after four item rows, the objectives box and
the prerequisites. The names in the block are also plain text, so the player
cannot open the other quest from there.

**What exactly must I do?** The objectives are in a box that is 200 units high
and has its own scrollbar (`ObjectivesScrollViewer`). The box is inside the
scrolling part of the pane, so the player works two scrollbars. The text wraps at
a fixed width of 260 units, the default `maxWidth` of
`WikiMarkupHelper.CreateRichTextBlockWithoutBullet`. At that width 918 of the
1,339 objectives need more than one line, and the objectives of 59 quests do not
fit in the box. The fixed width also ignores the width of the pane. At the
default width of 350 units, 60 quests have an objective whose end is cut off.
When the pane shows its own scrollbar, 192 quests have one. The user can drag
the pane down to 250 units, and there almost every quest has one. In a wider
pane the text still wraps at 260 units.

**What does this quest lead to?** The app knows the answer and does not show it.
`QuestDbService.BuildLeadsToReferences` fills `TarkovTask.LeadsTo` on every
load, and 158 quests are a prerequisite of another quest. `README.md` lists
follow-ups among the things that the Quests tab shows. The pane shows
prerequisites only.

Six smaller defects are in the same pane:

- The rows of Required Items, Prerequisites and Other Choices do not wrap. The
  badge is the last part of a row, so it is the first part that is cut off in a
  narrow pane.
- The code never resets the scroll position of the pane. After the player
  scrolls down in one quest, the next selected quest opens at that position, and
  its first blocks are out of view.
- The texts that the pane writes are English literals in `QuestListPage.xaml`
  and its code-behind. A Korean or Japanese user reads "Objectives",
  "Prerequisites" and "Mark Complete" beside a localized quest name. The
  Requirements lines and the Kappa block are already localized.
- A prerequisite row does not say what the prerequisite must be. 22 of the 188
  rows need something other than completion, or accept something besides it. 19
  need that the player accepts the quest, one needs that it fails, and two accept
  completion or failure. Hot Wheels - Let's Try Again is Locked while its only
  prerequisite, Hot Wheels, shows Done, because Hot Wheels must fail.
- The Guide block never shows. It reads `TarkovTask.GuideText` and
  `TarkovTask.GuideImages`, and no loader sets either property.
- The "Show on Map" button never shows. `UpdateDetailPanel` collapses it on
  every render, and its click handler is empty.

## Goals

- A player who opens a quest that cannot be started sees first what holds it.
- A player who opens any other quest sees first what to do and what to bring.
- A player learns that completing a quest fails another quest before the click,
  and without scrolling.
- A player reads every objective in full with one scrollbar, at every width of
  the pane. The same is true of every other text and badge of the pane.
- A player sees which quests a quest leads to, and opens any quest that the pane
  names with one click.
- A Korean or Japanese user reads the pane's own texts in the app's language.

## Non-Goals

- Changing quest status. `QuestProgressService.GetStatus` and the gates it
  applies stay as they are. This change only moves and adds display.
- Changing the completion confirmation of
  `feature-quest-complete-cascade-confirm.md`.
- Showing what a quest gives: reward items, experience or trader unlocks. The
  published database does not carry rewards.
- Showing the whole chain after a quest, or a graph of the quest tree (D4).
- Changing the quest list: its rows, its order, its filters and its loyalty
  sections.
- Translating the badges: the status words (Active, Locked, Done, Failed) and
  the badges that name a requirement, such as "Lv.26". The status chips and the
  list rows use the same words, and a change of them is a change of the whole
  tab (D8).
- Translating text that comes from data. Objective text comes from the wiki in
  English. Quest and item names follow the rules they follow today.
- A guide for a quest, or a jump from a quest to the Map tab. The two removed
  elements gave neither (D7). Each needs its own proposal: a guide needs
  published data, and a jump needs a decision about the map filters.
- Localizing the trader names outside the pane: the trader filter and the Items
  tab (D13).
- Blocks that the user can collapse or reorder.
- The detail panes of the Items, Collector and Hideout tabs.

## Requirements

Figures 1 and 2 are mockups of the layout. They are drawings, not screenshots of
the app. The quests and their data come from the published database. The player
level and the statuses are examples. A cyan label names the requirement that a
part shows, and a dashed cyan frame marks a new element. An underline marks a
name that is a link. The cyan notes in italics and the line "scrolls below this
line" only explain the figures. The app does not get them. The figures draw the
English texts.

Block order:

- R1: The scrolling part of the pane has two block orders, selected by the
  status of the shown quest.
  - When the status is Locked, LevelLocked or Unavailable, the order is
    Requirements, Prerequisites, Objectives, Required Items, Next Quests.
  - When the status is Active, Done or Failed, the order is Objectives, Required
    Items, Requirements, Prerequisites, Next Quests.

  A block without content does not show, as today.
- R2: The Kappa quests block of the Collector quest comes directly after
  Prerequisites in both orders.
- R16: Requirements also shows a line for the edition that the quest needs or
  excludes, for its prestige level and for its faction. The order of the lines
  is the order in which `QuestProgressService.GetStatus` checks the conditions:
  edition, prestige level, faction, player level, Scav karma, trader loyalty.
  The color of a line says whether the condition is met, by the same rule that
  `GetStatus` applies.
- R3: When the status of the shown quest changes, the block order changes in the
  same refresh as the status badge.
- R4: When the pane changes to another quest, it shows that quest from the top.
  It also goes to the top when a refresh changes the block order (R3). Every
  other refresh of the same quest keeps the scroll position, and so does a
  selection of the quest that already shows. A refresh follows a change of
  progress, of the profile values, of the language or of the database. Two
  quests are the same when their normalized names are equal, because a reload of
  the database replaces the quest objects.

<img src="images/2026-12-27-quest-detail-pane-before-after.png" width="780"
     alt="Mockup of the detail pane of one quest today and after this change">

Figure 1 (mockup): the pane of The Price of Independence with the status Active,
today and after this change. Both panes are drawn whole. The app shows the part
that fits its window.

The warning:

- R5: The fixed part of the pane shows a warning directly below the action
  buttons when both of these hold:
  - The shown quest is not Done.
  - Completing it would mark at least one of its other choices Failed. That is
    an other choice that is neither Done nor Failed.

  The warning says that completing this quest fails the listed quests. It lists
  exactly the other choices that the completion would mark Failed, each with its
  trader and its status badge.
- R6: The other choices that the warning does not list show in the last block of
  the scrolling part, in the same form. The block has the title "Other Choices"
  and the badge "Mutually Exclusive", and it has no warning sentence. Every
  other choice therefore shows in exactly one place.
- R7: The rule of R5 reads the plan of
  `QuestProgressService.GetCompletionCascade`, which the confirmation dialog
  also shows. The warning lists the quests that the dialog would list as failed.
  The plan and the badges of the pane come from the same reading of the
  progress.

The objectives:

- R8: The Objectives block shows every objective of the quest. It has no height
  limit and no scrollbar of its own. The pane has one vertical scrollbar.
- R9: Every text in the pane wraps at the width of the pane, at every width from
  the minimum of 250 units. This covers the objectives, the item rows, the quest
  rows, the requirement lines and the fixed part. No text and no badge is cut
  off. The checkbox and the "Optional" badge of an objective stay, and so does
  the line through the text of an objective that the player checks.

The quests that follow:

- R10: The Next Quests block lists each quest that has a prerequisite row naming
  the shown quest. It does not list the quests that follow those quests. The
  rows are in the order of the flat quest list.
- R11: A row shows the name of the quest and the status badge that the quest
  list shows for it. A row carries a note when its prerequisite row names a type
  other than Complete, or a second type besides Complete:
  - "after this quest is accepted", for a row of the type Accept
  - "after this quest fails", for a row of the type Fail
  - "after this quest is completed or failed", for a row that accepts both

  A row that belongs to an OR group gets no note about the group. The
  Prerequisites block of the listed quest shows the group.
- R17: A row of the Prerequisites block carries a note by the same rule:
  - "met when accepted", for a row of the type Accept
  - "met when failed", for a row of the type Fail
  - "met when completed or failed", for a row that accepts both
- R12: Every quest name in Prerequisites, in Next Quests, in the warning and in
  Other Choices is a link. It is underlined at all times, takes the keyboard
  focus with Tab, and opens with a click or with Enter. Opening it behaves as a
  click on a prerequisite does today. The filters stay, a hidden quest shows
  with the notice of `feature-preserve-quest-filters-on-navigation.md`, and a
  collapsed loyalty section opens as R12 of
  `2026-12-26-quest-loyalty-sections.requirements.md` describes. After a link
  opens a quest, the keyboard focus stays in the pane. While the app's window is
  active, the focus also stays there when a refresh (R4) replaces the focused
  link or objective checkbox.

<img src="images/2026-12-27-quest-detail-pane-orders.png" width="780"
     alt="Mockup of the two block orders of the detail pane">

Figure 2 (mockup): the two block orders. The left pane shows Offensive
Reconnaissance for a player at level 15 with Mechanic at loyalty level 1. The
right pane shows Chemical - Part 4 with the status Active. Its two other choices
open when it is accepted, so they are also its next quests.

Removal and wording:

- R13: The Guide block and the "Show on Map" button no longer exist, with the
  code that only they and the objectives box use. This covers
  `TarkovTask.GuideText`, `TarkovTask.GuideImages`, `GuideImage`,
  `GuideImageViewModel`, `UpdateGuideSection`, `LoadGuideImagesAsync`, the
  handlers and the fields of the guide images,
  `ImageCacheService.GetWikiImageAsync`, `BtnShowOnMap_Click` and
  `NestedScrollViewer_PreviewMouseWheel`. No screen changes because of this
  requirement.
- R14: Every text that the pane writes has a string in English, Korean and
  Japanese, as in the table. The texts are in the app's language from the first
  time that the tab opens, before the player selects a quest. They follow a
  change of the language without a restart. The words "OR", "FIR" and "LL" and
  the status words on the badges stay English in every language.

  | Text | English | Korean | Japanese |
  |---|---|---|---|
  | Empty pane | Select a quest to view details | 퀘스트를 선택하면 상세 정보가 표시됩니다 | クエストを選択すると詳細が表示されます |
  | Wiki button | Wiki | 위키 | Wiki |
  | Complete button | Mark Complete | 완료 처리 | 完了にする |
  | Reset button | Reset | 리셋 | リセット |
  | Trader label | Trader: | 트레이더: | トレーダー: |
  | Status label | Status: | 상태: | ステータス: |
  | Map label | Map: | 맵: | マップ: |
  | Block title | Objectives | 목표 | 目標 |
  | Objective badge | Optional | 선택 사항 | 任意 |
  | Block title | Required Items | 필요 아이템 | 必要アイテム |
  | Item kinds | Hand over, Required, Optional | 제출, 필요, 선택 사항 | 納品, 必要, 任意 |
  | Block title | Requirements | 요구 조건 | 必要条件 |
  | Requirement line (new) | Edition: EOD | 에디션: EOD | エディション: EOD |
  | Requirement line (new) | Not for the Unheard edition | Unheard 에디션은 진행할 수 없음 | Unheardエディションは対象外 |
  | Requirement line (new) | Prestige 2 (Current: 0) | 프레스티지 2 (현재: 0) | プレステージ 2 (現在: 0) |
  | Requirement line (new) | Faction: BEAR | 진영: BEAR | 陣営: BEAR |
  | Block title | Prerequisites | 선행 퀘스트 | 先行クエスト |
  | Group label | OR Group | OR 그룹 | ORグループ |
  | Block title (new) | Next Quests | 후속 퀘스트 | 後続クエスト |
  | Row note (new) | after this quest is accepted | 이 퀘스트를 수락한 뒤 | このクエストの受注後 |
  | Row note (new) | after this quest fails | 이 퀘스트가 실패한 뒤 | このクエストの失敗後 |
  | Row note (new) | after this quest is completed or failed | 이 퀘스트를 완료하거나 실패한 뒤 | このクエストの完了または失敗後 |
  | Prerequisite note (new) | met when accepted | 수락하면 충족 | 受注で達成 |
  | Prerequisite note (new) | met when failed | 실패하면 충족 | 失敗で達成 |
  | Prerequisite note (new) | met when completed or failed | 완료하거나 실패하면 충족 | 完了または失敗で達成 |
  | Warning | Completing this quest fails these quests: | 이 퀘스트를 완료하면 아래 퀘스트가 실패 처리됩니다. | このクエストを完了すると、以下のクエストは失敗になります。 |
  | Block title | Other Choices | 다른 선택 | 他の選択肢 |
  | Block badge | Mutually Exclusive | 상호 배타적 | 相互排他 |

- R18: Every trader name in the pane is the name in the app's language, as in
  the Requirements lines today. This covers the trader of the quest and the
  traders in the warning and in Other Choices. A trader without a name in that
  language keeps the English name.
- R15: Automated tests cover these:
  - the block order of R1 for each of the six statuses
  - the position after another quest, after a new block order and after any other
    refresh (R4)
  - the content of the warning and of Other Choices, also for a quest with one
    choice Done and one that can still fail (R5, R6)
  - the width of every kind of row at 250 units, and the line through a checked
    objective (R9)
  - each note of R11 and R17
  - one link of each kind in R12, with the mouse and with the keyboard
  - each new line of R16, met and not met
  - the strings of R14 in each language

## Decisions

- **D1: The pane has two block orders, selected by status.** The maintainer
  chose this on 2026-12-27. Two alternatives were considered. One fixed order
  (Requirements, Prerequisites, Objectives, Required Items, Next Quests) keeps
  every block in one place. It was rejected because an Active quest then shows
  conditions that are already met above its objectives. Three orders, with Next
  Quests first for a Done or Failed quest, were rejected because each order is
  one more layout to learn. A Done quest has little left to read, so its Next
  Quests block is near the top in any order. Revisit if users report that they
  look for a block in the place of the other order. The design review named
  another alternative: one order, plus a line in the fixed part that names the
  condition that the quest waits for. It was not taken, because the status badge
  in the fixed part already names most of these conditions. The player who reads
  the badge then looks for the details and for the links to the prerequisites,
  and these must be near the top.

- **D2: A quest that cannot be started is one with the status Locked,
  LevelLocked or Unavailable.** These are the statuses for which the player
  cannot do the objectives now. The alternative was to put Failed in the same
  group. It was rejected because a Failed quest has no condition left to meet,
  and its objectives are the record of what the player did. Revisit if a Failed
  quest can be started again under a condition that the pane can show.

- **D3: The warning is in the fixed part, below the action buttons, and only
  while a completion would fail a quest.** The maintainer chose the place on
  2026-12-27, after the design review. Three alternatives were considered. A
  place above the buttons was in the first draft. It was rejected because it
  moves Mark Complete down on the quests that have a warning, and out of view in
  a very low window. The second is to make the block the first one of the
  scrolling part. It was rejected because the Mark Complete button is in the
  fixed part, and the warning must stay beside it when the player scrolls. The
  third is to show the warning for every quest that has other choices. It was
  rejected because the sentence is false for a Done quest and for a quest whose
  other choices are all Done or Failed. A warning that is often false is one
  that users stop reading. For the same reason the warning leaves out a choice
  that is already Done or Failed. Six quests have two other choices, so one can
  be Done while the other can still fail. The choices that the warning leaves
  out are a record, so they show in the last block (R6). Revisit if a quest gets
  more than a few other choices. The published database has two at most.

- **D4: Next Quests lists the direct quests only, as links.** The maintainer
  chose this on 2026-12-27. Listing the whole chain was rejected. It mixes
  quests that open next with quests that open much later, and the player can
  follow the links. Showing only a count was rejected because the player must
  then find the quests in the list. 133 of the 158 quests with a next quest have
  one, and the largest number is five, so the block stays short.

- **D5: The block is named "Next Quests", not "Unlocks".** A listed quest can
  have other prerequisites, a level or a loyalty requirement. "Unlocks" would
  promise that it opens. The status badge of each row shows what the quest still
  waits for.

- **D6: The Objectives block has no height limit.** A higher limit and a block
  that the user can collapse were considered. A limit of any height keeps the
  second scrollbar for the longest quests. A collapsible block adds a state to
  store and a click before the player can read. The cost of no limit is in
  Risks.

- **D7: The Guide block and the "Show on Map" button are removed in this
  change.** The maintainer chose this on 2026-12-27. Leaving them was rejected
  because the Guide block would need a place in both orders although it never
  shows. Removing them changes no screen. A guide or a jump to the map can come
  back with its own proposal (Non-Goals).

- **D8: The pane's own texts are localized here, and the status words are
  not.** The maintainer chose on 2026-12-27 to localize the pane in this change.
  A new block title in three languages beside English titles would look like a
  defect in Korean and Japanese. The status words stay English because the
  status chips and the list rows use the same words. Translating them in the
  pane alone would give one status two names.

- **D9: The Kappa quests block follows Prerequisites.** Both blocks are about
  quests to complete around Collector, so a player reads them together. They
  stay two blocks, because `feature-kappa-collector-1-1.md` keeps the two sets
  apart: the prerequisites hold Collector, and the Kappa quests do not.

- **D10: The scroll position resets on another quest and on a change of the
  block order.** Resetting on every refresh was rejected. A progress event from
  the game log would then move the pane while the player reads it. Keeping the
  position when the order changes was rejected too, because the same position
  then shows a different block.

- **D11: Requirements lists every condition that can make a quest
  Unavailable.** The maintainer chose this on 2026-12-27, after the design
  review. Leaving the badge as the only place was rejected. The first goal is
  that a blocked quest shows first what holds it. 27 of the 36 faction quests
  have neither a line in Requirements nor a prerequisite. The DSP decode
  count is the one condition of `GetStatus` that gets no line, because no quest
  in the published database has it.

- **D12: The rows of Prerequisites and of Next Quests carry notes by one
  rule.** The maintainer chose the notes in Prerequisites on 2026-12-27, after
  the design review. Notes in Next Quests only were rejected, because the same
  condition is then explained on one side of the pair and not on the other. The
  words differ: in Next Quests the shown quest is the condition, and in
  Prerequisites the listed quest is.

- **D13: The pane shows localized trader names.** The maintainer chose this on
  2026-12-27, after the design review. Leaving the English names was rejected.
  The pane then gives one trader two names, "Skier" in the fixed part and
  "스키어" in Requirements. The cost is that the trader filter of the tab and the
  Items tab still use the English names. Revisit when those change.

## Risks

- A block has a different place in the two orders. A user who learned today's
  places must learn two. The order of a quest can also change while it is shown,
  when the player enters a new level or completes a prerequisite (R3). Accepted:
  the change of the order follows a change of the status badge above it.
- In the order that starts with Objectives, a long list of objectives pushes
  Required Items down. 16 quests have more than eight objectives, and the
  Collector quest has 44. Accepted: one scrollbar reaches everything, and the
  item rows are also on the Items tab. Revisit if users report that they miss
  the items of such a quest.
- The warning makes the fixed part higher for the 12 quests that have other
  choices, by about 75 to 95 units. At the minimum window height of 400 the
  fixed part already takes the whole pane for every quest. The scrolling part
  and the warning are therefore out of view there. In a window a little higher,
  only those 12 quests lose the scrolling part. Accepted: the warning has two
  rows at most with the current data, and the buttons keep their place because
  the warning is below them.
- A person has not checked the Korean and Japanese texts of R14 against the
  game's own words. The Japanese strings of the app already name a prerequisite
  in two ways (先行クエスト and 前提クエスト). Check the table before the
  release.
- Problem states how many quests have objectives that do not fit. Those numbers
  come from a measurement outside the app, with the app's fonts, its styles and
  its text code. It used the default font size and English. Nobody counted them
  in the running app.
- A row in Next Quests can read as "this quest opens that quest" although the
  listed quest waits for more (D5). Accepted: the badge of the row shows its
  real status.
