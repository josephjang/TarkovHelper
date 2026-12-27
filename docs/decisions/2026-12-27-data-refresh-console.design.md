# Technical Design: Data refresh console

Product Requirements: [Data refresh console](2026-12-27-data-refresh-console.requirements.md)

## Summary

Fifteen service files of TarkovDBEditor hold the pipeline from collection to
publish. They move, without a changed line, into a new class library,
`TarkovDataPipeline`, that targets `net8.0`. A new console project,
`tools/DataRefresh`, calls the library. The editor and the tests refer to the
library. The editor loses the handlers of eight menu commands and the publish
window. The only use of WPF in the pipeline, a function that cuts a picture,
goes. The publish service gets two repairs: a rule for item icons and a
condition on the write of the channel index.

## Non-Goals

- The moved files keep their namespaces (TD2).
- The content of the moved files gets no other cleanup. `RefreshDataService`
  stays one file of 5,619 lines.
- `DatabaseService` and the other services of the editor stay as they are. The
  windows that stay still use the singleton.
- The editor windows get no automated UI test. The repository has no harness
  that drives the editor.
- The console program uses no library for its arguments (TD8).

## Context

Verified at commit `e9eed9e` of the default branch. The analysis used no
uncommitted change.

**Projects.** The solution has TarkovHelper (the app), TarkovDBEditor (a WPF
and Windows Forms program), TarkovHelper.Tests and `tools/DataDiff` (a console
program for `net8.0`). The test project refers to the editor project. 22 test
files use the namespace `TarkovDBEditor.Services`, and one test file,
`EditorMapFilterTests`, uses two view models of the editor.

**The pipeline files.** 16 of the 27 files in `TarkovDBEditor/Services` form
the pipeline. They have 17,744 lines.

| Part | Files |
|---|---|
| Sources | `TarkovDevJsonClient`, `TarkovDevDataService`, `MediaWikiExportClient`, `TarkovWikiDataService`, `WikiCacheService`, `WikiQuestService` |
| Identity | `QuestIdentityResolver`, `WikiQuestIdentity`, `QuestNormalizedName`, `BsgIdBackfillService` |
| Build | `RefreshDataService`, `HideoutDataService`, `ObjectivePositionCarryOver`, `QuestLoyaltySections` |
| Publish | `PublishConstraints`, `DataPublishService` |

None of them uses `DatabaseService.Instance`. Each service that reads or writes
files takes a base path in its constructor, and falls back to the base
directory of the process. The other 11 service files serve the map windows and
the table windows, and 4 of them use the singleton.

**What the pipeline needs from outside its files.**

- Two model files: `ColumnSchema` and `ColumnType` (`TableSchema.cs`) for the
  schema records that the refresh writes, and `MapConfig.NormalizeMapName`
  (`MapConfig.cs`) for the carry-over of map positions. Neither file uses a
  window framework.
- One data file: `Resources/Data/quest-match-overrides.json`.
  `QuestIdentityResolver` reads it from the base directory of the process. A
  copy rule of the editor project puts it there.
- WPF in one function: `RefreshDataService.CreateDogtagFactionIcons` cuts the
  wiki picture of two dogtags into one icon for each faction, with the WPF
  imaging classes. The function leaves a picture of one tag alone, and it
  skips a faction whose icon file exists. `TarkovHelper/Assets/icons` holds
  both files, `dogtag-bear.png` and `dogtag-usec.png`.

**The menu handlers.** `MainWindow.xaml.cs` holds one handler for each command.
A handler builds the services on the base directory of the process, calls them,
and shows the result in a message box. The eight handlers of R9 have about 690
lines. `DataPublishWindow` has 650 lines. It is the only caller of the
`DataPublishService` constructor without parameters. That constructor takes the
build output of the editor as the source, and finds the repository four folders
above it.

**The publish.** `DataPublishService.CompareAsync` reads everything below one
source path: `tarkov_data.db`, `wiki_data/icons`, `icons/hideout`,
`Resources/Maps`, `Resources/Icons` and `Resources/Data/map_configs.json`. The
three `Resources` folders exist in the build output because the editor project
copies its tracked files there. Today those files equal the files in
`TarkovHelper/Assets/DB`: 11 map drawings, 9 marker icons and the map
configuration.

`ComparisonResult` holds the rule for the version token.
`ResolvePublishVersion` uses the requested token only when the database
changed, or when the endpoint has no token to keep.

**The two side effects.** Both causes are confirmed in the code.

- `CompareFilesAsync` lists each source file that the target folder lacks as
  an added file. The source of the item icons is `wiki_data/icons`, which the
  runbook fills from `TarkovHelper/Assets/icons` before the run. The refresh
  removes the row of an item and leaves its icon file. When the maintainer
  deletes the icon in the repository, the publish adds it again.
- `PublishEndpointDocumentsAsync` calls `WriteIndexAsync` on every publish.
  On Windows the method writes the line ends of the JSON serializer, a
  carriage return and a line feed, and then one single line feed. A checkout
  with `core.autocrlf` set has a carriage return on every line of
  `data/index.json`, and the repository has no `.gitattributes` file. After
  the write, `git status` lists the file as modified and `git diff` shows no
  line. A test on 2026-12-27 repeated this with the bytes that the method
  writes. `CheckIndexAsync` already compares the parsed fields and not the
  bytes.

