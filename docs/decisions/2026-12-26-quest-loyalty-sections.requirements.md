# Product Requirements: Loyalty sections in the quest list and on the map

Technical Design: [Loyalty sections in the quest list and on the
map](2026-12-26-quest-loyalty-sections.design.md)

## Summary

The 1.1 game shows a trader's tasks in sections: loyalty level 1 to 4, then
main tasks. The Quests tab groups its list under the same sections. Each
section header shows how many of its quests are done and how many are
Active. The Map tab's quest drawer gains one chip per section, and the
selected chips limit the objective markers and the drawer list. With no chip
selected, the map shows what it shows today. The section of each quest is
new published data, read from the wiki. Quest status, the existing filters
and the order inside a section do not change.

## Problem

Since EFT 1.1 the game's task screen shows a trader's tasks in sections.
"Loyalty level 1" to "Loyalty level 4" hold the trader's side tasks. "Main
tasks" holds the story chains. A last section holds the daily and weekly
operational tasks. This document calls a quest's place in that layout its
section, and writes the five that matter here as LL1, LL2, LL3, LL4 and main.

The app does not know a quest's section. `QuestProgressService.GetStatus`
reads `QuestTraderRequirements` for its loyalty gate, but that table is a
different thing. It has a row for 91 of the 291 quests that sit in an LL
section. Two earlier documents deferred the category because no source
published it: `feature-eft-1-1-roadmap.md` and
`feature-quest-data-1-1-refresh.md`. That has changed. The wiki's quest
infobox gained an `LL requirement` field in September 2026. On 2026-12-26
the field carries a level on 291 of the 488 quests that the bundled database
publishes (db_version 1.1.0). It is filled for all seven traders that have
four loyalty levels, and for five Fence quests.

The section tells a player how hard a quest is. The table counts the tasks
that the JSON API serves for those seven traders. The section of each task
comes from the wiki, joined by task id on 2026-12-26.

| Section | Tasks | Required player level, median (highest) | Reward XP, median | Has a kill objective | Has a prerequisite quest |
|---|---|---|---|---|---|
| LL1 | 70 | 0 (1) | 3,000 | 24% | 0% |
| LL2 | 93 | 0 (25) | 10,000 | 23% | 2% |
| LL3 | 83 | 0 (29) | 28,000 | 35% | 10% |
| LL4 | 51 | 36 (55) | 65,000 | 65% | 12% |
| Main | 104 | 12 (50) | 28,000 | 28% | 91% |

The Quests tab cannot show this. `QuestListPage` shows one flat list in a
static progression order: a quest follows its prerequisites.
`feature-quest-unlock-sort.md` chose that order when quests formed long
chains. The last column of the table shows what 1.1 left of it. Almost no
quest in an LL section has a prerequisite. The order therefore says nothing
about which of them to do first.

A read-only script over the bundled database shows the size of the problem.
The counts in this section describe db_version 1.1.0, before the refresh that
D9 puts first. The proportions matter here, not the exact counts.
It follows the gate order of `QuestProgressService.GetStatus` for a fresh
profile at level 15 with every trader at loyalty 1. It is a script and not
the app, so its counts are approximate. About 206 quests are Active: 70 in
LL1, 60 in LL2, 43 in LL3, 15 in LL4, 9 main and 9 without a section. The
list shows them mixed together. A player who wants to finish the LL1 quests
first cannot learn from the app which quests those are.

The Map tab has the same problem in a smaller space.
`MapQuestMarkerManager.RefreshMarkers` draws every objective of every Active
quest that has a position on the selected map. The quest drawer, the
panel at the left of the map that lists those objectives, filters by status
and by objective type. Neither filter separates the quests for a new player
from the quests for later. The table counts, for the same fresh profile, the
objectives with a position on each map. An objective without a map of its own
takes the quest's location, as `QuestObjective.EffectiveMapName` does. One
objective can have several positions: the 37 objectives on Streets of Tarkov
give 48 markers.

