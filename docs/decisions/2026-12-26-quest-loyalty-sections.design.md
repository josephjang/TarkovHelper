# Technical Design: Loyalty sections in the quest list and on the map

Product Requirements: [Loyalty sections in the quest list and on the
map](2026-12-26-quest-loyalty-sections.requirements.md)

## Summary

The database build derives one text value per quest from the wiki page that it
already caches, and writes it to a new nullable column. The app reads the column
when it exists. The quest list stays one flat, virtualized `ListBox`: a section
header is a row of that list, not a WPF group. On the map, one filter by section
runs before the markers and the drawer read the objectives, and one method
refreshes both.

## Non-Goals

- Merging the duplicated `ColumnExistsAsync` helpers (issue #56).
- Calculating quest status from the section.
- Moving the drawer out of `MapPage`, or a general rework of its filters.
- Replacing the list's `ItemsSource` swap with incremental updates.

## Context

Verified at 050a300, the commit on `main` that this change starts from. It
publishes the quest refresh as db_version 1.3.0. "Today" in this document means
that commit.

**Data build.** `WikiQuestService` keeps the full text of each wiki page
(`CachedQuestInfo.PageContent`) and has one `Extract...` method per field. Those
methods return the same null for an empty field and for a missing one, which R2
must tell apart. `RefreshDataService.RefreshDataFromCacheAsync` rebuilds the
quests from the caches without network access. `UpsertQuestsAsync` deletes the
quests that are not in the new set and updates every column of the others.
`TarkovDevJsonClient` does not read a task's `otherRequirements` today. When
upstream answers 304 (not modified), it keeps the cached file, so a cache written
before this change has no such field. Each cache file carries a format number
(`shape`). The client fetches a file with another number in full.

**Quest list.** `QuestListPage.ApplyFilters` builds a `List<QuestViewModel>`,
sorts it by `_unlockRank` and assigns it to `LstQuests.ItemsSource`. The assigned
list is also the test for "does the quest pass the filters".
`CurrentFilteredList` reads it back from the control.
`IsVisibleUnderCurrentFilters` decides between a selection and the
hidden-by-filters notice. `QuestListFilter.CountByStatusTag` computes the chip
counts. The end-to-end helpers in `E2ETestHarness` read only the direct
`ListItem` children of the list.

**Map.** `MapQuestMarkerManager.RefreshMarkers` collects the map's objectives and
draws them. `MapPage.RefreshQuestMarkers` copies them into
`_currentMapObjectives`, which `RefreshQuestDrawer` reads. Two facts conflict
with R21. The progress events call only `RefreshQuestMarkers`. When markers are
switched off, `RefreshMarkers` returns before it collects the objectives, so the
list of the previous map stays. `ApplyDrawerFilters` runs after
`UpdateMapProgress`, so the progress count ignores the drawer's filters.

**Data updates while the app runs.** The task set and the objectives come from
two services, `QuestDbService` and `QuestObjectiveDbService`. Each raises its own
`DataRefreshed`, in no fixed order. `MapPage` listens to the second only.

## Design

**Column (R1, R3, R5).** `Quests.LoyaltySection` is a nullable `TEXT` column with
the values `LL1`, `LL2`, `LL3`, `LL4` and `Main`. `QuestDbService` reads it behind
`ColumnExistsAsync` into a property of `TarkovTask`, and maps any other text to no
value. The service also exposes whether the loaded database has the column. The
checkbox and the chips use that flag for their visibility.

**Derivation (R2).** A new extractor returns one of three results: missing, empty
or a level. The build then applies R2 in a second step. The rule needs the other
quests of the trader and the match with the JSON API. An unexpected field text,
for example `5`, counts as missing and appears in the refresh log.

**Check (R4).** `TarkovDevJsonClient` reads the `globalVariable` entries of
`otherRequirements`. The build groups the quests by variable id. It reports each
group that holds more than one trader or section, with the quests that differ from
the majority. It also reports the number of quests that it compared (TD4). This
change raises the format number of the task cache, so a 304 answer cannot keep a
file that lacks the field.

**Producing the data (R3).** This change starts from the database that the quest
refresh published. The build runs from the wiki cache of that refresh, so the
wiki part of the data does not move. The editor keeps that cache in
`wiki_data/cache/` next to its executable, which git ignores, so the refresh saves
a copy outside the build output. The command is "Refresh Data (from Cache)". "Fetch
Wiki Data" would read the wiki again. The task cache is fetched again for the
check, and it also decides which quests exist. The publish stops when the
`tools/DataDiff` report shows an added, removed or renamed quest. The refresh is
then repeated as its own change. The tool gains a table of the sections: counts,
and the value of each quest.

**List (R6 to R12).** A pure function takes the filtered quests, the ranks, the
status chip counts per section and the collapsed set. It returns the rows: a
header row for each section with a quest to show, followed by the quest rows when
the section is expanded. `ApplyFilters` keeps the filtered quests in a field, and
`CurrentFilteredList` returns that field instead of reading the control. A
collapsed quest therefore still passes the filters, and R12 can expand its section.
A header row is a list item that cannot be selected. It holds a button that takes
keyboard focus and reports its expanded state to screen readers. When the selected
quest is in a section that collapses, the detail pane keeps showing it and no
notice appears. A collapse keeps the scroll position. `CountByStatusTag` runs once
for each section, with the criteria of the chips (R9).

**Settings (R10, R11, R15).** `QuestListSettings` gains the grouping switch and
the collapsed sections. `MapSettings` gains the selected sections. A set is stored
as the column's values joined by commas, with `Other` for quests without a value.
An unknown name is ignored on read. With a database that lacks the column, the map
applies no selection, and the stored one stays for later.

**Map (R13 to R18, R21, R22).** `RefreshMarkers` collects the map's objectives
before it looks at the marker switch. The full list feeds the chip counts and
the hint. The list limited to the selected sections feeds the markers, the
progress count and the drawer. The drawer then applies its own filters as today.
The markers and the drawer take the objectives of Active quests from
`QuestObjectiveService`. It reads the live status, so `MapPage` no longer reads a
status itself.
"This Map", the progress count and the sort of the drawer use the marker rule
for "on this map". That rule knows a map's aliases and display name. Today the
drawer compares the map key only (`MatchesMapKey`), so it hides objectives on
The Lab and The Labyrinth that the map draws. One `MapPage` method refreshes the
markers first and then the drawer if it is open. Progress events, a map change,
a chip click and the marker switch call it directly. The profile setting events
that `QuestListPage` listens to call it through a `RefreshCoalescer`, as on that
page, because one profile change raises many of them. A data update uses the same
`RefreshCoalescer`. `MapPage` also listens to `QuestDbService.DataRefreshed`, so
the sections are right whichever service finishes first. That event and each
reload of the map data only book the refresh. One data update therefore causes
one refresh, or a few when the loads finish at different times. The drawer keeps
its scroll position in a refresh that the user did not start. A language change
and a return to the tab count as started by the user. Today each refresh scrolls
to the selected objective. In the drawer list, a quest's section is a label
before its name. The section is also the first sort key, with the "Group"
checkbox on or off (R17).

### Files touched

- `TarkovDBEditor/Services/`: `WikiQuestService`, `RefreshDataService`,
  `TarkovDevJsonClient`, `TarkovDevDataService`, and the new
  `QuestLoyaltySections` (the rule of R2 and the check of R4)
- `tools/DataDiff/`: `DataSnapshot`, `DiffReport`, `RefreshLog`, `Program`
- `TarkovHelper/Models/`: `TarkovTask`, `Map/QuestObjectiveLocation`, and the new
  `LoyaltySection`
- `TarkovHelper/Services/`: `QuestDbService`, `LocalizationService.Quest`,
  `LocalizationService.Map`
- `TarkovHelper/Services/Settings/`: `QuestListSettings`, `MapSettings`
- `TarkovHelper/Services/Map/`: `QuestObjectiveService`, and the new
  `MapObjectives` (which objectives count, and the order of the drawer)
- `TarkovHelper/Pages/`: `QuestListPage`, the new row builder `QuestListRows`, the
  new `QuestRowStyleSelector`, and `RenderPass` (its comment only)
- `TarkovHelper/Pages/Components/`: the new `SectionHeaderButton` and
  `FillFirstWrapPanel`
- `TarkovHelper/Pages/Map/`: `MapPage`, `MapQuestMarkerManager`, and the new
  `MapSectionFilter` (the state of the chips and the hint). The unused copies
  `QuestObjectiveViewModel`, `QuestGroupHeader` and `QuestDrawerTemplateSelector`
  in `ViewModels/` are deleted. The classes in use stay in `MapPage.xaml.cs`.
- `TarkovHelper.Tests/`: the tests in Test Strategy, `E2ETestHarness`,
  `E2EQuestData`, `DataFormatBaseline.v1.json`, `RenderPassStatusGuardTests` (no
  exemption for `MapPage`)
- `data/v1/`, `docs/database-schema.md`, `docs/database-update-mechanism.md`
- `feature-quest-unlock-sort.md`, `feature-quest-unlock-sort.ko.md` and
  `feature-kappa-collector-1-1.spec.md` (a `Superseded in part by` note each)

## Technical Decisions

- **D6: The wiki is the source of the section, and the JSON API is the
  check.** Deriving the section from the API's `globalVariable` requirements
  alone was rejected. Only quests that need a count of completed tasks carry
  that requirement: 167 of the 298 quests with a wiki level have one. The
  first quests of a group carry none, so the API cannot place every quest.
  The wiki names the section on each quest page, but people fill it in by
  hand, which is why R4 exists. The check is useful today. Of the 27
  variables, 26 map to one trader and one section. The last one exposes one
  quest page without the field (The Tarkov Butcher), whose variable belongs to
  LL2. The correction belongs on the wiki page, so the quest is in Other until
  then. Revisit when the API publishes the section as a field of its own.

- **TD1: A section header is a row of the flat list, not a WPF group.** Grouping
  through `CollectionViewSource` and `GroupStyle` was considered. It needs a
  separate virtualization setting. It keeps the collapsed state in generated
  containers that virtualization recycles. It also puts the quest rows one level
  deeper in the automation tree, where the end-to-end helpers do not look. Header
  rows keep the virtualization and `ScrollIntoView` that the list has today. The
  cost is a second row type that selection and the test helpers must skip. Revisit
  if a second list needs the same grouping.

- **TD2: The section is text in the database.** An integer from 1 to 5 was
  considered. It was rejected because 5 for main reads as a loyalty level. A later
  value would also look like a valid number to a released build.

- **TD3: The section filter runs before the markers and the drawer read the
  objectives.** Adding the section to `ApplyDrawerFilters` was considered. It would
  leave the markers unfiltered, or need the same rule in a second place.

- **TD4: A quest counts as compared only when its group can show a
  disagreement.** Counting every quest with a variable was considered. A build
  that reads the wrong id for the variables would then still report many compared
  quests. Each would be alone in its group, and R4 would pass without a
  comparison. The same holds for a wiki field that disappears, because every group
  would then agree on "no section". So a group counts when it holds two or more
  quests and at least one of them has a section.

- **TD5: The rows of the list take the width of the list, not the width of their
  content.** The rows had no limit before, so a long name in a narrow window
  pushed the status badge out of view. That defect is older than this change. A
  header row made it worse, because its counts stand at the right end. On a
  narrow list the counts of a header move to a second line.

- **TD6: The filter bar gives the search box the width that the other controls
  leave, and wraps them on a narrow window.** A wrapping panel alone would give
  the search box a fixed width at every window size.

- **TD7: A check mark in the drawer refreshes the map once.** Before, the click
  refreshed the markers through the progress event and then a second time by
  itself. The progress event now refreshes the drawer too, so the second refresh
  is gone. A refresh that follows a click still scrolls to the selected objective.

- **TD8: Progress events refresh at once, and only profile and data events go
  through the `RefreshCoalescer`.** Combining the progress events too was
  considered, because a burst of log events could rebuild the drawer many times.
  A log sync writes the quests of a profile in one batch and raises one event. It
  therefore causes one refresh, however many quests it holds. Verification has the
  time of one refresh. The dialog for quests in progress is different. It completes
  each prerequisite by itself, so each one causes a refresh. This was measured in a
  Debug build on Customs with the drawer open. 150 completions took 560 to 710 ms.
  With a refresh of the markers only, as before this change, they took 420 to 530
  ms. With one refresh at the end they took about 40 ms. Accepted: the pause is
  short, and it needs many completions in one dialog.

## Test Strategy

Unit and database tests run with `dotnet test TarkovHelper.Tests`. End-to-end
(E2E) tests need an interactive desktop.

- R1, R2: unit tests of the extractor for a level, an empty field, a missing
  field and an unexpected text. Pipeline tests for a quest that the API does not
  serve and for a trader without levels.
- R3: `DataFormatDriftTests`. `LegacySmokeE2ETests` starts the previous release
  on the new database. The `tools/DataDiff` report is read before the publish.
- R4: pipeline tests for a group that agrees, a group that disagrees, and a
  cache without the field, which must fail.
- R5: `QuestDbService` tests with the column, without it and with an unknown
  value. A page test asserts that the checkbox and the chips are hidden without
  the column, and that the map ignores a stored selection.
- R6 to R11: unit tests of the row builder for order, empty sections, collapsed
  sections and grouping off. A test asserts that the counts of all sections add
  up to the chips, with a faction quest in the data. A layout test covers the
  filter bar at width 600.
- R10 to R12: E2E tests for collapse, restart, and navigation to a quest in a
  collapsed section and to a quest that the filters hide. They also cover "Show
  in list", and a progress refresh that must not expand a section.
- R13, R14, R16, R18, R22: unit tests of the section filter and the counts. They
  include a quest without a position, a quest whose objectives are complete, and
  an objective on The Lab. A test covers the click that adds a section (R16).
- R15: a settings round trip, and an E2E restart.
- R17, R19: a unit test of the drawer order, and a test that every string has
  the three languages. The wording is compared with the game by hand.
- R20: read by hand in the review.
- R21: an E2E test completes an objective with the drawer open and reads the
  chip. A second one switches the markers off, changes the map and switches them
  on. A third one raises the player level with the Map tab open. A unit test
  covers a data update that adds the column.
- Speed: with all 465 quests and grouping on, the time of `ApplyFilters` is
  measured against grouping off. Scrolling is checked by hand.

The existing E2E tests that find a quest by its position in the list seed grouping
off. A header row would stand before it.

## Verification

The checks ran on 2026-12-27 with db_version 1.3.1. The deep review of this change
then changed the code, mostly in `MapPage`. The build, the tests outside the E2E
category and the E2E tests ran again after that. The other results below are from
before it, unless they say otherwise.

**Checked**

- **Build and tests.** `dotnet build TarkovHelper.sln` gives no warning. All 2255
  tests outside the E2E category pass, and 157 of them are new.
- **E2E.** The whole category passes: 57 passed, none failed, 8 of them new. One
  new test clicks an objective on Streets of Tarkov and on Ground Zero, and the
  map moves. The run skips the two tests of `LegacySmokeE2ETests`, which need a released
  build. R3 below has their result.
- **The tests themselves.** The code was broken on purpose in 108 ways, one at a
  time. A test failed each time. The new tests of the published
  data fail on db_version 1.3.0.
- **R1, R2.** The published database has 75 quests in LL1, 93 in LL2, 81 in LL3,
  49 in LL4, 113 main and 54 without a section. Of the 54, 51 are the quests of Ref
  (20), BTR Driver (17) and Lightkeeper (14). The other three are pages without the
  field: The Tarkov Butcher, Ease the Move and Scope the Clearing.
- **R3.** `DataFormatDriftTests` passes. The `tools/DataDiff` report against
  db_version 1.3.0 lists the section of every quest. It shows no added, removed or
  renamed quest, no changed field and no changed map position. A comparison of
  all rows finds other differences only in the update times and in the column
  list of `_schema_meta`. `LegacySmokeE2ETests` passes with the releases v2026.8.0
  and v2026.9.0 on the new database.
- **R4.** The build compared 167 quests in 26 groups. One more quest carries a
  variable that no other quest shares. One group disagrees: The Tarkov Butcher has
  no section, and the other quests of its group are in LL2 of Therapist.
- **The app on screen.** The grouped list was viewed in English and Korean, with a
  collapsed section and at window width 600. The drawer was viewed without a
  chip, with one and two chips, and with the hint of R16 in the three languages.
  The text of the hint changed after that. The layout test ran with the new text,
  but nobody has viewed it.
- **Speed.** The times are from a Debug build. `ApplyFilters` over all 465 quests
  takes about 9 ms with grouping on and about 6 ms with grouping off. With the
  layout of the new rows, the times are about 25 ms and 12 ms. One refresh of the
  markers and the drawer was measured on Streets of Tarkov with its 37 objectives.
  It takes about 7 ms, and 22 to 65 ms with layout. A profile switch causes two
  refreshes.

**Not checked**

- Nobody has compared the English and Japanese headers (R19) with the game. The
  product requirements list that as a risk. It belongs before the release.
- The Fence quests (R2) were compared with their conditions in the JSON API, and
  not with the game's screen. The risks in the product requirements have the
  result.
- Nobody has scrolled the grouped list by hand. A test scrolls the map drawer only.
- R12 from the Items tab and the Collector tab has no test with a collapsed
  section. Both tabs use the navigation code of the tested prerequisite link.
- No log sync of many quests ran with the Map tab open. The number of refreshes
  in TD8 comes from the code.

## Risks & Migration

- **Order.** The quest refresh publishes first. Then this change merges with the
  new database, and an app release follows. A released build ignores the column. A
  new build with an older database hides the new controls (R5).
- **Rollback.** A publish of the previous database hides the feature again. It also
  restores the previous `DataFormatBaseline.v1.json`, because
  `DataFormatDriftTests` fails on a column that disappears. The
  stored settings do no harm, because older builds do not read them.
- The rows of the list are rebuilt on each filter change, as today. Header rows add
  at most six.
- The drawer now refreshes on every progress change, which is more often than today.
  Accepted: one refresh is short, and a log sync causes one for the profile on
  screen (TD8). Live log events that arrive one by one cause one refresh each. So
  does each prerequisite that the dialog for quests in progress completes.
