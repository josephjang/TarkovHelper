# TarkovDBEditor Agent Guidance

This file contains project-specific guidance shared by coding agents working in
`TarkovDBEditor/`. For solution-wide commands, documentation rules, writing
conventions, and Git policy, also follow `../CLAUDE.md`.

## Build, Run, and Validate

Use PowerShell in this Windows repository.

```powershell
# Build this project from TarkovDBEditor/
dotnet build TarkovDBEditor.csproj

# Run the WPF GUI application
dotnet run --project TarkovDBEditor.csproj

# Match the repository CI gates from the repository root
dotnet build TarkovHelper.sln -c Release
dotnet test TarkovHelper.sln -c Release --no-build --filter "Category!=E2E"
```

## Project Overview

TarkovDBEditor is a WPF .NET 8 tool that shows and corrects `tarkov_data.db`. It
supports dynamic SQLite schemas and specialized editing flows for quest and map data.

It does not build the database. `../TarkovDataPipeline` holds the import and the publish,
and `../tools/DataRefresh` runs them. Before changing a file of the pipeline, also read
and follow `../TarkovDataPipeline/CLAUDE.md`.

The first argument of the program names the database to open. Without one, the editor
opens the `tarkov_data.db` in its build output:

```powershell
# From the repository root
dotnet run --project TarkovDBEditor -- <work-dir>/tarkov_data.db
```

The main `TarkovHelper` application consumes the generated database. Consult
`../TarkovHelper/CLAUDE.md` only when a change crosses into the application.

## Critical Rules

### Data Source Policy

The windows read the open database and the item icons in `wiki_data/icons` beside it. Do
not introduce an API dependency into normal browsing, editing, or validation. A window
that imports markers from another site does it only on an explicit action.

### WPF and Windows Forms Type Ambiguity

The project enables both WPF and Windows Forms. In WPF code-behind files, add
explicit aliases for conflicting graphics and input types that the file uses:

```csharp
using Point = System.Windows.Point;
using Size = System.Windows.Size;
using Color = System.Windows.Media.Color;
using Brushes = System.Windows.Media.Brushes;
using Cursors = System.Windows.Input.Cursors;
using Image = System.Windows.Controls.Image;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
```

Do not add unused aliases merely to copy the full list.

### Schema Changes

The DataGrid is driven by `_schema_meta.SchemaJson`, not only by SQLite table metadata.
The list of layers to update, and the rule that a schema change stays additive, are in
`../TarkovDataPipeline/CLAUDE.md`. Both also hold for the tables that the services of the
editor create, such as `MapMarkers`.

### Database Access

- Use `DatabaseService.Instance.DatabasePath` for the active database.
- Keep database operations asynchronous with `Microsoft.Data.Sqlite`.
- Use `await using` for connections and commands that implement async disposal.
- Prefer `ON CONFLICT(Id) DO UPDATE` for insert-or-update flows.
- Update schema metadata and indexes together with table changes.

## Architecture Navigation

The main flow is:

```text
MainWindow.xaml (.cs)
  -> MainViewModel.cs
  -> DatabaseService.cs and the map services
  -> SQLite database and schema metadata
```

Important areas:

- `Services/DatabaseService.cs`: dynamic tables, CRUD, and `_schema_meta`.
- `Services/MapMarkerService.cs`: map marker persistence.
- `Services/ApiMarkerService.cs`: imported API marker persistence.
- `ViewModels/MainViewModel.cs`: table selection and CRUD commands.
- `ViewModels/QuestRequirementsViewModel.cs`: quest validation workflows.
- `Views/`: WPF windows and dialogs.
- `Resources/Data/map_configs.json`: map transforms and floor definitions.

Use `rg` and the current implementation instead of relying on a static inventory
of every service, table, menu, or dependency in this file.

## Reference Documentation

- `../docs/database-schema.md`: complete persisted schema, relationships, JSON
  formats, and query examples. Keep this as the schema reference instead of
  duplicating DDL here.
- `docs/coordinate-analysis.md`: project-specific coordinate notes.
- `docs/QuestPreviousPatterns.md`: quest predecessor parsing patterns.
- `docs/test-cases-api-markers.md`: API marker behavior and manual test cases.
- `TarkovDBEditor.csproj`: current framework and package dependencies.

When behavior changes, update the closest living reference document rather
than expanding this instruction file with implementation snapshots.
