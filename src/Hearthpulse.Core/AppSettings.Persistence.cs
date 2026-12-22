using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace Hearthpulse.Core;

/// <summary>Reading settings.json with retries and salvage, and saving it atomically (unreadable files are kept aside).</summary>
public sealed partial class AppSettings
{
    public static AppSettings Load() => Load(AppPaths.Settings);

    /// <summary>Reads a specific file without changing the process-wide data folder.</summary>
    internal static AppSettings Load(string path) => Load(path, RetryPause);

    /// <summary>
    /// <see cref="Load(string)"/> with the pause between read attempts given: tests release a held file there instead
    /// of racing a timer.
    /// </summary>
    internal static AppSettings Load(string path, Action retryPause)
    {
        string? unpreserved = null;
        try
        {
            if (File.Exists(path))
            {
                var read = FromJson(ReadWithRetry(path, retryPause));
                read.MigrateProfileUpload();
                return read;
            }
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Diag.Error("Settings unreadable, using defaults", ex);
            if (!PreserveUnreadable(path))
            {
                unpreserved = path;
            }
            else if (ex is JsonException && Salvage(path) is { } salvaged)
            {
                salvaged.MigrateProfileUpload();
                return salvaged;
            }
        }

        var fresh = new AppSettings { _unpreservedFile = unpreserved };
        fresh.Migrate();
        // A new install: sending is on (once signed in), no question first.
        fresh.ProfileUploadConsentVersion = CurrentProfileUploadConsent;
        return fresh;
    }

    private const int CurrentProfileUploadConsent = 2;

    /// <summary>
    /// The one-time move to sending on by default (owner, 2026-12-17; docs/profile-upload.md "When games are sent"). Only
    /// a switch the player turned off stays off. Before the opt-in beta (version 0) the switch was on by default, so off
    /// there is the player's choice. In the opt-in beta (version 1) off was the default and "Not now" on the question
    /// card kept it: neither counts as a choice, so it turns on (a beta tester who switched it off by hand cannot be told
    /// apart from "Not now" and turns on too). Runs once per file.
    /// </summary>
    internal void MigrateProfileUpload()
    {
        var before = ProfileUploadConsentVersion;
        if (before >= CurrentProfileUploadConsent)
        {
            return;
        }

        ProfileUploadConsentVersion = CurrentProfileUploadConsent;
        if (UploadGamesToProfile)
        {
            return;
        }

        if (before == 0)
        {
            Diag.Info("settings: sending games to the profile was turned off in Settings and stays off");
            return;
        }

        UploadGamesToProfile = true;
        Diag.Info("settings: sending games to the profile is on by default now; off from the opt-in beta turns on");
    }

    /// <summary>
    /// The file's text. A file another program holds for a moment (an antivirus scan, a cloud sync) is read again for up
    /// to a second before it counts as unreadable: defaults would otherwise be saved over it later.
    /// </summary>
    private static string ReadWithRetry(string path, Action retryPause)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return File.ReadAllText(path);
            }
            catch (IOException) when (attempt < 10 && File.Exists(path))
            {
                retryPause();
            }
        }
    }

    private static void RetryPause() => Thread.Sleep(100);

    /// <summary>
    /// Keeps every setting of a file that failed to load except the values that cannot be read (a null number, an enum
    /// name from another version...): one bad value must not reset the overlay layout, the pool id and the rest. Null
    /// when the file is not a JSON object at all.
    /// </summary>
    private static AppSettings? Salvage(string path)
    {
        try
        {
            if (JsonNode.Parse(File.ReadAllText(path)) is not JsonObject file)
            {
                return null;
            }

            var kept = new JsonObject();
            foreach (var (name, value) in file)
            {
                var one = new JsonObject { [name] = value?.DeepClone() };
                try
                {
                    JsonSerializer.Deserialize<AppSettings>(one.ToJsonString(), Json);
                    kept[name] = value?.DeepClone();
                }
                catch (JsonException)
                {
                    Diag.Info($"Setting {name} unreadable, using its default");
                }
            }

            return FromJson(kept.ToJsonString());
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // Nothing could be kept: the caller goes on with defaults. The type only, the message may name the file's path.
            Diag.Info($"Settings: nothing salvaged from the unreadable file ({ex.GetType().Name}), using defaults");
            return null;
        }
    }

    public void Save() => Save(AppPaths.Settings);

    private readonly Lock _saveGate = new();

    /// <summary>Persist before granting a delivery identity; callers must handle storage failure.</summary>
    public void SaveRequired() => SaveRequired(AppPaths.Settings);

    internal void Save(string path)
    {
        try { SaveRequired(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Diag.Error("Settings not saved", ex);
        }
    }

    internal void SaveRequired(string path)
    {
        lock (_saveGate)
        {
            // If recovery could not make a diagnostic copy, preserve it before permitting another write.
            if (_unpreservedFile is { } unreadable)
            {
                if (!PreserveUnreadable(unreadable)) throw new IOException("Settings preservation is unavailable.");
                _unpreservedFile = null;
            }

            var content = System.Text.Encoding.UTF8.GetBytes(ToJson());
            if (Holds(path, content))
            {
                return;
            }

            var temp = path + ".tmp";
            using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                file.Write(content);
                file.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
        }
    }

    /// <summary>Whether the file is these bytes already: the app saves at every start and exit, mostly nothing new.</summary>
    private static bool Holds(string path, byte[] content)
    {
        try
        {
            var file = new FileInfo(path);
            return file.Exists && file.Length == content.Length && content.AsSpan().SequenceEqual(File.ReadAllBytes(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Held by another program: saved the usual way, which reports it.
            return false;
        }
    }

    private static bool PreserveUnreadable(string path)
    {
        try
        {
            var backup = path + ".invalid";
            if (File.Exists(backup)) backup += "." + Guid.NewGuid().ToString("N");
            File.Copy(path, backup, overwrite: false);
            Diag.Info($"Unreadable settings preserved at {backup}");
            return true;
        }
        catch (FileNotFoundException)
        {
            // The original was removed since the read failed; there is no longer anything to overwrite.
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Diag.Error("Unreadable settings could not be preserved; saving is paused", ex);
            return false;
        }
    }
}
