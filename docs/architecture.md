# Collection files and statistics

Records use a delimited text format, with the first line containing column names. Tab is the default; File information
offers Tab, comma, semicolon and pipe delimiters. Values containing separators, quotes or line breaks are quoted. There
is no CSV comment or inline metadata syntax. A normal record column named `Comments` remains ordinary record data.

The grid pins a read-only `#` column on the left. Its numbers follow collection order, so sorting by `#` restores
that order. Generated columns are marked in the live snapshot for exclusion from CSV saves. A CSV field named `#`
remains editable and keeps its values when saved.

Collection information lives in a sibling JSON file: `library.csv` uses `library.metadata.json`. Enable **Use JSON
companion file** in **File information** to create it immediately for an already saved collection.
New collections remember the choice and create their companion beside the CSV on the first save. **Use JSON for new
files** offers Yes, No, and Ask each time. The companion path uses a bordered, selectable read-only text box. Opening a
collection automatically loads an existing companion. Unticking the checkbox offers **Delete JSON file**, **Keep JSON
file**, or **Cancel**. These actions preserve the live records and statistic definitions in memory. When JSON is off,
statistics remain usable for the session and show a warning that queries will not be saved.

The delimiter is detected when no saved choice is available and is stored in JSON when enabled. Changing the dropdown
affects subsequent saves of the current datasource; it does not reload the file or discard live edits.

**File Preferences** becomes available when the active collection uses JSON. It contains the collection type,
date preferences and **Table structure**. Choosing an autofill column assigns it the Date type. The checkbox
controls whether new rows get today's local date. Turning it off keeps date sorting available.

When Date columns contain values, selecting a different format previews the change. **Convert dates** reads
each matching value using the old format and writes the same date in the new format across all Date columns,
including rows hidden by search. Blanks and values that cannot be parsed stay unchanged. **Change format only**
keeps the text and sorts it using the new format. **Cancel** keeps the original format and values. Changes stay
in memory until the collection is saved. CSV imports and opening a file never fill empty dates.

The JSON companion stores column types in CSV order, with a flag on the autofill column. Reopening matches headers
by name and occurrence, including duplicate or blank names. Renaming a column in the app retains its settings.
Removing the target or changing its type away from Date clears autofill. For collections without saved column
settings, the app recognises Finish Date, Watch date, Watched date and Played date. It selects a target only when
there is one match. The default date format is `dd/MM/yyyy`.

An example companion for a collection with two columns follows.

```json
{
  "applicationName": "Watched films tracker",
  "applicationVersion": "0.1.0",
  "schemaVersion": 1,
  "collectionType": "Films",
  "delimiter": "\t",
  "dateSettings": {
    "format": "dd/MM/yyyy",
    "defaultDateIsToday": true
  },
  "columnSettings": [
    { "header": "Title", "dataType": "String" },
    { "header": "Finish Date", "dataType": "Date", "isDefaultDateColumn": true }
  ],
  "statisticsSettings": {
    "loadOnOpen": true,
    "autoRefresh": false
  },
  "statistics": [
    {
      "id": "total-records",
      "name": "Total records",
      "sql": "SELECT COUNT(*) AS total FROM records"
    }
  ]
}
```

