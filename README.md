# WatchedFilmsTracker

| Name                | Version                                        | Status        | Started | Language | Framework | Platforms | Type        |
|---------------------|------------------------------------------------|---------------|---------|----------|-----------|-----------|-------------|
| WatchedFilmsTracker | [Project metadata](WatchedFilmsTracker.csproj) | 🟢 Maintained | 2023    | C#       | WPF       | Windows   | Desktop GUI |

## About

Watched Films Tracker is a Windows desktop app for keeping a film diary in CSV files. Open several collections
in tabs, search your records and see what you watched, when you watched it and how you rated it. You can also
track books, comics, games and TV series, or start with your own columns.

[Download the latest release](https://github.com/OskarKamil/WatchedFilmsWPF/releases/latest) ·
[What's new in 0.15.0](CHANGELOG.md) · [Upgrading from 0.14 or earlier](#upgrading-from-014-or-earlier)

**Before switching to 0.15.0**, back up your old program folder and any collections stored elsewhere.
The upgrade deletes `ExampleFile.csv` and `ReadMe.txt` beside the executable, even if you edited them.

Parts of this app were developed with AI assistance.

## Working with collections

![Watched Films Tracker 0.15.0 with books and comics open in tabs, showing the books' JSON companion, record count and average rating](docs/screenshots/0.15.0-main.png)

Use **New file** to pick a template, or **Open file** to load an existing collection. **Save all** saves changes
across tabs. Turn on **Restore previous session on startup** to return to the same files next time.

- **Custom columns** let you keep details such as original title, release year, personal rating, watch date
  and comments in a CSV file. Add or rename columns to suit your collection.
- **File snapshots** keep the last five versions of each collection by default. Change the limit or turn backups off
  under **Program Settings → File snapshots**. See [how to recover a collection](docs/architecture.md#file-snapshots).
- **Sorting and search** help you find records by any column. Sort by `#` to return to the original order.
- **Google search** opens the selected values in your default browser. Ctrl-click cells such as a title and release
  year, then right-click any selected cell and choose **Search Google**. The search combines values in display order
  and skips blank cells and generated row numbers.
- **Portable settings** stay in `settings.conf` beside the executable. You choose where to store collections.

### Optional JSON metadata

In **File information**, tick **Use JSON companion file** to remember how a collection works.
In the example above, `books-basic.csv` holds the records and `books-basic.metadata.json` holds the collection type,
delimiter, column types, date preferences and saved statistics. Keep the two files together when copying
or backing up a collection. File snapshots cover the records only.

See [collection files and statistics](docs/architecture.md) for the JSON format and examples.

### Collection statistics and SQL queries

Under **Collection statistics**, expand **Modify statistics** to start with a template or write your own SQL
query. For example, **Count by finish year** groups books by the year you finished reading them.
Select **Refresh statistics** to run the query, or enable automatic refresh as you edit.

![SQL editor for the Count by finish year query in the books collection](docs/screenshots/0.15.0-sql.png)

## Running 0.15.0 on Windows

1. Download the **win-x64** application archive
   from [GitHub Releases](https://github.com/OskarKamil/WatchedFilmsWPF/releases).
   The source code archives are for developers.
2. Extract the whole archive to a folder where you can save files. The app keeps `settings.conf` beside the executable.
3. Run `WatchedFilmsTracker.exe`. A self-contained build includes .NET. A framework-dependent build requires
   the [x64 .NET 11 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/11.0).

## Collections and snapshots

Under **Program Settings**, use **Choose folder** to select or create a directory in the Windows folder picker.
Collections and snapshots use separate folders.

- **Collections** starts unset. The collections shortcuts open the picker on first use. **Restore default**
  selects `MyCollections` beside the executable. **Open file**, **Save** and **Save as** work with any location.
- **File snapshots** stores backups in `Snapshots` beside the executable. **Restore default** returns to that
  location. Keep this folder when replacing the program, or choose a separate backup location.

![Program Settings showing autosave, JSON defaults for new files, the collections folder and a limit of five snapshots per file](docs/screenshots/0.15.0-settings.png)

When the old folder has files, the app offers to move them, including files in subfolders. Choose **No** to
switch folders and leave the files in place, or **Cancel** to keep the current setting. If a filename is taken,
the app numbers the incoming file and its companion together, for example `Films (2).csv` and
`Films (2).metadata.json`.

### Upgrading from 0.14 or earlier

Close the old version and make a backup of the program folder and any external collections. **Rename `ExampleFile.csv`
and `ReadMe.txt` beside the executable before starting 0.15.0 if you want to keep them.**
The upgrade removes both files even if you unpacked 0.14 and never ran it. Files with the same names inside
collection folders are preserved. Keep `settings.conf` beside the executable to preserve your preferences.

The upgrade renames `MyData` to `MyCollections` and `filesSnapshot` to `Snapshots`. Both folders stay beside
the executable. If a name is already taken, the app adds a number to keep both folders. Custom folder names
stay unchanged. You can change either location in **Program Settings**.

If `settings.conf` is missing, the app runs the upgrade when it finds any of these old files or folders
beside the executable. Otherwise it starts as a fresh installation.

## Dates and column types

Tick **Use JSON companion file** in **File information** to enable **File Preferences**. Choose a date format
that matches the values in your file. Select an **Autofill column** and tick **Default date is today for new rows**
to fill that column when you add a row. The built-in film, game, book, comic and TV series templates use **Finish
Date**.

To sort other columns chronologically, set their type to **Date** under **Table structure** and apply the changes.
All Date columns use the same format, even with autofill off. When changing formats, choose **Convert dates**
to preserve the calendar dates and their sort order. Choose **Change format only** if the existing text already
uses the new format. Save the collection to write converted dates to the CSV and preferences to its JSON companion.

## Checking for updates

Open **Program Settings → Program updates** and select **Check for updates**. You can also enable **Check for updates
on startup**. When an update is available, the notification at the bottom of the window opens the same panel.

![Program Settings scrolled down to the snapshots folder, startup options, column reset and update controls for version 0.15.0](docs/screenshots/0.15.0-settings2.png)

Choose **Stable** for everyday use. If a newer beta or preview is available, you can choose it separately for
testing. Select **View on GitHub** beside the version you want to read the release notes and download the update.
Close the app before replacing the program files. Keep `settings.conf` and any older collection or snapshot folders.
Run the app from a writable folder so it can save settings. If folder paths change on another computer, choose
the new locations in Program Settings.

## Building from source

On Windows with the .NET 11 SDK installed, run these commands in PowerShell.

```powershell
git clone https://github.com/OskarKamil/WatchedFilmsWPF.git
Set-Location WatchedFilmsWPF
dotnet build WatchedFilmsTracker.sln
dotnet run --project WatchedFilmsTracker.csproj
```

See [repository files and verification](docs/repository.md) for the developer checks and
[release checklist](docs/releases.txt) for packaging, tagging and publishing a release.

## Contributing

Contributions are welcome! If you would like to contribute to this project, please fork the repository and submit a pull
request.

## License

This project is open source under the [MIT Licence](https://opensource.org/licenses/MIT). Feel free to use, modify, and
distribute this code as you see fit.
