# Change Proposal: Quest data refresh for game 1.3

> Superseded in part by `2026-12-27-data-refresh-console.requirements.md`:
> D9's choice to keep the console program out of the repository. The program
> is now part of the repository, and the menu commands that it replaces are
> gone.

## Summary

The published game database is db_version 1.1.0. It describes the quests of
game patch 1.1, and the game is now at 1.3.5.1. This change rebuilds the
database from the same two sources with the refresh pipeline of TarkovDBEditor,
and publishes it as 1.3.0. The quest set, the prerequisites, the minimum
levels, the faction limits and the Kappa set then match the game data again. A
trial run on 2026-12-26 showed that the pipeline loses four things today. They
are the prestige requirements, the icons of new items, the link between a map
position and its objective, and part of the quest locations. This change repairs
those four first. The data sources and the data format stay as they are.

## Problem

A player uses the app to plan quests for the game as it is today. The app shows
the quests of 2026-08-23, the day of the last publish
(`feature-quest-data-1-1-refresh.md`). The game has had patches since then, and
both sources of the data have followed them. A comparison on 2026-12-26 of the
published database with the two sources shows these differences.

- **Eleven quests are missing.** Both sources have them and the app lacks them.
  A player who has one of them cannot track it. The eleven quests are:
  - A Familiar Face...
  - Akimbo
  - Arena Business
  - Can't Drink Away Skill
  - Ease the Move
  - Invasive Therapy
  - Scope the Clearing
  - Secret Message
  - Sisyphus
  - Stimulating Demand
  - The Huntsman Path - Control
- **Thirty-four listed quests are gone from the game data.** The JSON API
  serves none of them. They stay in the list, in the counts and in the
  prerequisites of other quests.
  - 18 are the quests of the season KORD BREACH. The wiki now marks their pages
    as historical content.
  - 7 more have pages that the wiki marks as historical content:
    - Assessment - Part 1 to Part 3
    - Key to the Tower
    - Knock-Knock
    - Network Provider - Part 1 and Part 2
  - 7 are the Make Amends quests. Their wiki pages are still live.
  - 2 have a renamed wiki page and no game record. Getting Acquainted is now To
    the Light - Getting Acquainted, and Historical Perspectives is now
    Historical Prospects.
- **A removed quest locks a live one.** Information Source requires Knock-Knock
  in the published data. The game data has dropped that requirement. The app
  keeps Information Source behind a quest that the game data no longer has.
- **The Kappa set is wrong by two.** The app flags 13 quests for the Kappa
  container. The JSON API flags 11: Postman Pat - Part 1 and Part 2 lost the
  flag. The pipeline builds the prerequisites of Collector from the flags, so
  the app lists two quests too many for Collector.
- **Thirty-two quests of one faction show to both.** The game data now limits
  them to BEAR or to USEC, 16 each. Examples are Corporate Perks (BEAR) and The
  Secret to Productivity (USEC). The app holds no faction for them, so a player
  sees 16 quests that their character can never accept. The wiki states the
  same limit on 30 of the 32 pages.
- **Two more rules differ on quests that stay.** Consolation Prize has a
  minimum level of 46 in the game data and none in the app. Professional
  Fitness - Part 1 requires the new quest Arena Business.
- **Objectives are out of date.** The list of objectives differs in number,
  order or text on 138 of the quests. 156 items of the game are missing.

The data reaches a user through the data channel. The app reads
`data/v1/manifest.json` and downloads the database when the version token
differs, so a publish needs no app release. The database changes only when a
maintainer runs the refresh in TarkovDBEditor and publishes the result. That
last happened on 2026-08-23.

`RefreshDataService` builds the quests from two sources. json.tarkov.dev (the
JSON API) gives the game rules: levels, prerequisites, the Kappa flag and the
game ids. The Escape from Tarkov wiki gives the pages, the objective text and
the required items. A quest is imported only when it has a live wiki page and a
game record. One exception imports a page on the wiki's word alone: the page
carries the wiki's "must be playing in the seasonal mode" requirement line.
`feature-quest-data-1-1-refresh.md` records why each source alone is wrong.

