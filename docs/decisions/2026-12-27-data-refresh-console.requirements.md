# Product Requirements: Data refresh console

Technical Design: [Data refresh console](2026-12-27-data-refresh-console.design.md)

## Summary

A maintainer rebuilds the game database with the data code of TarkovDBEditor.
The refresh for game 1.3 used that code and none of the editor's windows. A
console program outside the repository called the services behind the menu
commands. This change moves the code from collection to publish into a library
that needs no window framework, and adds the console program to the repository.
It then removes the menu commands and the one window that the console program
replaces. The map windows, the quest windows and the table windows of the editor
stay. The app and the published data do not change.

## Problem

The reader of this section is the maintainer who runs a data refresh.

A refresh has five steps. The first collects the game data and the wiki pages.
The second builds the quests and items, and the third builds the hideout data.
The fourth compares the result with the repository, and the fifth publishes it.
Each step is a service call. Until now a menu command
of TarkovDBEditor made each call, and `docs/database-update-mechanism.md` lists
the menu commands as the runbook.

The refresh for game 1.3 (`2026-12-26-quest-data-refresh-1-3.md`) did not use
the menus. It showed these problems.

- **The program that ran the refresh is not in the repository.** A console
  program called the services in the order of the runbook. The version token
  `1.3.0` is a constant in its source. Decision D9 of that proposal kept the
  program out of the repository. Its reason was that a permanent command would
  copy the steps that the menu handlers hold. The next refresh has no program
  to run and no menu path that was used the last time.
- **The runbook and the messages name commands that the run did not use.** A
  guard that stops a step tells the maintainer to run `Debug > Cache Tarkov Dev
  Data`. A maintainer at a console must translate that name into a step.
- **The pipeline is inside a window application.** TarkovDBEditor is a WPF and
  Windows Forms program. Each program that calls the pipeline, the tests
  included, must build with both window frameworks. The pipeline itself uses a
  window framework in one function, which cuts a picture in two.
- **The publish needed two corrections by hand.** It copied the icon of the Ded
  Moroz figurine back into the repository, although the run had removed that
  item. It also wrote `data/index.json` again with other line endings, although
  the content was the same. The maintainer undid both before the commit.
- **Two menu commands have no use in a refresh.** `Export Wiki Item Categories`
  writes files that no step reads. `Backfill external IDs from snapshot` was a
  repair for the 1.1 refresh. All 465 quests of the published database have a
  game id now, so the repair has nothing to do.

The work directory of a refresh is today the build output of the editor. The
database, the caches and the icons are there because the menu commands write
next to the executable. The publish window reads the same folder.

## Goals

- A maintainer runs a refresh from collection to publish with commands that the
  repository holds.
- Each step of the refresh has one caller.
- A program can use the pipeline without a window framework.
- A publish by command leaves no file that the maintainer must restore by hand.
- The runbook and the messages of the pipeline name commands that exist.

## Non-Goals

- The map windows stay: Map Editor, Map Preview, Map Transfer, Floor Setup and
  Screenshot Watcher Settings. `Data > Merge Map Markers` stays too. A later
  change decides on them, after it is decided how the map data is updated.
- The Quest Objective Editor stays, and this change adds no tool for map
  positions (PD3).
- The windows for tables and rows and the Quest Requirements Validator stay
  (PD2). The approval columns that the validator writes stay too.
- The rules of the pipeline do not change: the two sources, the import rule,
  the guards and the data format.
- A refresh does not run on a schedule. A person starts each step and reads the
  report before the publish.
- This change publishes no data and changes nothing in the TarkovHelper app.

## Requirements

The picture shows a refresh by command. Each arrow has the name of the step
that moves the data. A dotted arrow is a read without a write. The red arrow is
the only write to the repository. The arrow with the label `MISSING ICONS` is
a download in `refresh` and in `hideout`. Each of the two steps gets the icons
that the work directory does not have yet.

![A data refresh by command](images/2026-12-27-data-refresh-console.refresh-flow.svg)

- R1: The repository holds a console program with the steps `prepare`, `fetch`,
  `refresh`, `hideout`, `compare` and `publish`. One command line names a work
  directory and one or more steps. The program runs the steps in the order
  given.
- R2: `fetch`, `refresh`, `hideout`, `compare` and `publish` call the same
  service operations as the menu commands that they replace. The table below
  R16 names the step for each command.
