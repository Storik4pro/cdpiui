using System.Xml.Linq;

namespace CDPIUI.AddOns.AppFilter;

public static class InstalledAppPath
{
    public static string? Resolve(string? target, string? packageDirectory, string appId)
    {
        if (!string.IsNullOrEmpty(target))
        {
            string path = Environment.ExpandEnvironmentVariables(target);
            if (IsExecutable(path)) return path;
        }

        // AppsFolder identifies each app in a package by the Id after the '!'.
        if (!string.IsNullOrEmpty(packageDirectory) && appId.Contains('!'))
        {
            string manifest = Path.Combine(packageDirectory, "AppxManifest.xml");
            if (!File.Exists(manifest)) return null;

            var root = XElement.Load(manifest);
            var ns = root.Name.Namespace;
            string id = appId[(appId.LastIndexOf('!') + 1)..];
            var app = root.Element(ns + "Applications")?.Elements(ns + "Application")
                .FirstOrDefault(element => string.Equals((string?)element.Attribute("Id"), id,
                    StringComparison.OrdinalIgnoreCase));
            if (app?.Attribute("Executable") is not { } executable) return null;
            string path = Path.Combine(packageDirectory, executable.Value);
            return IsExecutable(path) ? path : null;
        }

        // These shell entries have no shortcut target.
        return appId switch
        {
            "Microsoft.Windows.Explorer" => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"),
            "Microsoft.Windows.ControlPanel" => Path.Combine(Environment.SystemDirectory, "control.exe"),
            _ => null
        };
    }

    private static bool IsExecutable(string path) =>
        Path.IsPathFullyQualified(path) &&
        (path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
         path.EndsWith(".com", StringComparison.OrdinalIgnoreCase)) && File.Exists(path);
}