| Map | Quests | Objectives | LL1 | LL2 | LL3 | LL4 | Main or no section |
|---|---|---|---|---|---|---|---|
| Streets of Tarkov | 19 | 37 | 0 | 25 | 12 | 0 | 0 |
| Shoreline | 18 | 35 | 6 | 23 | 6 | 0 | 0 |
| Customs | 21 | 33 | 30 | 3 | 0 | 0 | 0 |
| Woods | 15 | 28 | 19 | 3 | 2 | 0 | 4 |
| Factory | 11 | 19 | 1 | 16 | 1 | 0 | 1 |
| Interchange | 7 | 17 | 7 | 10 | 0 | 0 | 0 |
| Lighthouse | 9 | 15 | 0 | 0 | 15 | 0 | 0 |
| Reserve | 6 | 14 | 0 | 0 | 14 | 0 | 0 |
| Ground Zero | 8 | 9 | 8 | 1 | 0 | 0 | 0 |
| The Lab | 1 | 1 | 0 | 0 | 0 | 1 | 0 |

The table also shows that the sections divide the maps. Most LL1 work is on
Customs, Woods and Ground Zero. Most LL2 work is on Streets of Tarkov,
Shoreline and Factory. The markers on Reserve and Lighthouse are all LL3. A player
who starts with the lower sections therefore also knows which map to play
next. A map that shows only the chosen sections also shows fewer markers.

## Goals

- A player can plan in the Quests tab from the lowest section upward. The player
  can see for each section how much is done and how much is available.
- A player can limit the map to one or several sections chosen for a raid. The
  player can return to the full view in one step.
- The app groups quests as the game's task screen does, so a quest found in
  one is easy to find in the other.
- A user who turns the grouping off, and a database without the section data,
  get today's behavior.

## Non-Goals

- Changing quest status. The section is a display category.
  `QuestProgressService.GetStatus` gates a quest on trader loyalty only where
  `QuestTraderRequirements` has a row. It also does not model the 1.1
  conditions that count the completed tasks of a section, which the JSON API
  carries on 168 tasks. The fresh profile above has 58 Active quests in LL3
  and LL4, although the wiki gives them a loyalty requirement of 3 or 4. That
  is a defect of the unlock judgment and gets its own change. The wiki's
  `LL quests` field, the count of completed tasks that a quest needs, belongs
  to that change. This view does not hide the defect and does not depend on
  its fix.