**The repository today.** `TarkovHelper/Assets/icons` holds 4,489 item icons.
The name of each is the `Items.Id` of a row in the published database, plus
`.png`. The folder `hideout` below it holds 26 icons.

**Messages and tests that name a menu.** The pipeline names a menu command in
12 messages, in `RefreshDataService`, `HideoutDataService` and
`TarkovDevDataService`. One of them gives the name without its menu. Two
messages of `DataPublishService` tell the maintainer to build the database in
TarkovDBEditor. Two messages of `MainWindow` name `Debug > Refresh
Data...`. `RefreshGuardTests` and `TarkovDevCacheShapeTests` assert a menu name
in four places.

## Design

### Projects

Today `TarkovDBEditor` holds the windows, the menu handlers and the pipeline.
`TarkovHelper.Tests` refers to it. The console program of the 1.3 refresh
referred to it too, from outside the repository.

The picture shows the projects after this change. An arrow points from a
project to a project that it refers to.

![Project references after the change](images/2026-12-27-data-refresh-console.projects.svg)

`TarkovDataPipeline` holds the pipeline. It refers to `Microsoft.Data.Sqlite`
and to nothing else. Its target framework has no window framework, which gives
R13 at build time. It makes its internals visible to the test project, as the
editor project does today.

`tools/DataRefresh` is the console program of R1. It sits next to
`tools/DataDiff`, in the same solution folder. Both new projects are in
`TarkovHelper.sln` (R16).

The editor refers to the library for the two model files. The test project
refers to the library, to the console project and, for `EditorMapFilterTests`,
still to the editor.

### What moves

- 15 of the 16 pipeline files move to `TarkovDataPipeline/Services`.
  `BsgIdBackfillService` does not move. It goes (TD11).
- `TableSchema.cs` and `MapConfig.cs` move to `TarkovDataPipeline/Models`.
- `quest-match-overrides.json` moves to `TarkovDataPipeline/Resources/Data`.
  The library copies it to its output, and the copy reaches the output of each
  program that refers to the library. `QuestIdentityResolver` then finds it at
  the path that it reads today.

The move is one commit that changes no line of a moved file (TD4). The
namespaces stay `TarkovDBEditor.Services` and `TarkovDBEditor.Models` (TD2), so
no C# file that uses the moved code changes in that commit. This is the main
evidence for R14.

The function that cuts the dogtag picture goes in the commit before the move,
with its three `using` lines for WPF. The library has no window framework, so a
move before that commit would not build. `QuestIdentityResolverTests` reads the
overrides file by its path in the repository, and that path changes in the
commit of the move.

Two XAML files change in the commit of the move. `CreateTableDialog.xaml` and
`AddColumnDialog.xaml` find `ColumnType` by its namespace, and XAML looks only in
the assembly of the editor. Without the name of the library, the build passes and
the dialog fails when it opens. Both files get `;assembly=TarkovDataPipeline`.

`AddColumnDialog` fails today for another reason: it defines a resource below the
place that uses it. A commit of its own moves the resource up, because the check
of R10 opens this dialog.

### The console program

```
dotnet run --project tools/DataRefresh -- <work-dir> <step> [<step> ...]
           [--version <token>] [--repo <path>]
```

| Step | Operation | Replaces |
|---|---|---|
| `prepare` | new, see below | the copies by hand of the runbook |
| `fetch` | `TarkovDevDataService.CacheAllDataAsync`, and the crawl of `WikiQuestService` that ends in `ExportQuestsAsync` | `Debug > Cache Tarkov Dev Data`, `Debug > Export Wiki Quests` |
| `refresh` | `RefreshDataService.RefreshDataAsync` | `Debug > Fetch Wiki Data` |
| `hideout` | `HideoutDataService.RefreshHideoutDataAsync` with icon download | `Debug > Refresh Hideout Data` |
| `compare` | `DataPublishService.CompareAsync` | the open publish window |
| `publish` | `CompareAsync`, then `PublishAsync` | the Publish button |

**The work directory** has the layout that the services write today below their
base path. It holds `tarkov_data.db`, `wiki_data/` with the caches and the item
icons, `logs/`, and `icons/hideout/`. Each step gives the work directory to the
services as the base path. No step uses the base directory of the process for
data.

| Path in the work directory | Written by | Read by |
|---|---|---|
| `tarkov_data.db` | `prepare`, `refresh`, `hideout`, and the editor for a correction by hand | `refresh`, `hideout`, `compare`, `publish` |
| `start_database.sha256` | `prepare`, `publish` | `publish` |
| `wiki_data/cache/` | `fetch`, `refresh` | `refresh`, `hideout` |
| `wiki_data/icons/` | `prepare`, `refresh` | `refresh`, `compare`, `publish` |
| `icons/hideout/` | `prepare`, `hideout` | `hideout`, `compare`, `publish` |
| `wiki_data/logs/`, `logs/` | `refresh`, `hideout` | the maintainer, `tools/DataDiff` |

`publish` also writes the data format stamp into `tarkov_data.db` when the
file has another stamp, as the publish window did. A database that `prepare`
copied has the stamp of the live format already.

**The repository.** `prepare`, `compare` and `publish` need the root of the
repository. The program walks up from the current directory to the folder that
holds `TarkovHelper.sln`. `--repo` names another root (TD9).