A trial run of the pipeline on 2026-12-26, on a copy of the published database,
completed in one minute and passed every guard. It produced 465 quests: 488,
less the 34 removals, plus the 11 additions. It also showed four losses that no
guard reports.

- **The prestige requirement disappears.** New Beginning (Prestige 2), (Prestige
  3) and (Prestige 4) require prestige level 1, 2 and 3. The pipeline reads the
  level from a sentence on the wiki page, and the wiki has deleted that sentence.
  The app would then offer the three quests to every player.
- **New items get no icon.** The image server of the wiki now answers every
  automated request with a browser challenge (HTTP 403). All 156 downloads
  failed. The run still reported success.
- **Map positions move to the wrong objective.** The editor stores hand-entered
  map positions with an objective, and the refresh finds the objective again by
  its place in the list. When the wiki inserts or reorders a line, the position
  stays at the old place. The map would then show Pyramid Scheme, Chumming and
  Beneath The Streets objectives at the spot of another objective. The
  published database already holds a few such positions from the previous
  refresh.
- **A quest location is cut off.** The pipeline stops reading the location line
  of a wiki page at the first link with a display text. Escort and
  Slaughterhouse name several maps, and both would become quests for Customs
  only.

## Goals

- The quest list, the prerequisites and the minimum levels of the app match the
  game data of the build day. The faction limits, the prestige limits and the
  Kappa set match it too.
- A map position stays with the objective that it was entered for.
- A player keeps the recorded progress of every quest that stays.
- A reviewer sees every added, removed and changed quest before the publish.
- A later change can rebuild the database from the wiki pages of this build.

## Non-Goals

- The import rule, the choice between two game records of one page, and the
  guard thresholds stay as `feature-quest-data-1-1-refresh.md` built them.
- A general guard for silent losses belongs to issue 52 of this repository. This
  change adds a test for each of the four losses that it repairs.
- The data sources stay json.tarkov.dev and the wiki (D5).
- The data format stays 1. The publish keeps every column, so `data/index.json`
  keeps its value.
- A new field for each quest belongs to a later change that builds on this
  publish. One example is the trader loyalty level under which the game lists a
  task. R11 keeps the inputs for such a change.
- Objective check marks on a quest whose objective list changed stay as stored.
  The app stores them by position, as `feature-quest-data-1-1-refresh.md`
  records.
- Map markers and floor data stay as published. The refresh writes the quest,
  item, trader and hideout tables only.
- Icons that the repository already has stay as they are, also when a source
  has a newer picture. The one exception is the icon of an item that the run
  removes.
- New map positions for new or changed objectives are later editing work.

## Requirements

- R1: Every quest of the new database satisfies the import rule. It has a game
  record in the JSON API and a wiki page outside the excluded categories. The
  other case is a page that carries the wiki's seasonal requirement line.
- R2: The publish PR explains each quest that the `tools/DataDiff` report lists
  as added, removed or renamed. An explanation is one of these:
  - one of the 11 additions and 34 removals in Problem
  - the new spelling of Demonstration Model
  - a change in the sources after 2026-12-26 that the PR names
- R3: Every row of `Quests` in 1.1.0 keeps its key, unless the report lists it
  as removed. The new database has a row with the same `Id` and the same
  `NormalizedName`. The app files recorded progress under these two values.
- R4: The PR names every quest that stays and whose game id (`Quests.BsgId`)
  changed. Log sync matches a raid event to a quest by this id.
- R5: `KappaRequired` is set on exactly the quests that the JSON API flags.
  Collector requires every other flagged quest, and those quests only. On
  2026-12-26 that is 11 flagged quests and 10 prerequisites.