The version above is illustrative. Application name/version come from the compiled project metadata;
see [application metadata and versioning](repository.md#application-metadata-and-versioning).

Unknown collection types are displayed by their stored name and use a generic icon and default columns. Their identity
survives save/reopen. Unrecognized JSON properties and newer schema numbers are retained so an older application does
not silently discard newer metadata.

## Storage locations

The app reads and writes `settings.conf` in `AppContext.BaseDirectory`, even when launched from another working
directory. The optional `collections_folder` and `custom_snapshots_folder` settings store full Windows paths.
Collections start unset. **Choose folder** and the first use of a collections shortcut open the Windows folder
picker. The app uses the selected directory directly. **Restore default** selects `MyCollections` beside the
executable. Saving an external collection there uses Save As semantics and keeps the original file.

An empty `custom_snapshots_folder` resolves to `Snapshots` in `AppContext.BaseDirectory`. **Restore default**
clears that override. Storage locations must be separate and cannot contain one another.

Changing either location offers to move files when the old tree contains files and can be moved safely.
Users can decline the move or cancel the change. When merging into an existing directory, `FolderMove` copies
files without overwriting, assigns matching numbers to collections and JSON companions, and records each new
path. It redirects open tabs, saved session paths and per-file snapshot histories. Original files remain in
place until the settings save succeeds. An unused destination on the same drive allows a reversible rename.

### Upgrading storage from 0.14

`settings.conf` remains a plain-text file of key/value pairs. Each save includes the release string from
`ProgramInformation.Version` in `program_version`. Before the window applies settings or restores tabs,
`SettingsManager` calls `ProgramMigration.NeedsUpgrade` to decide whether to run `ProgramMigration.MigrateTo015`.
An existing config qualifies if the version is missing, blank or below 0.15. A saved 0.15 or later version (including
snapshots and betas) or an unrecognised version skips the upgrade. Without a config, any of
`ExampleFile.csv`, `ReadMe.txt`, `MyData` or `filesSnapshot` beside the executable triggers the upgrade.
This covers copies of 0.14 that were unpacked but never run.
The reader accepts 0.14 PascalCase preference names and decimal commas in window dimensions.

The migration independently renames `MyData` to `MyCollections` and `filesSnapshot` to `Snapshots` in the program
directory. It stores the new collections path and clears the snapshot override for the default location.
Name conflicts get numbered suffixes. A numbered snapshot folder is recorded as a custom location.
Directory links stay in place. Session paths and per-file snapshot histories follow the renames.

The migration deletes `ExampleFile.csv` and `ReadMe.txt` only beside the executable, removes their paths from
the saved session and saves the new settings immediately. If an operation fails, the app attempts to undo the
folder moves in reverse order, warns the user and keeps the previous version marker (blank if missing) so the
next launch retries the upgrade.

## File snapshots

Before overwriting an existing CSV or TXT collection, the app copies the exact file on disk into the active
snapshots folder. Each file has its own folder named after the file with a short identifier for its full path.
Save All, Save As and autosave on tab close use the same rule. A first save to a new path and changes made only to a
JSON companion create no snapshot. If the backup fails, the app cancels the overwrite and keeps the edits open.

**Program Settings → File snapshots** defaults to enabled with five previous versions per file. Enter a positive whole
number to change the limit. Each file's history is trimmed on its next successful overwrite with snapshots enabled.
Turning
snapshots off leaves existing backups in place.

To recover a version, select **Program Settings → File snapshots → Open folder**.
Copy the desired timestamped file to another location and open the copy in the app to check
its contents. The timestamps use UTC. Snapshots include the collection data only. JSON companions are separate.

## Responsibilities

| Location                                    | Responsibility                                              |
|---------------------------------------------|-------------------------------------------------------------|
| `Source/Models`                             | Metadata, refresh preferences, immutable tabular snapshots  |
| `Source/Persistence/Csv`                    | Read/write tabular records; no metadata or WPF dependencies |
| `Source/Persistence/Json`                   | Load/save JSON companions; preserve additional properties   |
| `Source/Persistence/CollectionFileStore.cs` | Coordinate the two persistence formats                      |
| `Source/ManagingRecords`                    | Live editable records, schema changes and dirty tracking    |
| `Source/Statistics`                         | SQL definitions, built-ins, results and DuckDB execution    |
| `Source/ViewModels/StatisticsSession.cs`    | Per-collection refresh state, preferences and stale results |
| `Source/Views/StatisticsPanel.xaml`         | Statistics editor, controls and result tables               |
| `Source/Views/CollectionGridFactory.cs`     | Construct the record editor view                            |
| `Source/Views/MainWindow.xaml.cs`           | Select the current collection and attach the panel          |

Statistics capture **all live records**, including unsaved edits, from the datasource. They do not reread CSV files and
do not depend on visual filtering, sorting or column display order. SQL runs against an in-memory DuckDB table called
`records`. Columns are text; quote names containing spaces and use `TRY_CAST` for numeric/date calculations. Each query
produces its own table or error message; output is limited to 1,000 rows. Queries are single `SELECT`/`WITH` statements
with external file access disabled.

**Load statistics when opening** controls the initial calculation, including collections opened at application startup.
**Refresh statistics automatically** recalculates after datasource edits, with a short debounce. When automatic refresh
is disabled, edits mark results as out of date and the panel offers **Refresh statistics**. Tab switches reuse each
collection's state. Refresh preferences are stored per collection in its companion file.

Enable **Restore previous session on startup** to reopen the saved files from the last successful application exit, in
their previous tab order with the previously selected saved file active. `settings.conf` stores the ordered paths as a
JSON array in `session_file_paths`, the active path in `active_session_file_path`, and the preference in
`restore_previous_session`. Legacy `reopen_last_file` and `last_path` settings migrate automatically. An explicitly
empty session stays empty. Missing files are skipped; an unreadable file does not prevent the remaining files from
reopening. Each collection's JSON determines whether its statistics are calculated immediately.

Opening a path that is already open selects its existing tab without reloading its records. Path comparison uses
absolute normalised paths and ignores case on Windows. Untitled collections are independent tabs. Save As cannot
overwrite another open collection's path.

Application exit checks every open collection for unsaved changes without closing tabs during the checks. Each prompt
names the collection and offers **Save**, **Don't save**, and **Cancel**. Save finishes before the next collection is
checked. Cancel, cancelling Save As, or a save failure stops the exit immediately. Earlier declined edits remain
available if exit is cancelled later. Only a successful exit records the new session; saved drafts join that session and
discarded untitled drafts do not. **Autosave when closing a tab** applies to individual tab closes; application exit
always prompts for unsaved changes.

The right sidebar groups File information, File Preferences and Program Settings in tabs. The group stays 300 pixels
tall
unless a short window needs space for Collection statistics below. When the pointer is over a result grid or the
list in **Modify statistics**, the mouse wheel scrolls the statistics panel first. The grid or list can scroll when
the panel reaches its limit in that direction. The app remembers the selected sidebar tab and whether Collection
statistics is expanded.

Collection statistics has separate bordered results, refresh, and settings sections. Empty collections show **No
statistics** and disable refresh. **Modify statistics** starts folded and has one live name/SQL editor for the
selected statistic. Its list controls add from a template popup, move up/down, delete, and restore from a popup of the
last ten deletions. Choose **Empty** for an editable starter query. Moving definitions also changes their result-table
order and the order saved in JSON. Deleted definitions and their dates are stored in the companion when the collection
is saved.

## Verification

After building the solution, run these from the repository root:

```powershell
dotnet build WatchedFilmsTracker.sln --no-restore
pwsh -NoProfile -File Verification/VerifyPersistenceAndQueries.ps1
pwsh -NoProfile -STA -File Verification/VerifyStatisticsUi.ps1
pwsh -NoProfile -STA -File Verification/VerifyDelimiters.ps1
pwsh -NoProfile -STA -File Verification/VerifyFilePreferences.ps1
pwsh -NoProfile -STA -File Verification/VerifyFileSnapshots.ps1
pwsh -NoProfile -STA -File Verification/VerifyStorageFolders.ps1
pwsh -NoProfile -STA -File Verification/VerifyProgramMigration.ps1
pwsh -NoProfile -STA -File Verification/VerifyMainWindow.ps1
pwsh -NoProfile -STA -File Verification/VerifyCompanionLifecycle.ps1
pwsh -NoProfile -STA -File Verification/VerifySessionLifecycle.ps1
```

The scripts verify datasource queries, JSON persistence and delimiter round-trips, then exercise startup button states,
panel preferences and statistics refresh policies with a WPF dispatcher. They do not open a visible application window.