**Arguments and failure (R4).** The program checks the whole command line
before the first step. An unknown step, a missing work directory or a missing
value of an option ends the program with code 2 and a usage text. So does a
version token with a character that the channel cannot publish, or a `--repo` path
that is not the root of the repository. A semicolon in the path of the work
directory or of the repository ends the program in the same way. The services
write the path of a database into a connection string without an escape, and a
semicolon ends the value there. The program checks an option also when no
given step uses it, and it accepts a valid one. A step that fails ends the
program with code 1, and the later steps do not run. Each progress message is one
line with the time and the step. A result that reports a failure prints its whole
error text.

`refresh`, `hideout`, `compare` and `publish` check at their start that the work
directory has a `tarkov_data.db`. Without one the step fails, and the message
names `prepare` (TD13). `refresh` also fails, and names `prepare`, for a database
without quests. Such a database has no `Quests` table, or no row in it. `fetch`
needs no database.

`fetch` fails when one part of the game data did not arrive, although the
service kept the previous file. The menu handler showed a warning for this
case. A refresh after such a `fetch` would mix data of two days, so the console
program stops. `fetch` also fails when the wiki lists no quest page, or when one
answer about a category has no list. The wiki sends an API error with the same status
as an answer.

`hideout` does not fail when the picture of a station does not arrive. It names the
station and the reason on the console and in the run log.

**The step logic is a class, and `Program` only reads the arguments (TD12).**
The tests call the class with a work directory and a repository of their own.

### prepare

`prepare` (R3) checks first that the work directory has no `tarkov_data.db`. A
candidate with corrections by hand is therefore never replaced. When there is no
database, `prepare` deletes a leftover `tarkov_data.db-journal`, `-wal` or `-shm`,
and names each file. SQLite would apply such a file of a deleted database to the new copy. A file
that cannot be deleted fails the step before any copy. `prepare` then does three
copies from the repository to the work directory, in this order:

1. the item icons of `TarkovHelper/Assets/icons` to `wiki_data/icons`
2. the hideout icons of `TarkovHelper/Assets/icons/hideout` to `icons/hideout`
3. `data/v<N>/tarkov_data.db`, the endpoint of the live data format, to
   `tarkov_data.db`. `DataPublishService.LiveDatabasePath` gives its path.

`DataPublishService.IconGroups` gives the folders of the first two copies. The
comparison reads the same folders, so `prepare` fills what `compare` reads.

The database is the last copy, first under a temporary name and then with a
rename. Before the rename, `prepare` writes the SHA-256 digest of that copy to
`start_database.sha256`. A work directory with a database therefore has all icons
and the record of its start too. After an interruption the maintainer runs
`prepare` again. It replaces an icon with the same name, and it leaves the caches
alone.

### compare and publish

`compare` prints the fields of `ComparisonResult` (R5). They are the change of
the database with sizes, the published token and each drift reason. It names each
file of the data channel that a publish writes. The list includes a file that the
publish writes again with the same content. `ComparisonResult.EndpointFiles` holds
the list. For each group `compare` prints the counts and the names of the changed
files.

`publish` runs the comparison itself and prints it, so the comparison is never
older than the publish. It then applies these rules (R6).

- A failed comparison ends the step. A comparison without a change ends it
  with success and without a write.
- The start rule: the digest of the published database must be one of those in
  `start_database.sha256`. Otherwise the step fails before `PublishAsync`, and so
  does a work directory without that file. The message names `prepare` and a new
  work directory (TD16). Two states pass without an equal digest: the published
  database equals the one of the work directory, or the endpoint has no database.
- The option `--version` must follow the version rule of the table below.
  Otherwise the step fails before `PublishAsync`.
- A maintainer who wants to keep the token of a changed database gives the
  published token. `PublishAsync` handles that case today. Before the write, the
  step says that the version stays. It also says that installs with this version do
  not download the new database.
- After a successful `PublishAsync`, the step adds the digest of the published
  database to `start_database.sha256`. A second publish from the same work
  directory then passes the start rule. The older digests stay. The maintainer can
  thus put the files from before a publish back with git, and publish again. When the
  published database already equals the one of the work directory, the step adds the
  digest too. A publish that was killed after its last file leaves that state.

| State that the comparison finds | `--version` |
|---|---|
| The database changed, or the endpoint has no token | needed, any valid token |
| The database did not change, and the manifest needs a repair | needed, and it must be the published token |
| Every other change | not needed; when given, it must be the published token |

The second row is the state after an interrupted publish (TD14). The new
database is in `data/v<N>`, and the manifest still describes the old one. The
message of the step names the reason for the repair and the two ways to go on:

- After an interrupted publish, the maintainer restores `data/` and
  `TarkovHelper/Assets` with git and runs the same command again.
- When the published token is right and only the manifest is damaged, the
  maintainer gives the published token.

![What the publish step decides](images/2026-12-27-data-refresh-console.publish-flow.svg)

The third question is the start rule, and then the version rule of the table.

`PublishAsync` writes the files in this order:

1. the database to `data/v<N>`
2. the map files and the marker icons
3. the item icons that have an item row (R7)
4. the hideout icons
5. `manifest.json` and `db_version.txt`
6. `data/index.json`, only when it needs a repair (R8)

Steps 3 and 6 are the two repairs of the next section. The order of the other
steps is the order of `PublishAsync` today.

No other program can commit to the database of the work directory while
`PublishAsync` checks and copies it. The published file therefore holds one
transaction. An editor that is only open on the file does not stop the publish.
This needs the rollback journal of SQLite, which is the mode of the published
database. In the other mode, WAL, the newest rows can be in a second file, and a
reader does not keep a writer out. `CompareAsync` and `PublishAsync` therefore refuse
a database in WAL mode, and the message names the way out.

