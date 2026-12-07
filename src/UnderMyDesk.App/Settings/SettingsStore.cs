using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace UnderMyDesk.App.Settings;

public static class SettingsStore
{
    static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    // Settable for the smoke tests only, so they never touch the real data folder.
    public static string DataFolder { get; internal set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "UnderMyDesk");

    public const string DbFileName = "undermydesk.db";

    internal static string SettingsPath => Path.Combine(DataFolder, "settings.json");

    internal static string DbPath => Path.Combine(DataFolder, DbFileName);

    /// <summary>A settings file that could not be read is moved here, so the next save does not overwrite it.</summary>
    internal static string BadSettingsPath => SettingsPath + ".bad";

    /// <summary>
    /// Returns defaults when the file is missing or cannot be read. A file that is not valid settings JSON is first
    /// moved to settings.json.bad.
    /// </summary>
    public static AppSettings Load()
    {
        string json;
        try
        {
            if (!File.Exists(SettingsPath))
                return new AppSettings();
            json = File.ReadAllText(SettingsPath);
        }
        catch (Exception ex)
        {
            Log.Write($"settings unreadable, using defaults: {ex.Message}");
            return new AppSettings();
        }
        try
        {
            var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions)
                ?? throw new JsonException("the file holds null");
            // "Pads": null or "Units": null in the file.
            settings.Pads ??= [];
            // A hand-edited file can list a pad twice; the first entry wins.
            settings.Pads = settings.Pads.DistinctBy(p => p.Address).ToArray();
            settings.Units ??= new AppSettings().Units;
            settings.ExperimentalOn ??= [];
            return settings;
        }
        catch (JsonException ex)
        {
            Log.Write($"settings invalid, using defaults: {ex.Message}");
            try
            {
                File.Move(SettingsPath, BadSettingsPath, overwrite: true);
                Log.Write($"moved the invalid settings to {BadSettingsPath}");
            }
            catch (Exception moveEx)
            {
                Log.Write($"moving the invalid settings failed: {moveEx.Message}");
            }
            return new AppSettings();
        }
    }

    /// <summary>
    /// Set while a backup is restored: the restored settings file must not be overwritten by this run, which then
    /// restarts.
    /// </summary>
    internal static bool Frozen { get; set; }

    public static void Save(AppSettings settings)
    {
        if (Frozen)
            return;
        Directory.CreateDirectory(DataFolder);
        var temp = SettingsPath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, JsonOptions));
        File.Move(temp, SettingsPath, overwrite: true);
    }

    /// <summary>Saves and logs a failure instead of throwing. Returns false when saving failed.</summary>
    public static bool TrySave(AppSettings settings)
    {
        try
        {
            Save(settings);
            return true;
        }
        catch (Exception ex)
        {
            Log.Write($"saving settings failed: {ex}");
            return false;
        }
    }
}
