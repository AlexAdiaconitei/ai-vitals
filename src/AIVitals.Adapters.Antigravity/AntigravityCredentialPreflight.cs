using System.Runtime.InteropServices;

namespace AIVitals.Adapters.Antigravity;

internal enum AntigravityCredentialPresence
{
    Present,
    Absent
}

internal interface IAntigravityCredentialPreflight
{
    AntigravityCredentialPresence Check();
    string? WatchDirectory { get; }
}

internal sealed class AntigravityCredentialPreflight : IAntigravityCredentialPreflight
{
    private const uint CredTypeGeneric = 1;
    private static readonly string[] TokenFileNames =
    [
        "antigravity-oauth-token-unified",
        "antigravity-oauth-token"
    ];
    private static readonly string[] WindowsCredentialTargets =
    [
        "gemini:antigravity-unified",
        "gemini:antigravity"
    ];

    private readonly string _userProfile;

    public AntigravityCredentialPreflight(string? userProfile = null)
    {
        _userProfile = userProfile ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    }

    public string? WatchDirectory =>
        string.IsNullOrWhiteSpace(_userProfile)
            ? null
            : Path.Combine(_userProfile, ".gemini", "antigravity-cli");

    public AntigravityCredentialPresence Check()
    {
        if (string.IsNullOrWhiteSpace(_userProfile))
            return AntigravityCredentialPresence.Absent;

        var cliDirectory = Path.Combine(_userProfile, ".gemini", "antigravity-cli");
        foreach (var fileName in TokenFileNames)
        {
            if (HasNonEmptyFile(Path.Combine(cliDirectory, fileName)))
                return AntigravityCredentialPresence.Present;
        }

        var forceFileStorage = IsTruthy(Environment.GetEnvironmentVariable("AGY_CLI_FORCE_FILE_TOKEN_STORAGE"));
        if (!forceFileStorage && OperatingSystem.IsWindows())
        {
            foreach (var target in WindowsCredentialTargets)
            {
                if (WindowsGenericCredentialExists(target))
                    return AntigravityCredentialPresence.Present;
            }
        }

        return AntigravityCredentialPresence.Absent;
    }

    private static bool IsTruthy(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var trimmed = value.Trim();
        return trimmed.Equals("1", StringComparison.OrdinalIgnoreCase) ||
               trimmed.Equals("true", StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasNonEmptyFile(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists && info.Length > 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool WindowsGenericCredentialExists(string targetName)
    {
        if (!CredReadW(targetName, CredTypeGeneric, 0, out var credentialPointer))
            return false;

        try
        {
            return credentialPointer != IntPtr.Zero;
        }
        finally
        {
            if (credentialPointer != IntPtr.Zero)
                CredFree(credentialPointer);
        }
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredReadW(string target, uint type, uint reservedFlag, out IntPtr credentialPtr);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern void CredFree(IntPtr buffer);
}
