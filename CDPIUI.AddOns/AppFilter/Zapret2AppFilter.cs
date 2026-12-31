using System.Text;
using System.Text.Json;
using CDPIUI.Core.ComponentServices.Helpers.Configuration;
using CDPIUI.Core.Store;
using CDPIUI.Core.Store.Data;
using CDPIUI.Core.Store.Database;
using CDPIUI.Shared.Basic;
using CDPIUI.Shared.Exceptions.Settings;

namespace CDPIUI.AddOns.AppFilter;

public sealed record AppFilterSettings(bool Enabled, bool ReplaceSiteLists, string[] Applications);

public static class Zapret2AppFilter
{
    public static readonly string ComponentId = HardcodedItemIds.ComponentIds[Components.Zapret2];
    public const string MinimumVersion = "1.0.9";
    private const string SettingsKey = "appFilter";

    public static bool IsSupported(DatabaseStoreItem? component)
    {
        if (component?.Id != ComponentId || string.IsNullOrWhiteSpace(component.CurrentVersion))
            return false;

        string version = component.CurrentVersion.Trim();
        if (version.StartsWith('v')) version = version[1..];
        // CompareVersionStrings also returns zero for unknown version formats.
        return (VersionHelper.IsVersionCorrect(version) || Semver.SemVersion.TryParse(version, out _))
            && VersionHelper.CompareVersionStrings(version, MinimumVersion) >= 0;
    }

    public static string? GetProcessName(string? input)
    {
        string path = input?.Trim() ?? string.Empty;
        if (path.Length >= 2 && path[0] == '"' && path[^1] == '"')
            path = path[1..^1];

        string name = Path.IsPathFullyQualified(path) ? Path.GetFileName(path) : path;
        if (string.IsNullOrWhiteSpace(name) ||
            name.StartsWith('@') || name.Contains(',') || name.Any(char.IsControl) ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return null;

        return name;
    }

    public static AppFilterSettings? Load(XMLSettingsService settings)
    {
        try
        {
            string? json = settings.GetValue<string>(["CONFIGS", ComponentId], SettingsKey,
                raiseExceptionIfNotExits: true);
            if (json != null && JsonSerializer.Deserialize<AppFilterSettings>(json) is { Applications: not null } saved)
                return saved;
        }
        catch (SettingNotFoundException) { }
        catch (JsonException) { }

        return null;
    }

    public static void Save(XMLSettingsService settings, AppFilterSettings filter)
    {
        // A single CONFIGS update also invalidates the tray's cached startup arguments.
        settings.SetValue(["CONFIGS", ComponentId], SettingsKey,
            JsonSerializer.Serialize(filter with { Applications = NormalizeApplications(filter) }));
    }

    private static string[] NormalizeApplications(AppFilterSettings filter)
    {
        string[] names = filter.Applications
            .Select(input => GetProcessName(input) ?? throw new ArgumentException("Invalid executable name."))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (filter.Enabled && names.Length == 0)
            throw new ArgumentException("Select at least one application.");
        return names;
    }

    public static string Apply(DatabaseStoreItem? component, string arguments, XMLSettingsService settings)
    {
        if (string.IsNullOrWhiteSpace(arguments) || !IsSupported(component))
            return arguments;

        var filter = Load(settings);
        if (filter?.Enabled != true) return arguments;

        string[] names = NormalizeApplications(filter);
        string list = "cdpiui";
        while (arguments.Contains(list + ":", StringComparison.OrdinalIgnoreCase))
            list += "_";

        if (filter.ReplaceSiteLists)
            arguments = RemoveSiteLists(arguments);

        // Winws2 ORs repeated --filter-applist values. Two empty profiles instead
        // stop other and unknown processes before any preset profile can match.
        string value = ConfigCommandLine.Quote($"{list}:{string.Join(',', names)}");
        return $"--applist={value} --filter-applist={list} --filter-applist-neg --new " +
               $"--filter-app-status=unknown --new {arguments}";
    }

    private static string RemoveSiteLists(string arguments)
    {
        var result = new StringBuilder(arguments);
        foreach (var option in ConfigCommandLine.ParseOptions(arguments).Reverse())
        {
            if (option.Name is "--hostlist" or "--ipset" ||
                option.Name.StartsWith("--hostlist-", StringComparison.Ordinal) ||
                option.Name.StartsWith("--ipset-", StringComparison.Ordinal))
                result.Remove(option.SourceIndex, option.SourceLength);
        }
        return result.ToString().Trim();
    }
}
