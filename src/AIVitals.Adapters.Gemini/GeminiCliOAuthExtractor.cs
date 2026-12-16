using System.Text.Json;
using System.Text.RegularExpressions;

namespace AIVitals.Adapters.Gemini;

internal sealed record GeminiOAuthClientCredentials(string ClientId, string ClientSecret);

internal interface IGeminiOAuthClientExtractor
{
    GeminiOAuthClientCredentials? TryExtract();
}

internal sealed partial class GeminiCliOAuthExtractor : IGeminiOAuthClientExtractor
{
    private static readonly TimeSpan MissCacheDuration = TimeSpan.FromMinutes(10);
    private readonly TimeProvider _timeProvider;
    private readonly object _cacheLock = new();
    private GeminiOAuthClientCredentials? _cachedCredentials;
    private DateTimeOffset? _lastMissUtc;

    public GeminiCliOAuthExtractor(TimeProvider? timeProvider = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public GeminiOAuthClientCredentials? TryExtract()
    {
        lock (_cacheLock)
        {
            if (_cachedCredentials is not null) return _cachedCredentials;
            if (_lastMissUtc is { } lastMiss && _timeProvider.GetUtcNow() - lastMiss < MissCacheDuration)
                return null;
        }

        var extracted = ExtractFromInstalledCli();
        lock (_cacheLock)
        {
            if (extracted is not null)
            {
                _cachedCredentials = extracted;
                _lastMissUtc = null;
            }
            else
            {
                _lastMissUtc = _timeProvider.GetUtcNow();
            }
        }

        return extracted;
    }

    internal static GeminiOAuthClientCredentials? TryParseJavaScript(string content)
    {
        if (string.IsNullOrWhiteSpace(content)) return null;
        var idMatch = ClientIdPattern().Match(content);
        var secretMatch = ClientSecretPattern().Match(content);
        if (!idMatch.Success || !secretMatch.Success) return null;

        var id = idMatch.Groups[1].Value.Trim();
        var secret = secretMatch.Groups[1].Value.Trim();
        return id.Length > 0 && secret.Length > 0
            ? new GeminiOAuthClientCredentials(id, secret)
            : null;
    }

    private static GeminiOAuthClientCredentials? ExtractFromInstalledCli()
    {
        foreach (var binaryPath in FindCandidateGeminiBinaries())
        {
            var resolvedPath = ResolveSymlink(binaryPath);
            var credentials = SearchNearBinary(resolvedPath);
            if (credentials is not null) return credentials;
        }

        return null;
    }

    private static IEnumerable<string> FindCandidateGeminiBinaries()
    {
        var candidates = new List<string>();
        var pathVariable = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        string[] names = OperatingSystem.IsWindows()
            ? ["gemini.cmd", "gemini.exe", "gemini.ps1", "gemini"]
            : ["gemini"];

        foreach (var entry in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var directory = entry.Trim('"');
            if (string.IsNullOrWhiteSpace(directory)) continue;
            foreach (var name in names)
            {
                var full = Path.Combine(directory, name);
                if (File.Exists(full)) candidates.Add(full);
            }
        }

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (!string.IsNullOrWhiteSpace(appData))
        {
            var npmBin = Path.Combine(appData, "npm", "gemini.cmd");
            if (File.Exists(npmBin)) candidates.Add(npmBin);
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (!string.IsNullOrWhiteSpace(localAppData))
        {
            var pnpmBin = Path.Combine(localAppData, "pnpm", "gemini.cmd");
            if (File.Exists(pnpmBin)) candidates.Add(pnpmBin);
        }

        return candidates.Distinct(StringComparer.OrdinalIgnoreCase);
    }

    private static string ResolveSymlink(string path)
    {
        try
        {
            var info = new FileInfo(path);
            var target = info.ResolveLinkTarget(returnFinalTarget: true);
            return target?.FullName ?? path;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return path;
        }
    }

    private static GeminiOAuthClientCredentials? SearchNearBinary(string binaryPath)
    {
        var directory = Path.GetDirectoryName(binaryPath);
        if (string.IsNullOrEmpty(directory)) return null;

        var candidates = new List<string>();
        var extension = Path.GetExtension(binaryPath);
        if (extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase) ||
            extension.Equals(".ps1", StringComparison.OrdinalIgnoreCase))
        {
            var shimTarget = TryExtractShimScriptPath(binaryPath, directory);
            if (!string.IsNullOrEmpty(shimTarget))
            {
                var shimDirectory = Path.GetDirectoryName(shimTarget);
                if (!string.IsNullOrEmpty(shimDirectory))
                    candidates.Add(shimDirectory);
            }
        }

        candidates.Add(directory);
        var parent = Directory.GetParent(directory)?.FullName;
        if (!string.IsNullOrEmpty(parent))
            candidates.Add(parent);

        foreach (var startDirectory in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var found = SearchFromDirectory(startDirectory);
            if (found is not null) return found;
        }

        return null;
    }

    private static string? TryExtractShimScriptPath(string shimPath, string shimDirectory)
    {
        try
        {
            var text = File.ReadAllText(shimPath);
            var match = ShimScriptPattern().Match(text);
            if (!match.Success) return null;
            var raw = match.Groups[1].Value
                .Replace("%~dp0", shimDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                .Replace("$basedir", shimDirectory, StringComparison.OrdinalIgnoreCase);
            var resolved = Path.GetFullPath(raw);
            return File.Exists(resolved) ? resolved : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static GeminiOAuthClientCredentials? SearchFromDirectory(string startDirectory)
    {
        string[] relativeOAuthPaths =
        [
            Path.Combine("node_modules", "@google", "gemini-cli", "node_modules", "@google", "gemini-cli-core", "dist", "src", "code_assist", "oauth2.js"),
            Path.Combine("node_modules", "@google", "gemini-cli-core", "dist", "src", "code_assist", "oauth2.js"),
            Path.Combine("..", "gemini-cli-core", "dist", "src", "code_assist", "oauth2.js"),
            Path.Combine("dist", "src", "code_assist", "oauth2.js")
        ];

        var current = new DirectoryInfo(startDirectory);
        for (var depth = 0; current is not null && depth < 8; depth++, current = current.Parent)
        {
            foreach (var relative in relativeOAuthPaths)
            {
                var candidate = Path.GetFullPath(Path.Combine(current.FullName, relative));
                var extracted = TryReadAndExtract(candidate);
                if (extracted is not null) return extracted;
            }

            if (IsGeminiCliPackageRoot(current.FullName))
            {
                var bundleDirectory = Path.Combine(current.FullName, "bundle");
                if (Directory.Exists(bundleDirectory))
                {
                    foreach (var file in Directory.EnumerateFiles(bundleDirectory, "*.js"))
                    {
                        var extracted = TryReadAndExtract(file);
                        if (extracted is not null) return extracted;
                    }
                }
            }
        }

        return null;
    }

    private static bool IsGeminiCliPackageRoot(string directory)
    {
        var packageJson = Path.Combine(directory, "package.json");
        if (!File.Exists(packageJson)) return false;

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(packageJson));
            return document.RootElement.ValueKind == JsonValueKind.Object &&
                   document.RootElement.TryGetProperty("name", out var name) &&
                   name.ValueKind == JsonValueKind.String &&
                   string.Equals(name.GetString(), "@google/gemini-cli", StringComparison.Ordinal);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return false;
        }
    }

    private static GeminiOAuthClientCredentials? TryReadAndExtract(string filePath)
    {
        if (!File.Exists(filePath)) return null;
        try
        {
            return TryParseJavaScript(File.ReadAllText(filePath));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    [GeneratedRegex(@"OAUTH_CLIENT_ID\s*=\s*['""]([^'""]+)['""]")]
    private static partial Regex ClientIdPattern();

    [GeneratedRegex(@"OAUTH_CLIENT_SECRET\s*=\s*['""]([^'""]+)['""]")]
    private static partial Regex ClientSecretPattern();

    [GeneratedRegex(@"[""']([^""']*@google[\\/]+gemini-cli[^""']*\.js)[""']", RegexOptions.IgnoreCase)]
    private static partial Regex ShimScriptPattern();
}
