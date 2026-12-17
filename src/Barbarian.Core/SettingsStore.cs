using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace Barbarian.Core;

public sealed class SettingsStore
{
    private sealed record SettingsDocument(int SchemaVersion, UserSettings Settings);

    private sealed class RunModeConverter : JsonConverter<BariOperation>
    {
        public override BariOperation Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var name = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
            reader.Skip();
            return name?.ToUpperInvariant() switch
            {
                "REBUILD" => BariOperation.Rebuild,
                "PACK" => BariOperation.Pack,
                _ => BariOperation.Build
            };
        }

        public override void Write(Utf8JsonWriter writer, BariOperation value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.ToString());
    }

    private const int CurrentSchemaVersion = 1;

    private static readonly JsonSerializerOptions serializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { ConfigureSettingsSerialization } },
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) }
    };

    private static readonly ConcurrentDictionary<string, object> locks = new(StringComparer.OrdinalIgnoreCase);

    private readonly string path;
    private readonly string backupPath;
    private readonly object sync;

    public string DataDirectory { get; }

    public string? LoadError { get; private set; }

    public SettingsStore()
        : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Barbarian", "UserData"))
    {
    }

    public SettingsStore(string dataDirectory)
    {
        DataDirectory = Path.GetFullPath(dataDirectory);
        path = Path.Combine(DataDirectory, "settings.json");
        backupPath = path + ".bak";
        sync = locks.GetOrAdd(path, static _ => new object());
    }

    public UserSettings Load()
    {
        lock (sync)
        {
            LoadError = null;
            var primary = Read(path, out var error);
            if (primary is not null && primary.SchemaVersion <= CurrentSchemaVersion)
            {
                return Normalize(primary.Settings);
            }

            LoadError = primary is null
                ? error
                : $"Settings schema {primary.SchemaVersion} requires a newer version of Barbarian.";
            var backup = Read(backupPath, out var backupError);
            LoadError ??= backupError;
            return backup is not null && backup.SchemaVersion <= CurrentSchemaVersion
                ? Normalize(backup.Settings)
                : new UserSettings();
        }
    }

    public void Save(UserSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        lock (sync)
        {
            var primary = Read(path, out _);
            if (primary is not null && primary.SchemaVersion > CurrentSchemaVersion)
            {
                throw new IOException($"Settings schema {primary.SchemaVersion} requires a newer version of Barbarian.");
            }

            Directory.CreateDirectory(DataDirectory);
            var candidatePath = Path.Combine(DataDirectory, $".settings-{Guid.NewGuid():N}.tmp");
            try
            {
                using (var candidate = new FileStream(candidatePath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(candidate, new SettingsDocument(CurrentSchemaVersion, settings), serializerOptions);
                    candidate.Flush(flushToDisk: true);
                }

                if (File.Exists(path))
                {
                    File.Replace(candidatePath, path, primary is null ? null : backupPath);
                }
                else
                {
                    File.Move(candidatePath, path);
                }
            }
            finally
            {
                File.Delete(candidatePath);
            }
        }
    }

    private static void ConfigureSettingsSerialization(JsonTypeInfo typeInfo)
    {
        if (typeInfo.Type == typeof(BuildSettings))
        {
            // The old per-profile operation is superseded by the global run mode.
            typeInfo.Properties.Remove(typeInfo.Properties.Single(property => property.Name == "operation"));
        }
        else if (typeInfo.Type == typeof(UserSettings))
        {
            typeInfo.Properties.Single(property => property.Name == "runMode").CustomConverter = new RunModeConverter();
        }
    }

    private static SettingsDocument? Read(string file, out string? error)
    {
        error = null;
        try
        {
            using var stream = File.OpenRead(file);
            using var document = JsonDocument.Parse(stream);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new JsonException("The settings document must be an object.");
            }

            if (document.RootElement.TryGetProperty("schemaVersion", out var version) &&
                version.GetInt32() > CurrentSchemaVersion)
            {
                return new SettingsDocument(version.GetInt32(), new UserSettings());
            }

            var settings = document.RootElement.Deserialize<SettingsDocument>(serializerOptions);
            return settings is { Settings: { }, SchemaVersion: > 0 }
                ? settings
                : throw new JsonException("The settings document is incomplete.");
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or
                                           InvalidOperationException or FormatException)
        {
            error = exception.Message;
            return null;
        }
    }

    private static UserSettings Normalize(UserSettings settings)
    {
        settings.BariPath ??= "";
        settings.WorkingSettings ??= new BuildSettings();
        settings.GitClient ??= new GitClientSettings();
        if (settings.GitClient.Arguments is null)
        {
            settings.GitClient = settings.GitClient with { Arguments = ["{worktree}"] };
        }
        settings.Repositories ??= [];
        settings.Profiles ??= [];
        settings.Repositories.RemoveAll(item => item is null || string.IsNullOrWhiteSpace(item.Root));
        settings.Profiles.RemoveAll(item => item is null || item.Settings is null || string.IsNullOrWhiteSpace(item.Name));
        if (settings.FontSize is not (12 or 14 or 16 or 18))
        {
            settings.FontSize = 14;
        }
        if (settings.VisibleProfiles < 1)
        {
            settings.VisibleProfiles = UserSettings.DefaultVisibleProfiles;
        }
        else if (settings.VisibleProfiles > UserSettings.MaxVisibleProfiles)
        {
            settings.VisibleProfiles = UserSettings.MaxVisibleProfiles;
        }
        if (!Enum.IsDefined(settings.Background))
        {
            settings.Background = BackgroundImage.Highlands;
        }

        return settings;
    }
}