- R6: Items, traders and hideout data come from the same run as the quests
  (D1). Every item with a game id has an icon file in the repository. Every item
  that a quest or a hideout level requires has one too. The PR names each item
  without an icon. In the trial run, 13 of the 156 new items have no game id,
  and quests use three of those.
- R7: `data/v1/manifest.json` carries the version `1.3.0` and data format 1.
- R8: v2026.8.0 and v2026.9.0 are the released builds that read the data
  channel. Both load the new database and show the recorded progress of a quest
  that stays. A quest that is now limited to the other faction is the exception
  named in Risks. `TarkovHelper/Assets/tarkov_data.db` and
  `TarkovHelper/Assets/db_version.txt`, which v2026.7.0 reads, stay
  byte-identical. `LegacySmokeE2ETests` runs against both builds, and the PR
  gives the result.
- R9: The test suite passes with the new database in `data/v1/`. A test that
  pins a fact of the 1.1 publish then states the fact of this publish, or a
  rule that holds for every publish. Such facts are the counts of quests,
  prerequisites, Kappa quests and Collector prerequisites. Others are a
  seasonal quest that the wiki alone supplies, a quest without a game id, and a
  quest with a decode count. The icon test allows an item without a game id. A
  new test pins the three rows of R12.
- R10: `tools/DataDiff` also reports what the 1.1 report could not show. It
  lists the old and the new value of each changed location, prestige level,
  faction, decode count, name and game id. It lists the changed required items
  of each quest. It lists each map position that moved, stayed on a new text,
  is on another map or was lost. The publish PR gives the findings of the report
  between the 1.1.0 database and the candidate.
- R11: The build starts from empty caches, so every input has the date of the
  build. One archive outside the build output of the editor keeps these inputs.
  They are the wiki page cache, the task and item caches, and the raw responses
  of the JSON API. The publish PR states the SHA-256 digest of the archive.
- R12: `Quests.RequiredPrestigeLevel` equals the prestige level that the JSON
  API requires for the quest. On 2026-12-26 that is level 1, 2 and 3 for New
  Beginning (Prestige 2), (Prestige 3) and (Prestige 4), and none for the rest.
- R13: `Quests.Faction` names a side on exactly the quests that the JSON API
  limits to that side. The five pages that hold a record for each side stay
  without a faction, as `feature-quest-data-1-1-refresh.md` decided.
- R14: A map position (`QuestObjectives.LocationPoints` and `OptionalPoints`)
  follows the text of its objective inside the quest (D8). The PR lists every
  position that moved, stayed on a new text or was dropped, with a verdict for
  each. A person checks a part of the verdicts on a drawn map before the
  publish (D14).
- R15: `Quests.Location` holds every map that the location line of the wiki
  page links. It holds `Any` when the line is empty, as it does today. The PR
  lists every quest whose location changed.
- R16: No column that the run writes holds a path of the build machine. The
  published database holds one in `Items.IconUrl` of the BEAR Dogtag and the
  USEC Dogtag. The new database holds no value there, and the app uses the icon
  file that it ships.

## Decisions

- **D1: One run refreshes items, traders and hideout together with the
  quests.** A run that writes only the quests was rejected.
  `RefreshDataService.RefreshDataAsync` writes items and quests in one
  transaction, and the required items of a quest name item rows. A path for
  quests alone would be a second way to write quest data. The cost is a larger
  report to review. Revisit if the item part of the report hides the quest
  part.
- **D2: The import rule decides the removals, and no list of exceptions is
  added.** The 18 KORD BREACH quests leave. The wiki now marks their pages as
  historical content, and the JSON API never carried them. An exception that
  keeps them for players with recorded progress in that season was rejected.
  The list would show quests that no player can accept. The recorded progress
  stays in the user's data, because the app deletes recorded progress only when
  the user resets it. The seasonal exception itself stays in the pipeline, so
  the pages of a new season come in when they carry the seasonal line. Revisit
  if a season's quests return to the game.
