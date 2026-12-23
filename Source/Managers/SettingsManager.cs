using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace WatchedFilmsTracker.Source.Managers;

public enum NewFileJsonPreference
{
    Yes,
    No,
    AskEachTime
}

public enum SidebarTab
{
    FileInformation,
    ProgramSettings,
    FilePreferences
}

/// <summary>
///     Manages application settings.
///     <br />
///     When adding a new setting:
///     1. Create a property with desired type and name.
///     1.1 Create a get with type. Parse if non-string, and access to settings dictionary with desired key string.
///     1.2 Use snake_case style for the key - All letters are lowercase. Words are separated by underscores (_).
///     1.2 Create a set that will save into dictionary under the same key string, and assign value.ToString().
///     <br />
///     Example bool (non-string):
///     public static bool AutoSave
///     {
///     get => bool.Parse(settings["auto_save"]);
///     set => settings["auto_save"] = value.ToString();
///     }
///     <br />
///     Example string:
///     public static string LastPath
///     {
///     get => settings["last_path"];
///     set => settings["last_path"] = value;
///     }
///     <br />
///     2. Add default value into LoadDefaultSettings() method using a setter.
///     <br />
///     Example:
///     AutoSave = false;
///     <br />
///     3 Add case "keyString" : to the LoadSettingsFromConfigFile() method under specific return type comment.
///     <br />
///     Example:
///     STRING
///     case "last_path":
///     case "new_setting":
/// </summary>
public static class SettingsManager
{
    public const double MinimumWindowWidth = 860;
    private const int DefaultSnapshotsPerFile = 5;
    private static Dictionary<string, string> Settings = new();
    private static string ConfigFilepath => Path.Combine(AppContext.BaseDirectory, "settings.conf");

    public static NewFileJsonPreference JsonForNewFiles
    {
        get => Settings.TryGetValue("json_for_new_files", out string? value) &&
               Enum.TryParse(value, out NewFileJsonPreference preference) && Enum.IsDefined(preference)
            ? preference
            : NewFileJsonPreference.AskEachTime;
        set => Settings["json_for_new_files"] = value.ToString();
    }

    public static bool AutoSave
    {
        get => bool.Parse(Settings["auto_save"]);
        set => Settings["auto_save"] = value.ToString();
    }

    public static bool FileSnapshotsEnabled
    {
        get => !Settings.TryGetValue("file_snapshots_enabled", out string? value) || bool.Parse(value);
        set => Settings["file_snapshots_enabled"] = value.ToString();
    }

    public static string CollectionsFolder
    {
        get => Settings.GetValueOrDefault("collections_folder", string.Empty);
        set => Settings["collections_folder"] = value;
    }

    // Empty means the location follows the collections folder, including on first setup.
    public static string CustomSnapshotsFolder
    {
        get => Settings.GetValueOrDefault("custom_snapshots_folder", string.Empty);
        set => Settings["custom_snapshots_folder"] = value;
    }