- Fixing the quest list's map filter, which hides quests whose location is
  "Any" (issue #59).
- Operational (daily and weekly) tasks. No source publishes them.
- Selecting sections for the user, for example the lowest section with work
  on the selected map (D2).
- Refreshing the quest set to the current game data. That is a separate change
  with its own review, and it ships before this one (D9).
- Reproducing the game's per-trader tabs, or its collapsible chains inside
  "Main tasks".
- Changing the progression order inside a section, the status chips, or the
  trader, map and search filters.
- Quest markers on the overlay minimap. `OverlayMiniMapWindow` draws none
  today, and this change does not switch them on.

## Requirements

Figures 1 to 3 are mockups of the layout. They are drawings, not screenshots
of the app. Their numbers are examples and differ from the counts in Problem.
A cyan label names the requirement that a part shows, and a dashed frame
marks a new control. Three parts of Figures 2 and 3 only explain the figure: the
"Shown" line, the "Markers" label and the message on the map area. The app does
not get them. Figure 1 leaves out the existing BEAR and USEC switch.

- R1: The published database carries one optional section value for each quest:
  loyalty level 1, 2, 3 or 4, main, or no value. `WikiQuestService` in
  TarkovDBEditor reads it from the `LL requirement` field of the wiki quest
  infobox.
- R2: A quest is main when all of these hold:
  - Its wiki page has the `LL requirement` field.
  - The field is empty.
  - The JSON API serves the quest.
  - Another quest of its trader carries a level.

  A quest without a level that fails one of these has no value. A page without
  the field is such a case.
- R3: The value is an additive column inside the current data format. A released
  client reads the new database unchanged. `DataFormatDriftTests` passes after
  its baseline adopts the addition. The report of `tools/DataDiff` for the
  publish lists the section of every quest and shows no added, removed or
  renamed quest.
- R4: The database build reports each quest whose wiki section disagrees with
  the JSON API. The rule is that quests which share one `globalVariable`
  requirement share one trader and one section. The report names the quest and
  does not change the published value. It also states how many quests it
  compared, and a run that compared none fails.
- R5: `QuestDbService` detects the column on read, as it does for its other
  optional columns. With a database that lacks it, the list is flat, the
  grouping checkbox and the map chips are hidden, and nothing else changes. A
  value outside R1 reads as no value, so later data can add one safely.
- R6: With grouping on, `QuestListPage` shows the quests that pass the filters
  under section headers. The order is LL1, LL2, LL3, LL4, main, then one group
  named Other for quests without a value. A section with no quest to show has no
  header.
- R7: Grouping applies with every value of the trader filter, "all traders"
  included.
- R8: Inside a section, quests keep the progression order of today's flat list.
- R9: A header shows the section name, the done and total counts, and the Active
  count. They are the numbers of the Done, All and Active status chips, each
  limited to the section, so the counts of all sections add up to the chips. A
  section with no quest to show has no header (R6), so the headers on screen can
  add up to less. The counts change in the same refresh as the chips.
- R10: A click on a header collapses or expands its section. All sections start
  expanded. The collapsed set persists across restarts.
- R11: A checkbox in the filter bar turns grouping on and off. It is on by
  default, and its state persists. Off gives today's flat list in today's order.
  Every control of the filter bar stays reachable at the window's minimum width
  of 600.
- R12: Navigation starts from a prerequisite link, the Items tab, the Collector
  tab or the "Show in list" button. It selects a quest that passes the filters
  and scrolls to it. A collapsed section that holds the quest expands, and the
  expansion persists like a click. A quest that the filters hide keeps today's
  behavior: the detail pane shows it with a notice, and no section expands. A
  collapsed section never causes that notice. A refresh caused by progress or
  data expands no section.

<img src="images/2026-12-26-quest-loyalty-sections-list.png" width="780"
     alt="Mockup of the quest list grouped under six section headers">

Figure 1 (mockup): the quest list with grouping on and the status chip Active
selected. The figure draws only the first rows of the two open sections.

R13, R16 and R22 use the term **map objective**. It is an objective of an Active
quest that has a position on the selected map. Today's markers use the same rule.

- R13: The quest drawer on `MapPage` shows one chip for each section in the
  list's order, the group without a value included. A chip shows how many
  quests of its section have an unfinished map objective.
- R14: The user can select any number of chips. With one or more selected,
  the objective markers and the drawer list hold only quests of the selected
  sections. With none selected, they hold all sections, as today.
- R15: The selection is one setting for all maps. It survives a map change
  and a restart.
- R16: When chips are selected and none of their sections has an unfinished map
  objective, the drawer shows a hint. It says that the selected sections have no
  unfinished markers on this map. It names each section that has some, and one
  click on a name adds that section to the selection. The text says "markers"
  because a quest can have work on the map without a known position. It says
  "unfinished" because the map still draws completed markers when the user does
  not hide them.
- R17: The drawer list shows the section of each quest. It orders quests by
  section before its existing order.
- R18: In the drawer list, the section selection combines with the status
  filter, the type filter and the "This Map" checkbox. An objective shows only
  when it passes all of them. The markers combine the section selection with the
  setting that hides completed objectives, and with nothing else. The drawer's
  other filters do not affect the markers, as today.

<img src="images/2026-12-26-quest-loyalty-sections-map.png" width="780"
     alt="Mockup of the map with the section chips in the quest drawer">

Figure 2 (mockup): the quest drawer with LL2 selected on Streets of Tarkov.
The dashed circles show the hidden
markers in this figure only, and the app does not draw them. The marker
positions are the objectives' coordinates, drawn without the map image.

<img src="images/2026-12-26-quest-loyalty-sections-map-empty.png" width="780"
     alt="Mockup of the hint for a map without objectives of the selection">

Figure 3 (mockup): LL1 and LL2 selected on Reserve, where only LL3 has
objectives. The drawer names LL3, and one click adds it to the selection.

- R21: The chips, the hint of R16, the drawer list and the markers change
  together. They follow a change of quest or objective progress, of the selected
  map, of the selection and of the database. They also follow a change of the
  profile values that decide a quest's status, such as level and trader loyalty.
  The counts stay correct while the quest markers are switched off, and switching
  them on draws the markers of the current map.
- R22: The progress count and the bar at the top of the drawer cover the map
  objectives of the selected sections. When no chip is selected, they cover all
  map objectives.
- R19: Section headers use the wording in the table. The map chips shorten the
  four levels to LL1, LL2, LL3 and LL4. Every new control has strings in the
  three languages.

  | Section | English | Korean | Japanese |
  |---|---|---|---|
  | LL1 to LL4 | Loyalty level 1 | 우호도 레벨 1 | ロイヤルティレベル 1 |
  | Main | Main tasks | 주요 임무 | メインタスク |
  | No value | Other | 기타 | その他 |

- R20: `feature-quest-unlock-sort.md` and its Korean copy each carry a
  `Superseded in part by` note that names this document.

## Product Decisions

- **D1: The list groups by section across traders, not only when one trader
  is selected.** Grouping only under a single-trader filter was considered.
  It copies the game's screen exactly, because the game shows one trader at a
  time. It was rejected because the section means the same across traders.
  The first table holds for the seven traders together, and so does the
  split by map. A player can then answer "what first" without choosing a
  trader.
  With one trader selected, the result is the game's layout anyway. Revisit
  if a patch makes one trader's sections differ in difficulty from another's.

- **D2: The map selects sections with multi-select chips, and no selection
  means all sections.** Two other forms were considered. The first is a
  ceiling ("show up to LL2"). It assumes that the sections form one order, but
  main and the group without a value have no place in that order. Chips can
  express a ceiling (select LL1 and LL2), and also what a ceiling cannot:
  LL3 only on Reserve, or main only. The second is an automatic default, the
  lowest section with objectives on the selected map. It was rejected for the
  first version because it changes the map without an action by the user, and
  no recorded need asks for it. Revisit when users report that they select
  the chips again on every map change.

- **D3: Main comes after LL4, as in the game.** Placing main first was
  considered, because many players plan around the story chains. It was
  rejected for now for two reasons. The game's order lets a player compare
  the two screens line by line, and it keeps LL1 at the top, where a new
  player starts. The prerequisite data also favors it. In 41 prerequisite
  rows a main quest needs a quest from an LL section. In 12 rows it is the
  reverse. Revisit after players have used the view for the first weeks of a
  wipe. If they plan around main first, move it or make its position a
  setting.

- **D4: Grouping is on by default.** Off by default was considered, because
  it changes nothing for a user who does not ask. It was rejected because the
  game shows sections by default, so a 1.1 player expects them. A default
  flat list would also keep the problem above for every user who does not
  find the checkbox. The cost is that the list changes for every user on
  update. The checkbox restores the flat list with one click. Revisit if
  feedback after the release asks for the flat list as the default.

- **D5: With grouping on, the section decides a quest's position before its
  prerequisites do.** A quest can then appear above its prerequisite, when the
  prerequisite sits in a later section. This holds for 22 of the 188
  prerequisite rows of the bundled database. In 12 rows an LL3 or LL4 quest
  needs a main quest: Broadcast - Part 3 needs Broadcast - Part 2. In 10 rows a
  main quest needs a quest in Other. Moving such quests
  so that every prerequisite comes first was rejected. A quest in a section
  other than the game's defeats the purpose of the grouping, and the detail
  pane still names the prerequisite. The prerequisite order holds inside each
  section, and everywhere with grouping off. Revisit if users report that
  they cannot find a prerequisite.

- **D6** (the wiki is the source of the section, the JSON API is the check) is a
  technical decision and is recorded in Technical Design.

- **D7: Quests without a section form one last group.** Hiding them was rejected
  because the list must hold every quest that passes the filters. Counting them
  as main was rejected because it gives them a label that the game does not. The
  group holds three kinds of quest. The first is the quests of traders without
  loyalty sections (BTR Driver, Lightkeeper, Ref). The second is quests that the
  JSON API does not serve. In db_version 1.1.0 these were the seasonal quests and
  quests that the game had removed, such as the Make Amends chain. The refresh of
  D9 left none, but a new season can add some. The third is any quest whose wiki
  page lacks the field. Classifying by the wiki field alone was considered for
  the second kind. It was rejected because nine such quests of db_version 1.1.0
  had an empty field, and they would have appeared among the main tasks. Under
  R2 the bundled database (db_version 1.3.1) has 298 quests in LL1 to LL4, 113
  main and 54 in Other. Revisit if the game shows those traders' tasks under a
  section name of their own.

- **D8: The map keeps one selection for all maps.** One selection per map
  was considered. It was rejected because the selection states a plan ("LL1
  and LL2 for now") that does not change with the map. A selection stored for
  each map would also hide the reason why a map looks empty. R16 covers the
  case where the selection has no objective on a map. Revisit if users report
  that they need a different selection for each map.

- **D9: A full quest refresh ships first, as its own change.** The editor
  rebuilds the whole quest set or nothing. Run against today's sources, a
  rebuild adds about 44 quests and drops about 15 that the JSON API no longer
  serves. Two alternatives were considered. A step in the editor that fills
  only the section column was rejected. The list would still lack the new
  quests, and the editor would have a second way to write quest data. Doing the
  refresh inside this change was also rejected. A review could then not separate
  the effect of the section from the effect of renamed and removed quests on
  recorded progress. The cost is that this change waits for the refresh.
  Revisit if the refresh is blocked for long.

## Risks

- People maintain the section on the wiki by hand. A wrong or missing value
  puts a quest in the wrong section or in the last group. Accepted: R4 reports
  disagreements with the API at build time, and the result of an error is a
  misplaced row, not a wrong status.
- R2 makes 11 Fence quests main, because five Fence quests carry LL1 on the
  wiki. The maintainer decided this on 2026-12-27 from the conditions in the
  JSON API, not from the game's Fence screen. The five LL1 quests have no
  prerequisite and no player level, only a condition on the reputation with
  Fence. Of the 11 main quests, nine have a prerequisite, one has a player
  level, and one (Establish Contact) starts a chain. The main tasks of the other
  traders have the same kinds of condition. Accepted: if the game shows
  something else, a data publish corrects it.
- The fresh-profile counts in Problem come from a script, not from the app.
  `2026-09-22-remove-quest-recommendations.md` counts 224 Active quests for the
  same profile. A script gives exactly 224 when it skips the edition, prestige,
  decode count and karma gates and treats an "Accept" prerequisite as met.
  `GetStatus` applies those gates, which gives 206. The app has not confirmed
  either count for that database. With db_version 1.3.1 it shows 205 Active
  quests for the same profile.
- The Korean headers come from the game's screen. The English and Japanese
  headers have not been compared with the game. Compare them before release.
- The Active count on a header takes over the gap in the unlock judgment that
  Non-Goals names. The grouping makes the gap easier to see: an LL4 header can
  show Active quests for a level 15 player. Accepted: the view shows what
  `GetStatus` says, and a second status rule in the view would be worse. The
  fix is the separate change.
- The default list changes for every user on update (D4).
- With grouping on, R1 of `feature-quest-unlock-sort.md` holds only inside a
  section (D5).
- The drawer is 320 units wide by default, and six chips with counts do not
  fit on one line. Accepted: the chips wrap to a second line.