- **D3: The Make Amends quests and the two quests with a renamed page leave
  under the same rule.** The nine pages are live on the wiki, and the JSON API
  has no record of them. An import on the wiki's word was rejected. Each source
  alone still lists quests that the game removed, which is why the 1.1 refresh
  requires both. A quest without a game record also has no game id, so log sync
  cannot complete it. The same rule keeps out other live wiki pages. They are
  the 11 To the Light quests, Cut Down to the Root, New Beginning (Prestige 5)
  and (Prestige 6), and the Arena quests. The build repeats the check: a quest
  that the JSON API serves again by then stays. A quest that returns later on
  the same wiki page gets the same row key, and its recorded progress shows
  again. The two quests with a renamed page would return under a new key,
  without their progress.

  Three Make Amends quests were the only quests with a decode count, so the DSP
  selector in the profile drawer now changes nothing. The app hides the selector
  while no loaded quest has a decode count. It shows the selector again when a
  publish brings such a quest back. The stored value stays.
- **D4: The version token is `1.3.0`.** `1.2.0`, the next number, was rejected.
  The token `1.1.0` names the game patch that its data describes, and a reader
  expects the same of the next token. `DatabaseUpdateService` compares tokens
  for equality only, so the number has no order for the app.
- **D5: json.tarkov.dev and the wiki stay the two sources.** Two newer sources
  were checked on 2026-12-26. One is the TarkovLab GraphQL API, which builds
  501 quests from the game files. The other is the `tarkov-quest-data` dataset,
  which adds readings of the game screen to the same two sources. Both were
  rejected because their data stops in August 2026 (2026-08-02 and 2026-08-26).
  The task file of json.tarkov.dev was built on the day of the check. Revisit
  when a source that reads the game files publishes the data of the current
  patch and continues to do so.
- **D6: The prestige requirement comes from the JSON API.** The task record
  names the prestige it requires, and the same file gives the level of that
  prestige. A new wording for the wiki parser was rejected, because the page no
  longer states the level at all. A level taken from the page title was rejected,
  because the title gives the next prestige and not the required one. The wiki
  parser stays for a seasonal page without a game record, as it does for the
  other game rules. A fetch of the task file in which a required prestige has no
  level fails and keeps the previous task file. A missing level therefore never
  reaches the database.
- **D7: The icon of an item with a game record comes from tarkov.dev.** The
  item file of json.tarkov.dev, which the refresh already reads, links a
  picture of each item. Its grid picture has the format and the pixel size of
  the icons that the wiki served before. Ways around the browser challenge of
  the wiki were rejected, because the challenge says that the site does not
  want automated downloads. The run downloads a picture only for an item
  without an icon file. A run in which an item with a game record gets no icon
  fails before it writes the database.

  `Items.IconUrl` gets the same tarkov.dev link. The hideout page of the
  released builds loads its icons from this column, and 317 hideout
  requirements point to the blocked wiki server today. An item without a game
  record keeps the wiki link, and the run reports it as an item without an
  icon. Quests use three such items, and the task file of the JSON API links
  pictures of them. Those three files are added by hand in the publish commit.
  The picture link of one item with a game record, the Scourge version of the FN
  P90, answers 404. Its file is the picture of the same weapon as a preset, also
  added by hand. The guard stops a run on a dead link, and also when the answer
  is not a picture. The message names the file to add. When more than ten files
  are missing, the message names ten and the run log lists all of them.
