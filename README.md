# WatchedFilmsTracker

| Name                | Version                                        | Status        | Started | Language | Framework | Platforms | Type        |
|---------------------|------------------------------------------------|---------------|---------|----------|-----------|-----------|-------------|
| WatchedFilmsTracker | [Project metadata](WatchedFilmsTracker.csproj) | 🟢 Maintained | 2023    | C#       | WPF       | Windows   | Desktop GUI |

## About

Watched Films Tracker is a comprehensive application designed to help film enthusiasts track and manage their watched
films. With a user-friendly interface, it allows users to record, organise, and search through their film collection
with ease. Whether you're keeping track of films you've watched, planning to watch, or compiling detailed statistics
about your viewing habits, Watched Films Tracker is the perfect tool for any movie lover.

Parts of this app were developed with AI assistance.

## Features

- **Film Information:** Store comprehensive details about each film, including English title, original title, type,
  release year, personal rating, watch date, and comments.
- **CSV File Storage:** Data is stored in a CSV file, ensuring easy access and portability.
- **File snapshots** keep the last five versions of each collection by default. Change the limit or turn backups off
  under **Program Settings → File snapshots**. See [how to recover a collection](docs/architecture.md#file-snapshots).
- **Data Visualisation:** View film records in an intuitive table format.
- **Statistics:** Access simple statistics such as average rating per film and films watched per day or week.
- **Sorting:** Sort films by title, release year, watch date, personal rating, or comments for better organisation.
- **Search:** Utilise the search bar to effortlessly find a film by title, release year, or any other film detail.
- **Google search** opens the selected values in your default browser. Ctrl-click cells such as a title and release
  year, then right-click any selected cell and choose **Search Google**. The search combines values in display order
  and skips blank cells and generated row numbers.
- **Portable settings:** Keep `settings.conf` beside the executable and choose where to store collections.

Collection metadata and saved SQL statistics use a JSON companion file.
See [collection files and statistics](docs/architecture.md) for the format, refresh settings, and project
responsibilities.

See [repository files and verification](docs/repository.md) for what belongs in Git and how to run the developer checks.

## Screenshots

![Main page stable version](docs/screenshots/0.14-windows-theme-colour.png)

Screenshot 1: Main window showing the table of films and side menu

![Main page WIP](docs/screenshots/0.15-outtake6.png)

Screenshot 2: Main window showing the table of films and side menu. With added tabs of opened files and more settings in
the side menu

## Requirements

- **Operating System:** Windows
- **Development Environment:** Visual Studio .NET
- **.NET Framework:** The .NET Framework is required, which is typically pre-installed on Windows systems.
- **Additional Libraries:** None

## Collections and snapshots

Under **Program Settings**, use **Choose folder** to select or create a directory in the Windows folder picker.
Collections and snapshots use separate folders.

- **Collections** starts unset. The collections shortcuts open the picker on first use. **Restore default**
  selects `MyCollections` beside the executable. **Open file**, **Save** and **Save as** work with any location.
- **File snapshots** stores backups in `Snapshots` beside the executable. **Restore default** returns to that
  location. Keep this folder when replacing the program, or choose a separate backup location.

When the old folder has files, the app offers to move them, including files in subfolders. Choose **No** to
switch folders and leave the files in place, or **Cancel** to keep the current setting. If a filename is taken,
the app numbers the incoming file and its companion together, for example `Films (2).csv` and
`Films (2).metadata.json`.

### Upgrading from 0.14 or earlier

Keep `settings.conf` beside the executable to preserve your preferences. The upgrade deletes `ExampleFile.csv`
and `ReadMe.txt` from the program folder, even if you unpacked 0.14 and never ran it. **Rename these files
before starting 0.15 if you want to keep them.** Files with the same names inside collections are preserved.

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

## Usage

### 1. Clone Code and Run in Visual Studio

Clone the repository from GitHub:

```
git clone https://github.com/OskarKamil/WatchedFilmsWPF.git
```

- Open the cloned repository in Visual Studio.
- Build and run the project within Visual Studio.

### 2. First Time User: Download and Run the Executable

- Navigate to the Releases section on GitHub.
- Click on the latest release.
- Download the archive file.
- Extract the contents of the archive using a tool like 7-Zip.
- Open the extracted folder.
- Run the executable file (.exe). Note that you may need the .NET redistributable installed, but it is usually included
  by default on recent Windows systems.

### 3. Updating the Application

Open **Program Settings → Program updates** and select **Check for updates**. You can also enable **Check for updates
on startup**. When an update is available, the notification at the bottom of the window opens the same panel.

Choose **Stable** for everyday use. If a newer beta or preview is available, you can choose it separately for
testing. Select **View on GitHub** beside the version you want to read the release notes and download the update.
Close the app before replacing the program files. Keep `settings.conf` and any older collection or snapshot folders.
Run the app from a writable folder so it can save settings. If folder paths change on another computer, choose
the new locations in Program Settings.

## Contributing

Contributions are welcome! If you would like to contribute to this project, please fork the repository and submit a pull
request.

## License

This project is open source under the [MIT Licence](https://opensource.org/licenses/MIT). Feel free to use, modify, and
distribute this code as you see fit.