- R3: `prepare` puts the published database of the live data channel into the
  work directory. It also copies the item icons and the hideout icons
  that the repository holds. It stops without a write when the work directory
  already has a database. An interrupted `prepare` leaves no database, so the
  maintainer can run it again. It also records which published database the work
  directory starts from.
- R4: A command line with an unknown step, a missing argument or a wrong value of an
  option runs no step. The same holds for a work directory or a repository with a
  semicolon in its path. A run stops at the first step that fails. The program then
  ends with a failure code and shows the full message of the failure. `refresh`,
  `hideout`, `compare` and `publish` fail when the work directory has no database,
  and the message names `prepare`. `refresh` fails in the same way when the database
  has no quests.
- R5: `compare` writes nothing. It prints what the publish window showed. That
  is the change of the database, the published version token, each reason for a
  repair, and the counts of each file group. A repair is one of the manifest or
  of the index. `compare` also prints the name of each file that a publish would
  add or update.
- R6: `publish` writes the files that the publish window wrote for the same
  work directory and repository. R7 and R8 are the two exceptions. It writes
  nothing when `compare` finds no change. When the database changed, `publish`
  needs the version token on the command line. When the database did not change,
  a token on the command line must be the published token. When, in addition,
  the published manifest does not match the published database, `publish` needs
  that token. In each other case it stops before the first write. It also stops
  before the first write when the published database is no longer the one that
  the work directory started from (PD9). A work directory without a record of
  its start database is refused too. After a successful publish, the published
  database becomes the start of that work directory, so it can publish again.
- R7: A publish adds or updates an item icon only when the database that it
  publishes has an item for the file. `compare` and `publish` name each icon
  file that they leave out for this reason.
- R8: A publish leaves `data/index.json` as it is, byte for byte, when the
  comparison finds no reason to repair it.
- R9: The editor no longer has the eight menu commands that the table below
  R16 marks as removed. The window of `Publish DB Update` goes with its
  command.
- R10: Each other menu command and window of the editor works as before. One
  exception is the dialog of `Table > Add Column`. It fails to open today, and
  it opens after this change.
- R11: The editor opens the database that its command line names. Without that
  argument it opens the database in its build output, as it does today. It
  stops with a message when the named file does not exist, or when SQLite cannot
  open it as a database. It also stops with a message when the path contains a
  semicolon, and when the argument is empty.
- R12: No message of the pipeline, the console program or the editor names a
  menu command of R9. A message that named one names the step of the console
  program.
- R13: The library that holds the pipeline and the console program refer to
  neither WPF nor Windows Forms.
- R14: For the same caches and the same start database, `refresh` and `hideout`
  write the rows that the menu commands wrote before this change. One
  exception is the icon of a faction dogtag: the refresh no longer cuts it out
  of a picture of two tags. The refresh names each missing icon file, as it
  does today.
- R15: `docs/database-update-mechanism.md` gives the whole procedure of a
  refresh as command lines. The guidance files for agents name the new
  projects and hold the rules of the pipeline next to its code.
- R16: The solution holds the library and the console program, so the CI build
  and the CI tests cover them.

The table lists every menu command of the editor and what this change does
with it.

| Menu | Command | After this change |
|---|---|---|
| File | New Database, Open Database, Exit | stays |
| Table | New Table, Delete Table, Add Column | stays |
| Data | Add Row, Delete Row, Refresh | stays |
| Data | Merge Map Markers | stays |
| Debug | Export Wiki Item Categories | removed, no step (PD4) |
| Debug | Export Wiki Quests | removed, step `fetch` |
| Debug | Cache Tarkov Dev Data | removed, step `fetch` |
| Debug | Fetch Wiki Data | removed, step `refresh` |
| Debug | Refresh Data (from Cache) | removed, no step (PD4) |
| Debug | Refresh Hideout Data | removed, step `hideout` |
| Debug | Backfill external IDs from snapshot | removed, no step (PD4) |
| Debug | Map Editor | stays |
| Debug | Floor Setup, Screenshot Watcher Settings | stays |
| Tools | Quest Requirements Validator | stays |
| Tools | Quest Objective Editor | stays |
| Tools | Map Preview, Map Transfer | stays |
| Tools | Publish DB Update | removed, steps `compare` and `publish` |