- **D8: A map position follows the text of its objective.** The refresh
  compares the old and the new objectives of one quest, and applies these rules
  in order.
  - An objective with the same text takes the position with it, also when its
    place in the list changed. The comparison ignores case and extra spaces.
  - A text that occurs more than once in either list identifies no single
    objective. Such an objective keeps its position only when the text at its
    place is the same.
  - A place that several old objectives share identifies none of them. Only
    their text can keep such a position.
  - An objective with new text keeps the position of its place, unless another
    objective took that position by its text.
  - A position is dropped when the map of the objective changed. The map is the
    `MapName` of the objective, or the `Location` of the quest when that is
    empty. Two names of one map, such as Lab and The Lab, count as one map. All
    remaining positions are dropped.

  On the trial data, 347 of 440 positions stay and 17 move with their text.
  Another 58 stay on an objective with new wording, and 18 are dropped. A person
  reads the last three groups, because a new wording can also be a new task.
  That person clears a wrong position or enters a dropped one again in the build
  database. The same reading covers the wrong positions that the published
  database already holds (D13).

  A rule that measures how similar two texts are was rejected: it needs a
  limit, and a wrong limit fails silently. A missing position is better than a
  wrong one, because the player follows the marker. The key and the content
  hash of an objective stay as they are.
- **D9: A temporary console program runs the refresh steps.** It calls the
  services behind the menu commands of TarkovDBEditor in the order of the
  runbook in `feature-quest-data-1-1-refresh.spec.md`. The trial run used it. It
  stays out of the repository. A permanent command was rejected here, because it
  would copy the steps that the menu handlers hold today. Revisit when a refresh
  runs on a schedule.
- **D10: An empty location line on the wiki means Any.** The wiki emptied the
  line of five quests that stay. The published data names these maps for them:
  - Our Own Land: Lighthouse
  - Stick to It: Lighthouse and Icebreaker
  - The Huntsman Path - Liberation: The Lab and Reserve
  - The Huntsman Path - Outcasts: Lighthouse and Icebreaker
  - The Survivalist Path - Unprotected but Dangerous: Woods

  A fallback to the map in the JSON API was rejected. The JSON API names a map
  for two of the five quests, Our Own Land and The Huntsman Path - Outcasts. The
  fallback would repair only those two, and it would add a second source for one
  field. The map filter hides quests with the location Any, and issue 59 of this
  repository covers that defect.
- **D11: Item categories are published as the wiki names them.** The wiki
  renamed Ammo boxes to Ammo packs, moved 33 items from Valuables to Tarko
  figurines, and renamed BattlePass documents. The app gets the first two new
  names in its category groups and keeps the old ones. BattlePass documents
  never had a group. The app also did not know the category Currency, which now
  belongs to the group Money. A test fails for each published category without a
  group, unless the test names it as left out on purpose. A table of old names
  in the pipeline was rejected, because it would grow with each change of the
  wiki. A released build shows Tarko figurines as its own group in the item
  filter until its next update.
- **D12: The review tool grows with this change.** The report of
  `tools/DataDiff` gives counts for some fields and nothing for required items.
  On the trial data, 33 staying quests have other required items than before. A
  reviewer cannot see them in the report. A separate script was rejected,
  because the next refresh needs the same view.
- **D13: A wrong position is corrected from the zone in the game data.** The
  task file of json.tarkov.dev gives most objectives a zone in game coordinates.
  The reading compared each position with the zone of the objective with the
  same text. It found 93 positions away from their zone, far more than the few
  that the previous refresh had moved. Most of them belong to objectives
  without a map name and hold coordinates of an earlier map scale. The marker
  of the fishing table in Wet Job - Part 2 stood more than 300 m from the table.
  Two of the 93 hold the coordinates of another map. Capturing Outposts showed
  the Scav base of Customs on Shoreline, and Vitamins showed a point of
  Shoreline on Factory.
  - Each of the 93 positions gets the point or the area of its zone. Black Swan
    also gets points for the other two heat exchangers.
  - Six objectives get back a point that the refresh dropped or never had:
    - the two first ATM groups of Pyramid Scheme
    - the two places of Glory to CPSU
    - the other two roofs of Reconnaissance
    - the flare of Trouble in the Big City
  - 15 positions without a zone are cleared, because their objective is now
    another task or their point is off the place.
  - Four positions stay against the zone. The wiki guide confirms the published
    points of Small Business - Part 3. The zone of Offensive Reconnaissance has
    no real coordinates. The text of The Key to Success has its zone under other
    words.

  Two other ways were rejected. To clear all 93 positions would remove markers
  whose right place is known. To leave them would keep markers that send the
  player to a wrong place. The zones are not a new source of the pipeline: this
  is one correction by hand, and a later refresh carries the positions by D8.
