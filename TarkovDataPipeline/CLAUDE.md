# TarkovDataPipeline Agent Guidance

This file contains project-specific guidance shared by coding agents working in
`TarkovDataPipeline/`. For solution-wide commands, documentation rules, writing
conventions, and Git policy, also follow `../CLAUDE.md`.

## Project Overview

TarkovDataPipeline is a .NET 8 library. It downloads the game data and the wiki
pages, builds `tarkov_data.db` from them, and publishes the result to `data/v<N>/`.
It has no window and no command line of its own:

- `../tools/DataRefresh` runs the pipeline. Its steps are `prepare`, `fetch`,
  `refresh`, `hideout`, `compare` and `publish`. The procedure is in
  `../docs/database-update-mechanism.md`.
- `../TarkovDBEditor` uses the models of the library to show and correct a database.

```powershell
# From the repository root
dotnet run --project tools/DataRefresh -- <work-dir> <step> [<step> ...]
```

Two properties of the project hold on purpose:

- **No window framework.** The target is `net8.0`, so a use of WPF or Windows Forms
  does not build here. A console program and the tests run the pipeline.
- **The namespaces are `TarkovDBEditor.Services` and `TarkovDBEditor.Models`.** The
  files came from the editor. Use the same namespaces for a new file.

A service keeps its caches, icons and logs below a base path. Always pass that path: the
default is the base directory of the process, where a run would leave its data in a build
output. The one file that belongs there is `quest-match-overrides.json`, which ships with
the program.

## Critical Rules

### Data Source Policy

Never use the tarkov.dev API directly as a normal runtime data source. Only the steps
of `tools/DataRefresh` download, and each step has fixed sources:

- `fetch` is the one step that reads game data from json.tarkov.dev, through
  `Services/TarkovDevJsonClient.cs` (the GraphQL endpoint has been down since about
  2026-07-22). It also fills the cache of the wiki quest pages. The later steps read the
  game data only from the cache files that `fetch` writes below `wiki_data/`.
- `refresh` needs the wiki. It crawls the wiki item pages. It also reads the wiki quest
  category again, and downloads each quest page that changed since `fetch`.
- `refresh` and `hideout` download only missing pictures from tarkov.dev, from the links
  in the cache files of the game data.
- `prepare`, `compare` and `publish` use no network.

**An empty fetch is a failure, never an empty cache.** A 200 carrying an error body
parsed to an empty set and overwrote the cache with `{}` in January 2026, and the
publish that followed left `BsgId` NULL on all 488 quests and 4014 items for seven
months: log sync matched nothing and hideout requirements resolved nothing that whole
time. The refusals in `TarkovDevJsonClient` and the guards in
`RefreshDataService.RefreshGuards` exist for that, and each one has a test in
`RefreshGuardTests`. Do not soften one into a warning.

### Quest Identity

`Quests.Id` is base64 of a wiki page URL, but of the URL the quest was **first**
published under. It is not recomputed from the current title.

Patch 1.1 renamed 91 published quests and gave eight titles to a different quest than
before, so a page-keyed refresh would have detached recorded progress from all of them
and attached it to the wrong quest wherever a title was reused. Identity now follows
the external game ID: `Services/QuestIdentityResolver.cs` matches a wiki page to a task,
picks among the ten pages several records claim by a fixed order of evidence, and keeps
the previous row's key and `NormalizedName` when the task ID matches.

Two rules follow:

- **`NormalizedName` is pinned to the app's SQL expression**
  (`Services/QuestNormalizedName.cs`), not to tarkov.dev's slug. Recorded progress is
  keyed by it, and every build switches to reading the column the moment it exists.
- **The refresh refuses to run from a database whose `BsgId`s are NULL.** The published
  database has them, so start from it: run the step `prepare` in a new work directory.
  The match-rate guard cannot stand in for this: the pages still match, so nothing else
  looks wrong.

### Schema Changes

The DataGrid of the editor is driven by `_schema_meta.SchemaJson`, not only by SQLite
table metadata. When adding or changing a column, update every affected layer:

1. The `CREATE TABLE` statement.
2. An `ALTER TABLE` or equivalent migration for existing databases.
3. The metadata in the `Register...SchemaAsync` method of the table.
4. The model property.
5. The insert or UPSERT query.
6. Parameter binding and read mapping.
7. `../docs/database-schema.md` when the persisted schema changes.

If schema registration is omitted, the column may exist in SQLite but remain
absent from the editor UI.

**Keep the change additive.** The published database is a contract with every
TarkovHelper build already installed, and those builds cannot be fixed after the
fact. Adding a table or column is free, because readers feature-detect. Removing
one, or changing its declared type, breaks them all, so `DataFormatDriftTests`
fails on it. When a break is genuinely intended it is a data format bump: publish
under a new `data/v<N+1>/` and raise `<TarkovDataFormatVersion>` in the same PR. See
`../docs/decisions/feature-versioned-data-channel.spec.md`.

### Database Access

- Take the path of the database as a parameter. The pipeline has no active database.
- Keep database operations asynchronous with `Microsoft.Data.Sqlite`.
- Use `await using` for connections and commands that implement async disposal.
- Prefer `ON CONFLICT(Id) DO UPDATE` for insert-or-update flows.
- Update schema metadata and indexes together with table changes.

### Dogtag Item Generation

The refresh creates `dogtag-bear` and `dogtag-usec` items when quest requirements
reference their factions. Dogtag level requirements belong to
`QuestRequiredItems.DogtagMinLevel` or `QuestObjectives.DogtagMinLevel`, not to the
shared item row. The refresh does not make the icons of the two items. `prepare` copies
the published ones, and the refresh names each file that is missing.

### Messages

A message that tells the operator what to run names the step, for example
"Run the step 'fetch' first". The console prints a message as the service wrote it.

## Architecture Navigation

- `Services/RefreshDataService.cs`: wiki and cache import, the refresh guards.
- `Services/HideoutDataService.cs`: hideout import and persistence.
- `Services/TarkovDevDataService.cs`: the tarkov.dev cache files.
- `Services/TarkovDevJsonClient.cs`: json.tarkov.dev transport and its cache models.
- `Services/WikiCacheService.cs`, `Services/WikiQuestService.cs`: the wiki page caches,
  the icon downloads and the quest page parser.
- `Services/MediaWikiExportClient.cs`: how the crawl asks the wiki for page bodies.
  `/wiki/Special:Export` is behind a Cloudflare challenge since 2026-08-23 and answers
  403 to every user agent; `api.php`'s export returns the same document but caps a
  request at 50 titles and answers a longer list with a prefix, so the cap is enforced
  rather than trusted. Pages that never arrive read downstream as deleted quests.
- `Services/QuestIdentityResolver.cs`: which pages become quests, and what key each keeps.
- `Resources/Data/quest-match-overrides.json`: pages the API links to a title that is
  not a page. Every entry names the upstream report it waits on; the refresh report
  flags an entry that no longer fires so it can be removed.
- `Services/DataPublishService.cs`: the comparison with the published data, and the
  publish into `data/v<N>/` and `TarkovHelper/Assets/`.
- `Services/PublishConstraints.cs`: what a database must satisfy before a publish.

## Reference Documentation

- `../docs/database-update-mechanism.md`: the refresh procedure and the data channel.
- `../docs/database-schema.md`: complete persisted schema, relationships, JSON
  formats, and query examples. Keep this as the schema reference instead of
  duplicating DDL here.
- `../TarkovDBEditor/docs/QuestPreviousPatterns.md`: quest predecessor parsing patterns.

When behavior changes, update the closest living reference document rather
than expanding this instruction file with implementation snapshots.