    public static int SnapshotsPerFile
    {
        get => Settings.TryGetValue("snapshots_per_file", out string? value)
            ? int.Parse(value, CultureInfo.InvariantCulture)
            : DefaultSnapshotsPerFile;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
            Settings["snapshots_per_file"] = value.ToString(CultureInfo.InvariantCulture);
        }
    }

    public static bool CheckUpdateOnStartup
    {
        get => bool.Parse(Settings["check_update_on_startup"]);
        set => Settings["check_update_on_startup"] = value.ToString();
    }

    public static bool RestorePreviousSession
    {
        get => Settings.TryGetValue("restore_previous_session", out string? value) &&
               bool.TryParse(value, out bool enabled) && enabled;
        set => Settings["restore_previous_session"] = value.ToString();
    }

    // Retain the former API while migrating its config key on load.
    public static bool ReopenLastFile
    {
        get => RestorePreviousSession;
        set => RestorePreviousSession = value;
    }

    /// <summary>
    ///     Saved tabs in their previous order. An absent list migrates the old last-file
    ///     setting; an explicit empty list represents a session with no saved files.
    /// </summary>
    public static IReadOnlyList<string>? SessionFilePaths
    {
        get
        {
            if (!Settings.TryGetValue("session_file_paths", out string? value))
                return NormalizeSessionPaths([LastPath]);

            try
            {
                return NormalizeSessionPaths(JsonSerializer.Deserialize<string[]>(value) ?? Array.Empty<string>());
            }
            catch (JsonException exception)
            {
                Debug.WriteLine($"Invalid session file list: {exception.Message}");
                return Array.Empty<string>();
            }
        }
        set => Settings["session_file_paths"] = JsonSerializer.Serialize(
            NormalizeSessionPaths(value ?? Array.Empty<string>()));
    }

    public static string ActiveSessionFilePath
    {
        get => Settings.TryGetValue("active_session_file_path", out string? value) ? value : LastPath;
        set => Settings["active_session_file_path"] =
            NormalizeSessionPaths([value]).FirstOrDefault() ?? string.Empty;
    }

    public static SidebarTab SelectedSidebarTab
    {
        get => Enum.Parse<SidebarTab>(Settings["selected_sidebar_tab"]);
        set => Settings["selected_sidebar_tab"] = value.ToString();
    }

    public static bool CollectionStatisticsExpanded
    {
        get => bool.Parse(Settings["collection_statistics_expanded"]);
        set => Settings["collection_statistics_expanded"] = value.ToString();
    }

    public static string LastPath
    {
        get => Settings["last_path"];
        set => Settings["last_path"] = value;
    }

    public static bool ScrollLastPosition
    {
        get => bool.Parse(Settings["scroll_last_position"]);
        set => Settings["scroll_last_position"] = value.ToString();
    }

    public static double WindowHeight
    {
        get => double.Parse(Settings["window_height"], CultureInfo.InvariantCulture);
        set => Settings["window_height"] = value.ToString(CultureInfo.InvariantCulture);
    }

    public static double WindowLeft
    {
        get => double.Parse(Settings["window_left"], CultureInfo.InvariantCulture);
        set => Settings["window_left"] = value.ToString(CultureInfo.InvariantCulture);
    }

    public static double WindowTop
    {
        get => double.Parse(Settings["window_top"], CultureInfo.InvariantCulture);
        set => Settings["window_top"] = value.ToString(CultureInfo.InvariantCulture);
    }

    public static double WindowWidth
    {
        get => double.Parse(Settings["window_width"], CultureInfo.InvariantCulture);
        set => Settings["window_width"] = value.ToString(CultureInfo.InvariantCulture);
    }

    internal static bool TrySetSnapshotsPerFile(string text)
    {
        if (!int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int count) || count < 1)
            return false;

        SnapshotsPerFile = count;
        return true;
    }

    public static void LoadDefaultSettings()
    {
        Settings.Clear();
        Settings["program_version"] = ProgramInformation.Version;
        AutoSave = false;
        CollectionsFolder = string.Empty;
        CustomSnapshotsFolder = string.Empty;
        FileSnapshotsEnabled = true;
        SnapshotsPerFile = DefaultSnapshotsPerFile;
        CheckUpdateOnStartup = false;
        RestorePreviousSession = true;
        JsonForNewFiles = NewFileJsonPreference.AskEachTime;
        SelectedSidebarTab = SidebarTab.FileInformation;
        CollectionStatisticsExpanded = true;
        LastPath = "";
        ScrollLastPosition = true;
        WindowHeight = 700.0;
        WindowLeft = 45.0;
        WindowTop = 45.0;
        WindowWidth = 1024.0;
    }

    /// <returns>A warning if an upgrade needs to be retried on the next launch.</returns>
    public static string? LoadSettingsFromConfigFile()
    {
        if (File.Exists(ConfigFilepath))
        {
            var lines = File.ReadAllLines(ConfigFilepath);
            string? previousVersion = null;
            bool? legacyReopenLastFile = null;
            bool hasRestorePreference = false;
            foreach (var line in lines)
            {
                // Split into two parts only, at the first occurrence of '='
                var parts = line.Split(['='], 2);
                if (parts.Length == 2)
                {
                    var key = CleanKey(parts[0]);
                    var value = parts[1].Trim();

                    switch (key)
                    {
                        case "program_version":
                            previousVersion = value;
                            break;

                        case "restore_previous_session":
                            if (bool.TryParse(value, out bool restoreSession))
                            {
                                RestorePreviousSession = restoreSession;
                                hasRestorePreference = true;
                            }
                            else
                            {
                                Debug.WriteLine($"Invalid bool value for {key}: {value}");
                            }

                            break;

                        case "reopen_last_file":
                            if (bool.TryParse(value, out bool reopenLastFile))
                                legacyReopenLastFile = reopenLastFile;
                            else
                                Debug.WriteLine($"Invalid bool value for {key}: {value}");
                            break;

                        case "session_file_paths":
                            // Preserve the key even if malformed: never revive a stale
                            // legacy last_path when an explicit session list is present.
                            Settings[key] = value;
                            SessionFilePaths = SessionFilePaths;
                            break;

                        case "active_session_file_path":
                            ActiveSessionFilePath = value;
                            break;

                        case "json_for_new_files":
                            if (Enum.TryParse(value, true, out NewFileJsonPreference preference) &&
                                Enum.IsDefined(preference))
                                JsonForNewFiles = preference;
                            else
                                Debug.WriteLine($"Invalid JSON preference for {key}: {value}");
                            break;

                        case "selected_sidebar_tab":
                            value = value switch
                            {
                                "Settings" => nameof(SidebarTab.ProgramSettings),
                                "TableStructure" => nameof(SidebarTab.FilePreferences),
                                _ => value
                            };
                            if (Enum.TryParse(value, true, out SidebarTab tab) && Enum.IsDefined(tab))
                                SelectedSidebarTab = tab;
                            else
                                Debug.WriteLine($"Invalid sidebar tab for {key}: {value}");
                            break;

                        case "snapshots_per_file":
                            if (!TrySetSnapshotsPerFile(value))
                                Debug.WriteLine($"Invalid snapshot count for {key}: {value}");
                            break;

                        // DOUBLE
                        case "window_height":
                        case "window_left":
                        case "window_top":
                        case "window_width":
                            // 0.14 wrote window dimensions using the local decimal separator.
                            if (double.TryParse(value.Replace(',', '.'), NumberStyles.Float,
                                    CultureInfo.InvariantCulture, out double dimension) && double.IsFinite(dimension))
                                Settings[key] = dimension.ToString(CultureInfo.InvariantCulture);
                            else
                                Debug.WriteLine($"Invalid double value for {key}: {value}");
                            break;

                        // BOOL
                        case "auto_save":
                        case "file_snapshots_enabled":
                        case "check_update_on_startup":
                        case "collection_statistics_expanded":
                        case "scroll_last_position":
                            if (bool.TryParse(value, out _))
                                Settings[key] = value; // Save as string anyway
                            else
                                Debug.WriteLine($"Invalid bool value for {key}: {value}");
                            break;

                        case "collections_folder":
                        case "custom_snapshots_folder":
                            if (Path.IsPathFullyQualified(value))
                                try
                                {
                                    Settings[key] = Path.TrimEndingDirectorySeparator(Path.GetFullPath(value));
                                }
                                catch (Exception exception) when (exception is ArgumentException or IOException
                                                                      or NotSupportedException)
                                {
                                    Debug.WriteLine($"Invalid folder for {key}: {exception.Message}");
                                }

                            break;

                        // STRING
                        case "last_path":
                            Settings[key] = value; // Directly save the string
                            break;

                        default:
                            Debug.WriteLine($"Unknown setting: {key}");
                            break;
                    }
                }
            }

            if (!hasRestorePreference && legacyReopenLastFile.HasValue)
                RestorePreviousSession = legacyReopenLastFile.Value;

            if (ProgramMigration.NeedsUpgrade(previousVersion))
            {
                var original = new Dictionary<string, string>(Settings);
                try
                {
                    ProgramMigration.MigrateTo015();
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // Saving preferences or closing the window must not mark a failed migration complete.
                    Settings = original;
                    Settings["program_version"] = previousVersion ?? string.Empty;
                    return $"Could not finish upgrading the program files. The upgrade will be retried " +
                           $"on the next startup.\n\n{exception.Message}";
                }
            }
        }

        return null;
    }

    public static void SaveToConfFile()
    {
        var lines = new List<string>
        {
            $"Generated by WatchedFilmsTracker on {DateTime.Now}",
            string.Empty
        };
        foreach (var kvp in Settings) lines.Add($"{kvp.Key} = {kvp.Value}");
        string temporary = ConfigFilepath + $".{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllLines(temporary, lines);
            File.Move(temporary, ConfigFilepath, true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    private static string CleanKey(string key)
    {
        // 0.14 used PascalCase keys such as LastPath and CheckUpdateOnStartup.
        return JsonNamingPolicy.SnakeCaseLower.ConvertName(key.Trim());
    }

    private static IReadOnlyList<string> NormalizeSessionPaths(IEnumerable<string> paths)
    {
        var normalized = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in paths)
        {
            if (string.IsNullOrWhiteSpace(path))
                continue;

            try
            {
                string fullPath = Path.GetFullPath(path);
                if (seen.Add(fullPath))
                    normalized.Add(fullPath);
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException
                                                  or PathTooLongException)
            {
                Debug.WriteLine($"Invalid session path: {exception.Message}");
            }
        }

        return normalized.ToArray();
    }
}