**Map files.** The source of the map drawings, the marker icons and the map
configuration becomes `TarkovDBEditor/Resources` below the root of the repository.
`DataPublishService` already receives that root, so the publish reads the
tracked files and needs no new parameter (TD5). The constructor without
parameters goes with the window. The comparison fails when one of these sources
is missing in the repository. No step writes them, so the path is then wrong.

### The two repairs

**Item icons (R7).** The comparison reads the `Items.Id` values of the
database that the publish describes. That is the database of the work
directory. The console program never publishes without one (TD13). For another
caller without one, the service reads the database of the endpoint.

A file of the item icon group whose name is not one of those ids, plus `.png`,
is neither added nor updated. The comparison keeps the names of these files in
its result, and both steps print them (TD6). The other three groups have no
such rule.

| File in `wiki_data/icons` | Item row in the database | Publish today | Publish after this change |
|---|---|---|---|
| not in the repository | yes | added | added |
| differs from the file in the repository | yes | updated | updated |
| equal to the file in the repository | yes or no | left alone | left alone |
| not in the repository | no | added | left out and named |
| differs from the file in the repository | no | updated | left out and named |

The fourth row is the case of the 1.3 publish. The refresh removed the item
row, the maintainer deleted the icon in the repository, and the publish added
the file again.

**The channel index (R8).** `PublishEndpointDocumentsAsync` writes
`data/index.json` only when the comparison reports a reason to repair it. The
reasons are a missing or unreadable file, another schema version and another data
format. The publish of a changed database with a correct index leaves the file
alone (TD7).

### The editor after the change

- `MainWindow` loses the eight menu items of R9 and their handlers.
  `DataPublishWindow` goes. The `Debug` menu keeps Map Editor, Floor Setup and
  Screenshot Watcher Settings. The `Tools` menu keeps the two quest windows and
  the two map windows.
- `App.OnStartup` connects `DatabaseService` to the file that the first
  argument names (R11). The program ends with a message and code 1 when it cannot
  use the argument:
  - The argument is empty.
  - The named file does not exist. A connect would create an empty database there.
  - The path has a semicolon. The connection string reads the rest of the path as
    another option, so the check comes before the connect.
  - SQLite cannot open the file or read its list of tables, for example because it is
    not a database.
- The title of the main window shows the path of the open database, as it does after
  `File > Open Database`.
- The Quest Requirements Validator reads the item icons from `wiki_data/icons`
  next to the open database. Today it reads them from the build output of the
  editor, which no command fills after this change. For the database in the build
  output the two folders are the same.
- The two messages of `MainWindow` that name `Debug > Refresh Data...` name the
  `prepare` step.

### Messages

Each of the 12 messages of the pipeline that name a menu command names the step
(R12). The step is `fetch` for the caches of the two sources, and `prepare` for a
database without game ids. The two messages of `DataPublishService` name `prepare` and
`refresh` in place of TarkovDBEditor. `AssertPreviousDatabaseIsBackfilled` keeps its
check. A database without game ids is not the published database, so the remedy
is to start from the published one. A message that asks for another run names the
step too.

### Code that goes

- `BsgIdBackfillService` and `BsgIdBackfillTests`
- `RefreshDataService.CreateDogtagFactionIcons` (TD3).
  `ReportMissingDogtagIcons` stays.
- Each public member whose only caller was a removed handler. Known cases are
  `TarkovDevDataService.EnrichWikiItemsAsync` with its result types, the four
  `Save...ToJsonAsync` methods of `TarkovWikiDataService`, and `GetCacheStats`
  of `WikiCacheService` and `WikiQuestService`.
- The search for the base dogtag icon above the call of the removed function.
  Only the function used its result.
- The members of `DataPublishService` that only the publish window used:
  `SourceBasePath`, `TargetBasePath`, `ComparisonResult.NewVersion`,
  `CanKeepPublishedVersion` and `PublishResult.Errors`.
  `TarkovDevDataService.GetCacheInfo` had only the handler as its caller.

A test that covers only a removed member goes with it. A test that uses such a
member for another purpose keeps its purpose and gets another assertion.
`ComparisonResult.TotalChanges` stays, because `compare` prints it.

`RefreshDataService.RefreshDataFromCacheAsync` stays. The fixture of the
pipeline tests runs it.

### Documents

- `docs/database-update-mechanism.md` gets the procedure as command lines and
  a table from each old menu command to its step (R15). The document then
  holds the whole procedure. Today it sends the reader to the runbook of
  `feature-quest-data-1-1-refresh.spec.md`, which names the menus and does not
  change.
- The rules for the pipeline in `TarkovDBEditor/CLAUDE.md` (the data source
  policy, quest identity, schema changes) move to a guidance file in the
  library folder. The editor file keeps the rules for the windows.
- `2026-12-26-quest-data-refresh-1-3.md` gets the note that this proposal
  supersedes its D9.

### Files touched

- `TarkovDataPipeline/TarkovDataPipeline.csproj` (new)
- `TarkovDataPipeline/Services/` (15 files, moved from
  `TarkovDBEditor/Services/`)
