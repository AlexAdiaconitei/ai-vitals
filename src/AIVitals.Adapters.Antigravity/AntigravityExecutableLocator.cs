using System.Text.RegularExpressions;

namespace AIVitals.Adapters.Antigravity;

internal static partial class AntigravityExecutableLocator
{
    public static readonly Version MinimumSupportedVersion = new(1, 1, 11);
    public static readonly Version UsageSubcommandVersion = new(1, 5, 22);

    public static string? ResolveExecutable(string? configuredPath = null)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            var fullPath = Path.GetFullPath(configuredPath);
            return File.Exists(fullPath) ? fullPath : null;
        }

        var searchDirectories = new List<string>();
        var pathVariable = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        searchDirectories.AddRange(pathVariable
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(entry => entry.Trim('"')));

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(localAppData))
            searchDirectories.Add(Path.Combine(localAppData, "agy", "bin"));

        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(userProfile))
        {
            searchDirectories.Add(Path.Combine(userProfile, "AppData", "Local", "agy", "bin"));
            searchDirectories.Add(Path.Combine(userProfile, ".local", "bin"));
        }

        string[] candidateNames = OperatingSystem.IsWindows()
            ? ["agy.exe", "agy.cmd", "agy"]
            : ["agy"];

        foreach (var directory in searchDirectories.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(directory)) continue;
            foreach (var name in candidateNames)
            {
                var candidate = Path.Combine(directory, name);
                if (File.Exists(candidate)) return candidate;
            }
        }

        return null;
    }

    public static Version? ParseVersion(string? output)
    {
        if (string.IsNullOrWhiteSpace(output)) return null;
        var match = SemVerPattern().Match(output);
        if (!match.Success) return null;

        return int.TryParse(match.Groups[1].Value, out var major) &&
               int.TryParse(match.Groups[2].Value, out var minor) &&
               int.TryParse(match.Groups[3].Value, out var patch)
            ? new Version(major, minor, patch)
            : null;
    }

    public static bool IsVersionSupported(Version? version) =>
        version is not null && version >= MinimumSupportedVersion;

    public static IReadOnlyList<string> BuildUsageArguments(Version version) =>
        version >= UsageSubcommandVersion
            ? ["usage", "--output-format", "json"]
            : ["-p", "/usage", "--output-format", "json", "--print-timeout", "20s"];

    [GeneratedRegex(@"(?<!\d)(\d+)\.(\d+)\.(\d+)(?!\d)")]
    private static partial Regex SemVerPattern();
}
