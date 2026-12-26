# Changelog

## 0.15.0 (unreleased)

You can now keep several collections open, give each one its own columns and dates, and save
custom statistics alongside the records.

### Before upgrading from 0.14 or earlier

Close the app and back up the program folder and any external collections. **Rename or move
`ExampleFile.csv` and `ReadMe.txt` beside the executable if you want to keep them.** The first
upgrade deletes those two files, including edited copies, even when `settings.conf` is missing.
Files with those names inside collection folders are preserved.

Keep `settings.conf` beside the executable. The app renames `MyData` to `MyCollections` and
`filesSnapshot` to `Snapshots`. If a destination already exists, it adds a number to the new
folder name. Check both locations in **Program Settings** after upgrading.

### Collections and editing

- Open collections in separate tabs, save all your changes at once and restore the previous
  session with the same tab order and active file.
- Start with a template for films, TV series, books, comics or games, or create a custom table.
  Add, rename and remove columns as your collection changes.
- Open tab, comma, semicolon and pipe-delimited files. Quoted fields can contain separators,
  double quotes and multiple lines.
- Select several cells to search Google for their combined text, such as a title and release year.

### Preferences and statistics

- Enable an optional `.metadata.json` companion to save column types, date settings, the
  delimiter, collection type and statistics. Your records stay in the CSV.
- Sort dates chronologically, fill today's date in new rows and preview date conversions.
- Calculate statistics from the current records, including unsaved edits. Use a template or
  write a SQL query, then choose when results refresh. Restore recently deleted queries.

### Saving and updates

- Choose separate collection and snapshot folders. When moving files, the app keeps each
  collection and its JSON companion together if their names need to change.
- Choose how many previous versions to keep per file. The default is five. A failed snapshot
  stops the overwrite and leaves your edits open. Snapshots cover the data file only.
- Check for stable and beta versions separately and open the release notes for each version.

### Fixes

- Scrolling over a closed dropdown no longer changes the selection.
- The generated row number column cannot be renamed or deleted.
- **Clear all** asks for confirmation. Cancelling an exit keeps your tabs open.

For earlier versions, see the [development log](docs/development-log.md).