- `TarkovDataPipeline/Models/TableSchema.cs`, `MapConfig.cs` (moved)
- `TarkovDataPipeline/Resources/Data/quest-match-overrides.json` (moved)
- `TarkovDataPipeline/CLAUDE.md` (new)
- `TarkovDataPipeline/Services/DataPublishService.cs` (the two repairs, the
  folder of the map files, messages, members without a caller, the lock during a
  copy, the paths and the file list that the step class reads)
- `TarkovDataPipeline/Services/PublishConstraints.cs` (the check on a connection
  that the publish holds)
- `TarkovDataPipeline/Services/RefreshDataService.cs`,
  `HideoutDataService.cs`, `TarkovDevDataService.cs` (messages, the dogtag
  function, members without a caller, the report of a failed station icon, a timeout
  of one part)
- `TarkovDataPipeline/Services/QuestIdentityResolver.cs` (the message that names
  the folder of the overrides file)
- `TarkovDataPipeline/Services/TarkovWikiDataService.cs`,
  `WikiCacheService.cs`, `WikiQuestService.cs` (members without a caller, messages,
  the refusal of an empty quest list)
- `TarkovDBEditor/Services/BsgIdBackfillService.cs` (removed)
- `tools/DataRefresh/DataRefresh.csproj`, `Program.cs`, the step class (new)
- `TarkovDBEditor/TarkovDBEditor.csproj` (reference to the library)
- `TarkovDBEditor/MainWindow.xaml`, `MainWindow.xaml.cs`, `App.xaml.cs`
- `TarkovDBEditor/Services/ItemIconFile.cs` (new, the one lookup of the item icons,
  with their folder)
- `TarkovDBEditor/Models/QuestObjectiveItem.cs`,
  `ViewModels/QuestRequirementsViewModel.cs` (the call of that lookup)
- `TarkovDBEditor/Views/CreateTableDialog.xaml`, `AddColumnDialog.xaml` (the
  assembly of `ColumnType`, the place of the resource)
- `TarkovDBEditor/Views/DataPublishWindow.xaml`, `DataPublishWindow.xaml.cs`
  (removed)
- `TarkovDBEditor/CLAUDE.md`
- `TarkovHelper/Services/QuestDbService.cs`, `DatabaseUpdateService.cs` (comments
  only)
- `TarkovHelper.sln`
- `TarkovHelper.Tests/TarkovHelper.Tests.csproj` (references)
- `TarkovHelper.Tests/DataRefreshConsoleTests.cs`,
  `DataRefreshStartStateTests.cs`, `RemovedEditorCommandTests.cs` (new)
- `TarkovHelper.Tests/DataPublishChannelTests.cs` (the two repairs, the folder
  of the map files, members without a caller, the channel files move to
  `TestDataChannel.cs`)
- `TarkovHelper.Tests/TarkovDevJsonClientTests.cs` (a member without a caller, a
  timeout of one part, messages)
- `TarkovHelper.Tests/HideoutIconDownloadTests.cs` (new)
- `TarkovHelper.Tests/DogtagFactionIconTests.cs`
- `TarkovHelper.Tests/QuestIdentityResolverTests.cs` (the path of the overrides
  file)
- `TarkovHelper.Tests/RefreshGuardTests.cs`, `TarkovDevCacheShapeTests.cs`
  (messages, an empty quest list)
- `TarkovHelper.Tests/BsgIdBackfillTests.cs` (removed)
- `TarkovHelper.Tests/PublishedDataContentTests.cs` (comments that name the
  removed service)
- `TarkovHelper.Tests/PublishConstraintTests.cs` (comments that name the removed
  service, a member without a caller, the map files of its repository). Its comments
  and temporary folders also name the work directory in place of the editor build
  output and the publish window.
- `TarkovHelper.Tests/GameItemIconReportTests.cs`, `RefreshPipelineFixture.cs`,
  `QuestNameNormalizationParityTests.cs` (comments only)
- `TarkovHelper.Tests/ItemIconFileTests.cs` (new)
- `TarkovHelper.Tests/TestDataChannel.cs` (new, a published channel endpoint in a
  test)
- `TarkovHelper.Tests/TestMapFiles.cs` (new, the map files of a repository in a
  test)
- `CLAUDE.md`, `AGENTS.md`, `docs/database-update-mechanism.md`,
  `docs/database-schema.md`, `docs/README.md`
- `docs/decisions/2026-12-26-quest-data-refresh-1-3.md` (the supersede note)

## Technical Decisions

- **TD1: The pipeline is a library project of its own, and the console program
  refers to it.** `tools/DataDiff` has no library: the tests refer to the
  console project. That form was rejected here. The editor also needs two
  model files of the pipeline, and a window program would then refer to a
  console program.
- **TD2: The moved files keep the namespaces `TarkovDBEditor.Services` and
  `TarkovDBEditor.Models`.** A rename to the name of the library was rejected
  for this change. It would change the `using` lines of 22 test files and of
  each editor file that uses a moved model. It would also end the property
  that the move changes no line. The cost is a library whose namespaces name
  the editor. Revisit with the decision on the map windows, which settles how
  much of the editor stays.
- **TD3: The function that cuts the dogtag picture goes.** It is the only use
  of a window framework in the pipeline. Two other ways were rejected. To
  build the library with WPF keeps a window framework in every program that
  calls the pipeline. An imaging package adds a dependency for a function that
  a run by the runbook cannot reach. The icon files exist after `prepare`, and
  the function skips a file that exists. A run without the two files names
  them in its report, and the maintainer adds them by hand.