## Product Decisions

- **PD1: The console program is part of the repository.** This reverses D9 of
  `2026-12-26-quest-data-refresh-1-3.md`. D9 rejected a permanent command
  because it would copy the steps of the menu handlers. This change removes
  those handlers, so each step has one caller again. To keep the menus and
  leave the program outside was rejected. The 1.3 refresh showed that the
  menus are the path that a maintainer does not use.
- **PD2: A menu command or a window goes only when the console program
  replaces it.** The windows for tables and rows and the Quest Requirements
  Validator stay, because the console program does not do their work. A common
  SQLite tool can replace the first. The second records approvals on 1,101 of
  2,209 rows of the published database, and the app does not read them. To
  remove both now was rejected: the question of what the editor keeps belongs
  to the decision on the map windows. Revisit with that decision.
- **PD3: This change adds no tool for map positions.** The 1.3 refresh
  corrected the positions of quest objectives with scripts and a generated
  review page, outside the repository. The Quest Objective Editor stays the
  tool of the repository for that work. A position tool in this change was
  rejected. It needs a design for the review page and for the format of a
  correction. It also reads the same map data as the map windows. Revisit
  with the decision on the map windows.
- **PD4: The four menu commands without a step get no step.**
  - `Export Wiki Item Categories` goes, with the code that only it calls.
  - `Backfill external IDs from snapshot` goes, with its service. The refresh
    still refuses a database without game ids. Its message then tells the
    maintainer to start from the published database.
  - `Refresh Data (from Cache)` gets no command. `refresh` with full caches
    completes in about one minute. The operation behind the command stays,
    because the tests of the pipeline run it.
  - `Merge Map Markers` stays in the editor, because it writes map data.

  A step for each of the four was rejected. Two have no use, one is a second
  way to write the quests, and one belongs to the map windows.
- **PD5: This change repairs the two side effects of the publish.** To leave
  them for a later change was rejected. The first refresh by command would
  then need the same two corrections by hand.
- **PD6: The maintainer gives the version token of a changed database.** The
  publish window proposed the next number and let the maintainer change it.
  The token names the game patch of its data (D4 of
  `2026-12-26-quest-data-refresh-1-3.md`), so the next number is often wrong.
  A default token was rejected for that reason. A publish that leaves the
  database as it is keeps the published token, as it does today. A different
  token on the command line then stops the publish. It can mean that an earlier
  publish stopped halfway, and to ignore it would hide that.
- **PD7: A step prepares the work directory.** The runbook told the maintainer
  to copy the published database and the icons by hand. A run without the
  icon copy downloads a picture for every item. The publish can then copy
  those pictures over the icons of the repository. A list of copy commands in
  the runbook was rejected, because a missed copy fails without a message.
- **PD8: The editor takes the database as an argument.** The menu commands
  wrote the database in the build output of the editor. The windows of the
  editor therefore opened the right file without a step. The candidate is now
  in the work directory. A hint in the runbook to use `File > Open Database`
  was rejected as the only link. The editor would start on another database,
  and an edit there reaches no publish.
- **PD9: `publish` refuses a work directory whose start database is no longer
  the published database.** Another work directory or a merged pull request can
  change the published database after `prepare`. A publish replaces the whole
  file, so it would undo those changes without a message. The maintainer starts
  again from a new work directory. Two other ways were rejected. To publish
  without a check loses the changes, and to print a warning and publish anyway
  loses them too.

## Risks

- **The publish has no confirm dialog.** The window asked before it wrote.
  `publish` writes when the maintainer names the step. It writes only to the
  work tree of the repository, and git shows and reverts each file. `compare`
  shows the same list before.
- **A faction dogtag icon is no longer made from the wiki picture.** The
  repository ships both icon files, and `prepare` copies them. The cut worked
  only on a picture that the wiki no longer serves to a program. A missing
  file is named in the report of the run.
- **The editor starts on its own database when the argument is missing.** A
  maintainer can then edit a database that is not the candidate. The runbook
  gives the command line, and the title of the window shows the open file.
- **A maintainer who knows the menus must learn the steps.** The runbook maps
  each old command to its step.
- **Open work on the pipeline must move with the files.** The technical cause
  and the order are in Risks & Migration of the Technical Design.