- **D14: A person checks a part of the verdicts, not all of them.** R14 first
  asked a person for the verdict on every changed position. The build changed
  172 positions. Each verdict comes from a comparison with the zone in the game
  data or, without a zone, from the text of the objective. The maintainer then
  looked at 27 of the 172 on a drawn map. All 27 were right, and the maintainer
  accepted the other 145 without a look. To look at all 172 was rejected: a
  wrong position moves one marker, and a data publish alone can correct it.

## Risks

- **The numbers in Problem are one measurement, and the sources move.** The
  build can show other additions and removals. R2 makes the PR explain each
  one.
- **The removals are close to the limits of two guards.** 34 of 488 rows is
  7.0 percent. `RefreshGuards.MaxLostRowKeys` stops the run above 10 percent,
  which is 49 rows. 15 of the 34 rows have a game id, which is 3.2 percent of
  the 469 rows with one. `RefreshGuards.MaxLostMatches` stops the run above 5
  percent, which is 24 rows. If the sources remove 9 more such quests before
  the build, the run stops, and the limit needs a decision of its own. A stop
  changes no file, so the risk is to the schedule.
- **Make Amends can still exist in the game.** The wiki keeps its pages live.
  If the JSON API is wrong, seven quests that a player can do are absent until
  the next refresh. D3 accepts this, and the recorded progress is kept.
- **A check mark can land on another objective.** The app stores a check mark
  by the place of its objective in the list. On 138 quests the list differs, so
  a player who checked single objectives there can see a mark on the wrong
  line. The map hides the marker of a checked objective, so a wrong mark can
  also hide a marker. The completion of the quest is not affected.
- **A renamed or removed item loses its inventory count.** The app stores the
  count under the name of the item. The trial run renamed 14 items, for example
  Documents case to Document case, and removed the Ded Moroz figurine. One
  renamed item, the Glorious E mask, is an item of the Collector quest. The PR
  lists every such name.
- **A player with a faction setting sees fewer quests.** The 32 quests get a
  faction, and the app marks the quests of the other side as unavailable. A
  recorded completion on such a quest is kept. The list then shows it only
  under the Unavailable status filter.
- **A new item has no icon in a released build until the next app release.**
  Icons ship in the release package. An app release after the publish is a
  decision of the maintainer.
- **Log sync recognises one game record for each quest.** The JSON API has a
  second record for eight published quests. The resolver keeps one record by its
  fixed order of evidence, and the report names each page. Events of the other
  record leave the quest as it is. The eight quests are:
  - Drip-Out - Part 1 and Part 2
  - Textile - Part 1 and Part 2
  - Battery Change
  - The Price of Independence
  - The Huntsman Path - Administrator
  - The Tarkov Shooter - Part 5
- **The smoke test of released builds does not work today.**
  `LegacySmokeE2ETests` was written for v2026.7.0. On 2026-12-26 it failed on
  v2026.8.0 and v2026.9.0. On v2026.9.0 it also failed with the published
  database, so the cause is the test. It looks for lists that those builds name
  differently. This change repairs the test. If it cannot drive a build, a
  person checks that build by hand.
- **A bad publish needs a new version token.** The app compares tokens for
  equality only, and a changed database under an old token reaches nobody who
  has that token. A correction or a return to the 1.1 data gets a new token
  such as `1.3.1`. The repairs and the new database are separate commits, so
  the data can be reverted alone. The pinned facts of the tests are in the data
  commit and revert with it.