- **TD4: The move is a commit of its own that changes no line of a moved
  file.** A move together with the edits was rejected, because a reviewer
  could then not see which lines changed. Git follows a file with unchanged
  content, so `git log --follow` and a rebase of other work keep the history.
- **TD5: The publish reads the map files from `TarkovDBEditor/Resources` in
  the repository.** Three other ways were rejected. A path of its own for these
  files leaves the constructor of the tests on another path than the console
  program. A copy of the three `Resources` folders into the work
  directory by `prepare` publishes a copy that can be older than the tracked
  files. To take
  the map groups out of the publish removes a function before the decision on
  the map data. Revisit with that decision.
- **TD6: The rule for item icons is in the comparison, and it reads the
  database.** Two other places were rejected. A refresh that deletes the icon
  of a removed item deletes a file in a step that can still fail. A publish
  that deletes the icon in the repository breaks the rule that the publish
  never deletes a shipped file. The maintainer still deletes the icon of a
  removed item in the repository. The publish no longer brings it back.
- **TD7: The index is written only when the comparison found a reason.**
  Two other ways were rejected. To write the line ends of the checkout
  repairs one machine and fails on a machine with another git setting. A
  `.gitattributes` file changes the line endings of the whole repository. The
  rule also fits the file: the index changes only when the data format
  changes, and a person makes that change, not this tool.
- **TD8: The program reads its arguments by hand and checks all of them before
  the first step.** A library for command lines was rejected: two options and
  a list of step names do not need one. The check before the first step is
  new. A wrong third step would otherwise show after the first two steps ran.
- **TD9: The program finds the repository from the current directory.** The
  environment variable of the first console program was rejected, because a
  missing variable failed late, in the publish step.
- **TD10: `fetch` runs its two downloads at the same time.** They read
  different hosts and write different files. The console program of the 1.3
  refresh did the same. Two steps were rejected, because the refresh needs
  both and a maintainer has no reason to run one alone.
- **TD11: Code without a caller goes with the handler that called it.** To
  keep `BsgIdBackfillService` as a service without a command was rejected. It
  is bound to one snapshot and to one bridge by hand for the 1.1 refresh. The
  published database has no row for it to fill. The history of the repository
  keeps the file.
- **TD12: The steps are a class that the tests call.** A program with all
  logic in `Program` was rejected, because the rules of R3, R4 and R6 then
  have no test. The test project refers to the console project, as it does for
  `tools/DataDiff`.
- **TD13: A step that needs the database fails without one.** The services
  accept a missing file. The refresh then finds no previous quest, its guard
  passes, and each quest gets a new key from its current title. Recorded
  progress of a renamed quest would be lost in every install. The comparison
  reports no change, so a wrong path would end with success. A refresh of a database
  without quests has the same result. `RefreshSteps.RequireQuestsAsync` refuses it,
  and the services still accept it. A stricter guard
  in the services was rejected. The tests of the pipeline build a database from
  nothing, and the publish service can repair an endpoint without a source.
- **TD14: The console program refuses a token that the publish would not
  write.** `PublishAsync` writes the database first and the manifest last. When
  a copy between them fails, a second run finds an unchanged database and keeps
  the published token. The new data would then have the old token. An install
  compares only the token, so no install with that token would download the
  data. Two other ways were rejected. A service that uses the new token for each
  damaged manifest also gives a new token to a repair of unchanged data.
  `DataPublishChannelTests` states that a repair is not a new release. A new
  write order makes the case less frequent and does not remove it.
- **TD15: The implementation differs from the first design in these points.**
  - The root of the repository must hold a `data` folder too, because the folder
    `TarkovHelper` has a second file with the name `TarkovHelper.sln`.
  - A command line that starts with a step name gives code 2. The work directory
    was then forgotten, and the step name would become a folder.
  - The editor ends with `Environment.Exit`, in `App.StopWithMessage`, for each named
    database that it cannot use. `Shutdown` still loads the main window, which reads
    the database and fails.
  - Three more members without a caller went: `FileGroupComparison.Total`, and
    `CachedAt` and `AllSucceeded` of `TarkovDevCacheResult`.
  - The runbook runs the full tests after `publish`, because the tests of the
    published data read `data/v<N>/`. The smoke test of the released builds stays
    before `publish`.
- **TD16: The record of the start database is a list of digests in the work directory
  (PD9).** The version token was rejected as the record. A maintainer can keep the
  token of a changed database, so two databases can have the same token. A check in
  `DataPublishService` was rejected too. The service accepts any source folder, and
  its tests publish from folders that `prepare` did not make. The
  list has the database that `prepare` copied and each one that a publish from this
  work directory wrote. A record of only the last one was rejected. The tests of the
  runbook run after the publish. When they fail, the maintainer restores the old files
  with git and corrects the database. That record would then refuse the next publish,
  although nobody else published anything.

## Test Strategy

Commands, from the root of the repository:

```powershell
dotnet build TarkovHelper.sln -c Release
dotnet test TarkovHelper.sln -c Release --no-build --filter "Category!=E2E"
```

- R1, R4: Unit, in `DataRefreshConsoleTests`. A command line with an unknown
  step, without a work directory or with `--version` and no value gives code 2
  and runs no step. So does a token that the channel cannot publish, or a wrong
  `--repo` path, also when no given step uses the option. So does a work directory
  or a repository with a semicolon in its path. A step that fails gives
  code 1, and the next step does not run. Each of `refresh`, `hideout`, `compare`
  and `publish` fails in a work directory without a database, names `prepare`, and
  writes nothing.
