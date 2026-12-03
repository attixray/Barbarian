using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Barbarian.Core;

/// <summary>Reads saved build profiles from a CsaBari settings file.</summary>
public static partial class CsaBariProfileImporter
{
    private static readonly HashSet<XName> presetFields =
    [
        "ImagePath", "Name", "Repository", "Output", "Products", "BuildMode", "Goal", "X86",
        "LoadSolution", "LoadFolder", "SoftClean", "DeleteBuildFolders", "Verbose"
    ];

    /// <summary>Builds an import preview without changing the source file or existing profiles.</summary>
    public static CsaBariProfileImportResult Import(string settingsPath, IEnumerable<BuildProfile> existingProfiles)
    {
        ArgumentNullException.ThrowIfNull(existingProfiles);

        using var stream = File.OpenRead(settingsPath);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = 16 * 1024 * 1024
        });
        var root = XDocument.Load(reader).Root;
        if (root?.Name != "Settings" || root.Elements("Presets").Skip(1).Any())
        {
            throw new InvalidDataException("This file is not a CsaBari settings document.");
        }

        var current = existingProfiles.ToList();
        var names = current.Select(profile => profile.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var ids = current.Select(profile => profile.Id).ToHashSet();
        var added = new List<BuildProfile>();
        var skipped = new List<CsaBariProfileImportIssue>();
        var warnings = new List<CsaBariProfileImportWarning>();
        var duplicateCount = 0;

        foreach (var preset in root.Element("Presets")?.Elements() ?? [])
        {
            var name = (Text(preset, "Name") ?? XmlConvert.DecodeName(preset.Name.LocalName)).Trim();
            var buildMode = Text(preset, "BuildMode");
            if (name.Length == 0 || name.Any(char.IsControl))
            {
                skipped.Add(new CsaBariProfileImportIssue(preset.Name.LocalName, CsaBariProfileSkipReason.InvalidProfile, buildMode));
                continue;
            }

            var skipReason = ReadSettings(preset, buildMode, out var settings);
            if (skipReason is { } reason)
            {
                skipped.Add(new CsaBariProfileImportIssue(name, reason, buildMode));
                continue;
            }

            // Older versions stored empty target fields for Clean. Keep that identity when reimporting.
            var identitySettings = settings.Operation == BariOperation.Clean
                ? settings with { Product = "", Goal = "" }
                : settings;
            var id = CreateProfileId(name, identitySettings);
            if (ids.Contains(id) || current.Any(profile =>
                string.Equals(profile.Name.Trim(), name, StringComparison.OrdinalIgnoreCase) &&
                profile.Settings.ProfileEquals(settings)))
            {
                duplicateCount++;
                continue;
            }

            var profile = new BuildProfile(id, ReserveName(name, names), settings.AsProfile());
            added.Add(profile);
            current.Add(profile);
            ids.Add(id);
            AddWarnings(preset, profile, settings.Operation, warnings);
        }

        return new CsaBariProfileImportResult(added.AsReadOnly(), duplicateCount, skipped.AsReadOnly(), warnings.AsReadOnly());
    }

    private static CsaBariProfileSkipReason? ReadSettings(XElement preset, string? buildMode, out BuildSettings settings)
    {
        settings = new BuildSettings();
        var productsElement = preset.Element("Products");
        if (preset.Name.Namespace != XNamespace.None || string.IsNullOrEmpty(buildMode) ||
            preset.Elements().GroupBy(field => field.Name).Any(group => !presetFields.Contains(group.Key) || group.Count() != 1) ||
            preset.Elements().Any(field => field.Name != "Products" && field.HasElements) ||
            productsElement is null || productsElement.Elements().Any(product => product.Name != "string" || product.HasElements) ||
            !TryReadBoolean(preset, "X86", out var x86) ||
            !TryReadBoolean(preset, "Verbose", out var verbose) ||
            !TryReadBoolean(preset, "SoftClean", out var softClean) ||
            !TryReadBoolean(preset, "LoadSolution", out var loadSolution) ||
            !TryReadBoolean(preset, "LoadFolder", out _) ||
            !TryReadBoolean(preset, "DeleteBuildFolders", out var deleteBuildFolders))
        {
            return CsaBariProfileSkipReason.InvalidProfile;
        }

        BariOperation? operation = buildMode switch
        {
            "VS" => BariOperation.GenerateSolution,
            "BuildDebug" or "BuildRelease" => BariOperation.Build,
            "RebuildDebug" or "RebuildRelease" => BariOperation.Rebuild,
            "PackRebuild" => BariOperation.Pack,
            "Clean" => BariOperation.Clean,
            _ => null
        };
        if (operation is null)
        {
            return CsaBariProfileSkipReason.UnsupportedOperation;
        }

        if (deleteBuildFolders)
        {
            return CsaBariProfileSkipReason.DeleteBuildFolders;
        }

        var products = productsElement.Elements("string").Select(element => element.Value.Trim()).ToArray();
        if (products.Length > 1)
        {
            return CsaBariProfileSkipReason.MultipleProducts;
        }

        var goal = Text(preset, "Goal") ?? "-";
        if (products.Length != 1 || !BariName().IsMatch(products[0]) ||
            (goal != "-" && (operation == BariOperation.Clean || !BariName().IsMatch(goal))))
        {
            return CsaBariProfileSkipReason.InvalidProfile;
        }

        var product = products[0];
        settings = new BuildSettings
        {
            Product = product,
            Goal = goal == "-" ? DefaultGoal(buildMode, product, x86) : goal,
            Operation = operation.Value,
            Logging = verbose ? BariLogging.Verbose : BariLogging.Normal,
            SoftClean = softClean && operation is BariOperation.Rebuild or BariOperation.Pack or BariOperation.Clean,
            OpenSolution = loadSolution && operation == BariOperation.GenerateSolution
        };
        return null;
    }

    private static string DefaultGoal(string buildMode, string product, bool x86)
    {
        var prefix = product.Contains("viewer", StringComparison.Ordinal) ? "viewer-"
            : product.Contains("spcAll", StringComparison.Ordinal) ? "spc-all-" : "";
        var configuration = buildMode is "BuildRelease" or "RebuildRelease" or "PackRebuild" ? "release" : "debug";
        return prefix + configuration + (x86 ? "-x86" : "-x64");
    }

    private static void AddWarnings(
        XElement preset, BuildProfile profile, BariOperation sourceOperation, List<CsaBariProfileImportWarning> warnings)
    {
        if (!string.IsNullOrEmpty(Text(preset, "Output")))
        {
            warnings.Add(new CsaBariProfileImportWarning(profile.Name, CsaBariProfileWarningReason.OutputCopy));
        }

        if (TryReadBoolean(preset, "LoadFolder", out var loadFolder) && loadFolder)
        {
            warnings.Add(new CsaBariProfileImportWarning(profile.Name, CsaBariProfileWarningReason.OpenFolder));
        }

        if (sourceOperation != BariOperation.GenerateSolution &&
            TryReadBoolean(preset, "LoadSolution", out var loadSolution) && loadSolution)
        {
            warnings.Add(new CsaBariProfileImportWarning(profile.Name, CsaBariProfileWarningReason.OpenSolution));
        }
    }

    private static string? Text(XElement element, string name) => (string?)element.Element(name)?.Value.Trim();

    private static bool TryReadBoolean(XElement preset, string name, out bool value)
    {
        var text = Text(preset, name);
        value = text is "true" or "1";
        return value || text is null or "false" or "0";
    }

    private static string ReserveName(string name, HashSet<string> names)
    {
        var candidate = name;
        for (var suffix = 1; !names.Add(candidate); suffix++)
        {
            candidate = suffix == 1 ? $"{name} (CsaBari)" : $"{name} (CsaBari {suffix})";
        }

        return candidate;
    }

    private static Guid CreateProfileId(string name, BuildSettings settings)
    {
        // Keep the source identity when the displayed name needs a suffix or the user later renames the profile.
        var identity = string.Join('\0', "CsaBari", name.ToUpperInvariant(), settings.Product, settings.Goal,
            settings.Operation.ToString(), settings.Logging.ToString(), settings.SoftClean.ToString(), settings.OpenSolution.ToString());
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(identity));
        return new Guid(hash.AsSpan(0, 16));
    }

    [GeneratedRegex(@"\A[a-zA-Z0-9_][a-zA-Z0-9_.-]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex BariName();
}