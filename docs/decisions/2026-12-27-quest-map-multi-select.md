# Change Proposal: Quest counts and multiple selection in the map filter

## Summary

The Quests tab has a map filter that takes one map and shows no numbers. This
change shows beside every map how many quests the other filters leave there.
The user can select several maps, and the list then shows the quests of all of
them. A new option, "Any location", stands for the quests that name no map. A
selected map hides those quests today (issue #59). A user who does not touch
the filter sees the same list as today, also with a map that a released build
stored. Quest status, the other filters and the Map tab do not change.

## Problem

The filter bar of `QuestListPage` has a map filter, the combo box `CmbMap`. Its
first entry is "All Maps". The other entries are the maps that the quests name,
13 in the published database (db_version 1.3.1). The user selects one entry.
`QuestListFilter` then keeps a quest when one of its maps (`TarkovTask.Maps`)
is the selected map. The entries show no numbers.

The published database holds 465 quests. 259 name one map and 67 name several.
The other 139 name none: their location is "Any".

A player who plans the next raid has three questions about maps. The filter
answers them late or not at all. The examples below use a fresh profile: the
default player level of 15, no recorded progress and no trader loyalty entered.
The app's own code gave the numbers, in a test run over the published database
with `QuestProgressService.GetStatus` and `QuestListFilter`. The profile has
205 Active quests.

**Which map holds most of what I can do now?** The app can count this, but it
shows the result for one map at a time. The player selects a map, reads the
Active chip, and selects the next map. A comparison of all maps takes 13
selections. The table shows what the player finds.

| Map | Active quests |
|---|---|
| Customs | 37 |
| Streets of Tarkov | 32 |
| Woods | 28 |
| Shoreline | 27 |
| Lighthouse | 24 |
| Interchange | 23 |
| Ground Zero | 19 |
| Reserve | 17 |
| Factory | 16 |
| Icebreaker | 4 |
| The Lab | 2 |
| Arena | 0 |
| The Labyrinth | 0 |
| No map (location "Any") | 43 |

The first map has more than twice the quests of the ninth. The answer changes
with the level and the progress of the player, so a fixed table outside the app
cannot give it. 31 of the Active quests name several maps and count under each
of them. The map rows therefore add up to 229, although only 162 Active quests
name a map.

**What can I do on these two maps?** The filter takes one map. A player who
plans raids on two maps in one session switches the filter between them. The
game's transits also take a raid from one map to the next. In the example, 57
Active quests name Customs or Woods, and 8 of them name both. No selection
shows the 57 in one list.

**Where are the quests that need no map?** A quest with the location "Any" has
no map: `QuestDbService.ParseMaps` gives it no list. The filter reads that as
"on no map". A selected map therefore hides all 139 of these quests, and no
entry of the filter shows them. In the example they are 43 of the 205 Active
quests. Issue #59 records the effect. The selected map persists across
restarts. A user who selected a map once sees a list without these quests, and
nothing on the screen says why. Numbers beside the maps alone would show the
gap and not explain it: the map rows above cover 162 of the 205 quests.

## Goals

- A player sees for every map how many quests the current filters leave there,
  without selecting the maps one by one.
- A player sees the quests of several maps in one list.
- A player sees the quests without a map together with the quests of a map, or
  alone.
- A player returns to all maps in one step.
- A user who does not touch the map filter sees the same list as before the
  update. This includes a user who stored a map with a released build.

## Non-Goals

- Changing the Map tab. Its map selector shows one map image at a time, and its
  quest drawer keeps its own filters.
- Counts or multiple selection in the trader filter. It stays a combo box.
  Revisit when a recorded need names it.
- Counting objectives, or telling how near the objectives of a map are to each
  other. The number beside a map is a number of quests (Risks).
- Changing which maps a quest names. The filter reads the location of the quest
  from the published database, as today.
- Changing quest status. `QuestProgressService.GetStatus` and its gates stay as
  they are.
- Translating the map names. The options show the names that the filter and the
  detail pane show today.
- Translating the other texts of the filter bar, such as "All Traders" and
  "Item Req". They are English in every language today.
- A selection that the app makes for the user, for example the map with the
  highest count.
- Marking single quests for a raid. That is a different way to plan and needs
  its own proposal.

## Requirements

Figures 1 and 2 are mockups of the layout. They are drawings, not screenshots
of the app. The numbers are those of the fresh profile in Problem, with the
status chip Active selected. A cyan label names the requirement that a part
shows, and a dashed cyan frame marks the new control. The cyan and gray notes
in italics only explain the figures. The app does not get them. The figures
draw the English texts.

This section calls each entry of the map filter an option. There is one option
for each map and one for the quests without a map (R6).

The counts:

- R1: Every option shows a count. It is the number of quests that the list
  would show with that option as the only selected one and every other filter
  unchanged. The other filters are the search text, Kappa, Item Req, the
  trader, the status chip and the faction. The options that are selected now do
  not change a count. `QuestListFilter` computes the counts, as it computes the
  counts of the status chips.
- R2: A quest that names several maps counts under each of them. The counts
  therefore need not add up to the count of the All chip.
- R3: The counts change in the same refresh as the status chips. They follow a
  change of another filter, of quest progress, of the profile values that
  decide a quest's status, and of the database. They also change while the list
  of options is open. A refresh keeps the list open. It also keeps the focused
  option and the scroll position.
- R4: An option with the count 0 is drawn dimmed. The user can still select it,
  because its count changes with the other filters.

The selection:

- R5: The user can select any number of options. With one or more selected, the
  list shows a quest when one of its maps is selected. With none selected, the
  map filter hides no quest, as "All Maps" does today.
- R6: The option "Any location" stands for the quests without a map. Those are
  the quests whose `TarkovTask.Maps` holds no map. Such a quest shows when this
  option is selected, and when no option is selected. A selection of maps alone
  hides it, as today.
- R7: "Any location" is the first option, and a line separates it from the
  maps. The maps follow in today's order, by name. They show today's names.
- R8: A click on an option selects or deselects it. The quest list changes at
  once, and the list of options stays open. A click outside it, a click on the
  control or the Escape key closes it. The last entry is the command "Clear",
  which deselects every option and leaves the list open. It is disabled when no
  option is selected. The list shows all options when the screen has room for
  them. Otherwise the options scroll, and "Clear" stays visible below them.

<img src="images/2026-12-27-quest-map-multi-select-list.png" width="780"
     alt="Mockup of the open map filter today and after this change">

Figure 1 (mockup): the open map filter today and after this change, with
Customs and Woods selected.

The closed control and the rest of the tab:

- R9: The closed control shows "All Maps" when no option is selected. With one
  option selected it shows the name of that option. With more it shows their
  number, for example "3 selected". With one or more options selected, its tooltip
  and its accessible name list the names of the selected options.
- R10: Every part of the tab that reads the filters follows R5 and R6. These
  parts are the status chips, the section headers, the empty state and the
  notice for a quest that the filters hide. The "reset filters" action
  deselects every option.
- R11: The control works with the keyboard. Tab moves the focus to it. Enter,
  Space or Alt+Down opens the list of options. The list opens with the focus on
  the first selected option, or on the first option when none is selected. The
  arrow keys move between the options, and Space selects or deselects one. Tab
  moves the focus from the options to "Clear", and Enter or Space runs it. The
  focus then goes to the first option, because "Clear" is disabled. Escape
  closes the list and returns the focus to the control. UI Automation gets the
  name, the count and the selected state of each option, and whether the list is
  open. From the control it also gets the selected options, with the list open
  or closed.
- R12: The control has one fixed width at every selection: 160 units, where
  today's combo box has 120. At the default font size this is enough for "All
  Maps" and "Any location" in the three languages. A longer text, such as a long
  map name, ends in an ellipsis. Every control of the filter bar stays reachable
  at the window's minimum width of 600, in the three languages.

<img src="images/2026-12-27-quest-map-multi-select-closed.png" width="780"
     alt="Mockup of the closed map filter with three, no and one option selected">

Figure 2 (mockup): the closed control with "Any location", Customs and Woods
selected, and its tooltip. The last row shows the control with no option and
with one option selected.

Persistence, wording and tests:

- R13: The selection persists across restarts, in the setting that holds the
  selected map today (`questList.map`). A value that a released build stored is
  the name of one map. It restores as that one selected option, and the list is
  the same as before the update. A name that the database does not have is left
  out. This applies at the start, and when a database update removes a map while
  the app runs. The other selected options stay. When none is left, the control
  shows "All Maps".
- R14: The new texts have strings in English, Korean and Japanese, as in the
  table. They follow a change of the language without a restart.

  | Text | English | Korean | Japanese |
  |---|---|---|---|
  | No option selected | All Maps | 모든 맵 | すべてのマップ |
  | Option for quests without a map | Any location | 위치 무관 | 場所指定なし |
  | Several options selected | 3 selected | 3개 선택 | 3件選択 |
  | Command | Clear | 선택 해제 | 選択解除 |

- R15: Automated tests cover these:
  - the rule of R5 and R6 for a quest with one map, with several maps and
    without a map, under no selection, one map, several maps, "Any location"
    alone and "Any location" with a map
  - the counts of R1 under each of the other filters, the count of a quest with
    several maps (R2), and that a selection changes no count
  - the stored value of R13: one name from a released build, several names,
    "Any location" and a name that the database does not have
  - a database update that removes one of two selected maps (R13)
  - the control: selecting with the mouse and with the keyboard, "Clear", the
    text of the closed control for no, one and several options, the dimmed
    option, and the selected options that UI Automation gets (R4, R8, R9, R11)
  - a refresh while the list is open: it stays open, with the same focused option
    and new counts (R3)
  - the width of the filter bar at the minimum window, in each language, and
    that the closed control shows "All Maps" and "Any location" without a cut
    (R12)
  - "reset filters" with several options selected (R10)
  - the strings of R14 in each language, and a change of the language while the
    app runs
  - one end-to-end test that selects two options, restarts the app and finds
    the same selection and the same list

## Decisions

- **D1: A count is what the list would show for that option under the other
  filters.** The maintainer chose this on 2026-12-27. The alternative was a
  count of the Active quests at all times. It keeps one meaning for the number.
  It was rejected because the number and the list then disagree when the status
  chip is not Active. An option says 37, and the list shows 22 Locked quests.
  The status chips already count by this rule, so the tab has one rule for all
  its numbers. The default status chip is Active, so a player sees the Active
  counts without an action. Revisit if users read the number as "quests left"
  while another status chip is selected.

- **D2: The control is a drop-down list with a checkbox for each option.** The
  maintainer chose this on 2026-12-27. Two alternatives were considered. The
  first is a row of chips below the filter bar, one for each option. The counts
  would show at all times, and the Map tab already has such chips for the
  loyalty sections. It was rejected for two reasons. The 14 chips take about
  two lines at the default window width, and more at the minimum width. That is
  an estimate from the width of the status chips. Every user gets those lines
  at all times. Numbers in wrapped lines are also harder to compare than
  numbers in one column. The second alternative is today's combo box with a
  count on each entry. It was rejected because it takes one map only. The cost
  of the chosen form is one click to see the counts, and a control that the app
  must build. Revisit if users ask to see the counts without opening the list.

- **D3: The quests without a map get an option of their own.** The maintainer
  chose this on 2026-12-27. It is the second option of issue #59, and this
  change closes that issue. The first option of the issue was considered: a
  quest without a map matches every map. It is nearer to the game, where such
  a quest is available on every map. It was rejected for two reasons. It adds
  the same quests to every count, 43 in the example, so the counts say less
  about the maps. It also changes the list of a user with a stored map without
  an action by that user. Leaving the quests out of this change was rejected
  too. The counts would then show a gap that the filter cannot explain or
  close. Multiple selection is what makes the option useful: the player selects
  it together with a map. Revisit if users report that they select "Any
  location" with every map.

- **D4: Several selected options show the quests of any of them.** Showing only
  the quests that name every selected map was rejected. It answers a different
  question, which quests span the maps, and the list is short or empty for most
  pairs. In the example 8 quests name both Customs and Woods.

- **D5: A count does not depend on the selected options.** Two other counts
  were considered. One is the number of quests that a click on the option would
  add to the list. The other is the count inside the current selection. Both
  change with every click, so the player cannot compare two maps after
  selecting one. A fixed count per option keeps the comparison that the first
  goal asks for.

- **D6: No selection means all maps, and the list has no "All Maps" entry.**
  An "All Maps" checkbox at the top of the list was considered. It was rejected
  because it needs a rule for what a click on it does while it is checked. The
  "Clear" command does the same in one step and has one meaning. The Map tab's
  section chips follow the same rule: no selection shows everything.

- **D7: The closed control shows a number for two or more options.** Showing
  the names in a row was rejected. The control would change its width with the
  selection, or it would cut off the names at a fixed width. A fixed width
  keeps the other controls of the filter bar in place. The tooltip gives the
  names. The maintainer chose the text "3 selected" on 2026-12-27. "3 maps" was
  rejected, because "Any location" can be one of the three and is not a map.

- **D8: The selection is stored under the existing setting, as names separated
  by commas.** A new setting with a migration of the old value was rejected.
  A map name cannot hold a comma, because the published location uses the comma
  to separate maps. The value of a released build is therefore already a valid
  value with one name. The option "Any location" is stored as `any`, the word
  that the database uses for these quests. The quest loader drops the word from
  a location, so no map can have that name. The cost is in Risks: an older build
  does not understand a value with several names.

- **D9: The maps stay in the order of their names.** An order by count was
  rejected. The counts change with every filter and with progress, so the
  options would move while the player uses them.

- **D10: The closed control is 160 units wide.** The maintainer chose this on
  2026-12-27. Today's combo box is 120 wide and leaves 87 for its text. At the default font size of 18, "All Maps" needs
  67, "Any location" needs 99 and the Japanese "すべてのマップ" needs 125. At 120
  a Japanese user who never touches the filter would see a cut text. Keeping
  120 with shorter texts was considered: "全マップ" needs 72. It was rejected
  because "Any location" is still cut, and so are the names of six maps, as
  they are today. A width that shows every map name was rejected too. "Streets
  Of Tarkov" needs 143, so the control would take 176 and the filter bar would
  wrap at more window widths.

## Risks

- The count is a number of quests, not of objectives. It does not say how many
  objectives a quest has on the map or how near they are to each other. It also
  does not say whether one raid is enough for them. A quest that names eight
  maps counts under each of the eight. Accepted: the count says where to look,
  and the list and the Map tab show the details.
- The filter reads the location of the quest, not the maps of its objectives.
  The two disagree for 7 of the 465 quests. 5 quests without a location have an
  objective on one map. 2 quests have an objective on a map that their location
  does not name. Accepted: this is today's rule, and a data publish corrects a
  wrong location.
- A user with a stored map still does not see the quests without a map until
  the user selects "Any location". Accepted: the list of that user must not
  change without an action (D3), and the option with its count is now on the
  screen.
- The drop-down list is a new control, `MapFilterBox`. It is a combo box without
  items of its own, because a combo box selects only one. WPF still gives the
  button, the closing on a click outside, the return of the focus and the
  expanded state. A list box with multiple selection holds the options. It gives
  most of their keyboard and screen reader support. Four parts are new: the
  "Clear" command, the Enter and Space keys that open the list, some moves of
  the focus, and the selection that the control reports to UI Automation. A
  combo box reports only its own items as selected, so the control passes on the
  selection of the list box. The focus goes to the first selected option when
  the list opens, or to the first option when none is selected. It goes to the
  first option when the focused option goes and after "Clear". R11 and R15 cover
  the new parts.
- The wider control moves the point where the filter bar wraps. In a layout run
  the bar kept its height at the minimum and at the default window width. At a
  bar width of 852 it got one more line in English and Korean. Accepted: the bar
  already wraps, and every control stays reachable (R12).
- A build older than this change does not understand a stored value with
  several names or with "Any location". It falls back to "All Maps" and stores
  that. Accepted: this happens only when a user goes back to an older build
  with the same user data.
- A person has not checked the Korean and Japanese texts of R14 against the
  game's own words. Check the table before the release.
- The numbers in Problem are those of one example profile. They come from the
  app's status and filter code in a test run, not from the running app. The
  count of 205 Active quests agrees with the count that
  `2026-12-26-quest-loyalty-sections.requirements.md` reports for the same
  profile.
- Nobody measured how often players use the map filter. The change rests on the
  question that the filter exists to answer, not on usage data.