- R4, no quests: Unit, in `DataRefreshStartStateTests`. `refresh` fails for a database
  without a `Quests` table or without a row in it. It names `prepare` and leaves the
  database as it was.
- R2: Review of the step class against the table in Design. The existing tests
  of the pipeline cover the operations themselves. A manual run covers the
  whole chain, see below.
- Failed downloads: Unit. In `TarkovDevJsonClientTests`, a timeout of one part of the
  game data is a failure of that part, and the later parts still run. In
  `RefreshGuardTests`, a wiki that lists no quest page fails the crawl. So does an API
  error with status 200, for the first part of a list and for a later one. In
  `HideoutIconDownloadTests`, `hideout` names a station whose picture fails, and
  completes.
- R3: Unit. `prepare` on a small repository tree gives a work directory with
  the database and both icon groups. A second `prepare` on that directory
  fails and changes no file. A `prepare` that stops at an icon leaves no
  database, and the next `prepare` completes.
- R3, leftover files: Unit, in `DataRefreshStartStateTests`. The work directory
  holds only a journal, a `-wal` or a `-shm` file. `prepare` deletes and names it, and
  copies the published database byte for byte. When the file cannot be deleted,
  `prepare` copies nothing.
- R3, R5: Unit. `prepare` and then `compare` on the same tree report no change
  in any group, and no file of the tree has changed.
- R6: Unit. `publish` with a changed database and without `--version` fails,
  and the tree is as before. `publish` without a change writes nothing. A
  publish that stops at an icon copy, and then runs again with the same token or
  without a token, fails and writes nothing. With the published token it repairs
  the manifest. A publish of changed icons only, with another token, fails. The
  existing `DataPublishChannelTests` and `PublishConstraintTests` cover what a
  publish writes.
- R6, start rule: Unit, in `DataRefreshStartStateTests`. Two work directories start
  from the same database, and the second one publishes. The publish from the first
  one then fails and writes nothing. A work directory without a record fails too.
  Three publishes in a row from one work directory succeed. So does a publish after
  one or two complete publishes and a restore of the first files. A publish that was
  killed before it wrote its record does not stop the next one. A new `prepare`
  forgets the record of a deleted database. After a publish that stopped halfway and a
  restore of the old files, the same command succeeds. That last case is in
  `DataRefreshConsoleTests`.
- R6, kept version: Unit, in `DataRefreshStartStateTests`. A publish of a changed
  database with the published token says before the write that the version stays. A
  publish with a new token, or without a changed database, does not say it.
- R7: Unit, in `DataPublishChannelTests`. An icon file without an item row is
  not copied and is named in the result. An icon file with a row is copied.
- R8: Unit. A publish of a changed database leaves an index with carriage
  returns byte-identical. A publish writes a missing index, and it repairs an
  index that names another data format.
- One transaction: Unit, in `DataPublishChannelTests`. Another program commits in a
  loop during several publishes. Each published database holds the rows of one
  transaction. A database in WAL mode is refused, and the way out that the message
  names works.
- Map files: Unit, in `DataPublishChannelTests`. A comparison fails and names the
  path when the folder of the drawings, the folder of the marker icons or the
  map configuration is missing in the repository.
- R9, R10, R11: Manual. Start the editor on a prepared work directory. Check
  the menus against R9, open each window that stays, and check the title. In
  the Quest Requirements Validator, check that the item icons show. Open the
  dialogs of New Table and Add Column too, and check the list of column
  types. Start it four more times and read each message: on a path without a file, on
  a file that is not a database, on a path with a semicolon, and with an empty
  argument. No test drives the editor. `ItemIconFileTests` covers the lookup of the
  item icons through the items that the two quest windows show.
- R12: Unit. `RefreshGuardTests` and `TarkovDevCacheShapeTests` assert the
  step names. One new test reads the sources of the library, the console
  program and the editor. It finds none of the eight command names of R9 in a text
  of the program, with or without the menu before the name.
- R13: Unit. The assemblies of the library and of the console program refer
  to no `PresentationCore`, `PresentationFramework`, `WindowsBase` or
  `System.Windows.Forms`.
- R14: The move commit shows no changed line in a moved file
  (`git show --stat -M` gives 100 percent for each). The pipeline tests pass
  without an edit, except the files that Files touched names.
  `DogtagFactionIconTests` states the new rule: a picture of two tags is not
  cut, and the report names both files.
- R14, R2: Manual, with the live sources and without a publish. Run `prepare
  fetch refresh hideout compare` on an empty directory. Expected: code 0, and
  a `tools/DataDiff` report against the published database whose differences
  are changes of the sources since the last publish. The run costs time and no
  money. It cannot be a test, because it reads two live sites.
- R15: Review of the documents. `DecisionDocsTests` checks the form of this
  proposal and its links.
- R16: The CI run of the pull request builds and tests the two projects.

## Verification

The checks ran on 2026-12-27 against the published database 1.3.1. The checks under
"After the review" cover the change with the corrections from the review. The others
cover the change as its pull request was opened.

**Checked**

- **Build and tests.** `dotnet build TarkovHelper.sln -c Release` gives no new warning.
  All 2277 tests outside the E2E category pass. There were 2255 before this change.
- **R3, R5.** `prepare` and then `compare` on this repository report no change, and
  `git status` stays empty.
- **R2, live sources.** `prepare` and `fetch` complete. `fetch` caches 4375 items,
  506 tasks, 27 hideout stations, 16 traders and 546 quest pages. `refresh` then
  stops with code 1 before it writes the database. The wiki marks the quests of
  Season 2 with a new link, and a guard refuses the run. The parser and the guard
  are the same as before this change. The issue
  "Data refresh fails: the wiki marks Season 2 quests with a new link" has the
  details.
- **R2, all steps on live sources.** In a second run, the cached pages of Season 2 got
  the old form of the link by hand. `prepare`, `fetch`, `refresh`, `hideout` and
  `compare` then all completed. The database has 4527 items and 468 quests, and
  `hideout` downloaded one new icon.
- **R14.** The commit of the move shows 100 percent similarity for each moved file.
  The code before this change and the code after it also ran on two copies of the
  same caches and of the same start database. Both ran the refresh from the cache
  and the hideout refresh, without the network. In both copies, the link of the
  three Season 2 pages had the old form. All 12,213 rows are equal, except for the
  columns with the update time. The schema and the icon files are equal too.
- **Compare and report.** `compare` on that result names the database, the manifest
  and the version file, and no icon. The `tools/DataDiff` report shows three added
  quests, one added hideout station and no removed quest.
- **R9, R10, R11.** The editor ran on a prepared work directory, and its title shows
  the path. The menus match R9. Every window that stays opens. The check covered the
  dialogs of New Table and Add Column, and the file dialogs of Open Database and
  Merge Map Markers. It also covered three windows of the `Debug` menu and four of
  the `Tools` menu. The Quest
  Requirements Validator shows the item icons of a quest. A path without a file
  gives the message and code 1, and creates no file.
- **R13.** A test reads the references of both assemblies.
- **R15, form and links.** `DecisionDocsTests` ran as part of the test run and passed.
  It covers the form and the links of this proposal.
- **R16.** The first CI run of the pull request built the solution, which holds both
  new projects. All 2277 tests passed there too. The only warning is CS8629, for one
  line of `QuestProgressService.cs` that this change does not touch. The pull request
  shows the runs of the later commits.
- **The app.** No file of `TarkovHelper/` or `data/` had changed when the checks ran.
  The review then asked for corrected comments in `TarkovHelper/`. Comments do not
  change the behavior of the app.

**After the review**

- **Build and tests.** The build gives no new warning. All 2339 tests outside the E2E
  category pass.
- **R6, `publish` on real data.** The program ran on a copy of the published files, not
  on this repository. Two publishes in a row from one work directory succeeded, each
  with a correction by hand before it. A third one succeeded after git put the first
  files back. Each wrote the database, the manifest and the
  version file, and the digest in the manifest matches the database. A second work
  directory from the same start was then refused, and no published file changed. A
  work directory without a record of its start was refused too.
- **R11, unusable databases.** The editor started on a path without a file, on a text
  file, on a database with a damaged list of tables, on a path with a semicolon and
  with an empty argument. Each start showed the message and ended with code 1, and
  none created a file.

**Not checked**

- A live `refresh` without the correction of the Season 2 link cannot complete until
  the issue above is closed.
- The live run came before the corrections from the review. After them, tests cover the
  failures of `fetch` and `hideout`, and no live run followed.
- No test covers the end of the step `fetch` when one part of the game data does not
  arrive. The tests cover the service that reports the missing part.
- The E2E tests did not run, because the behavior of the app did not change.
- **R15, content.** No review of the documents by a person is recorded. The tests do not
  compare the text of the runbook and the guidance files with the program.

## Risks & Migration

- **The start rule covers the database, not the icons.** Another work directory can
  publish a new picture for an existing icon after `prepare`. A later publish from this
  work directory puts the old picture back. `compare` names the file in an `update`
  line, and the maintainer must see it there. The refresh never replaces an icon that
  exists, so only a picture that a person changed is at risk.
- **Open work on the pipeline files crosses the move.** A branch that edits a
  service file must rebase over the move commit. Git follows the files because
  their content is unchanged (TD4). A branch that adds a file to
  `TarkovDBEditor/Services` for the pipeline must put it into the library by
  hand. The safe order is to merge such work before this change, or to rebase
  it directly after the move commit.
- **A moved file can depend on an implicit `using` of the editor project.** A
  project with Windows Forms gets `System.Drawing` and `System.Windows.Forms`
  as implicit namespaces. A moved file that uses one of them without a `using`
  line fails to build in the library. The build shows each case. The repair is a
  commit before the move, so that each commit builds. The design review built
  the move in a copy and found no such file after the dogtag function was gone.
- **The manifest can show the same effect as the index.** A publish that
  leaves the database as it is writes `manifest.json` again with the same
  content. On a fresh checkout with `core.autocrlf` set, git then lists the
  file as modified with an empty diff. This change does not cover that case.
  The write of the manifest is tied to the repair of a half-applied publish,
  and a publish without a database change is rare. `git add` clears the
  listing.
- **The comparison reads the database once more.** The rule of R7 opens the
  candidate read-only, as the publish constraints do. The cost is one query.
- **The work directory is no longer a build output.** `dotnet clean` does not
  remove it, and a rebuild of the editor does not touch it. The maintainer
  chooses its place. The runbook recommends a folder outside the repository.
- **Rollback.** The change adds two projects and removes handlers. A revert of
  its commits restores the menus. No data and no format depends on it.
