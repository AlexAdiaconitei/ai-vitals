namespace AIVitals.Adapters.Codex;

public static class CodexHealthDetail
{
    public const string CliMissing = "codex.cli-missing";
    public const string NotSignedIn = "codex.not-signed-in";
    public const string ApiKeyBilling = "codex.api-key-billing";
    public const string CredentialsExpired = "codex.credentials-expired";
    public const string RateLimited = "codex.rate-limited";
    public const string ServerUnreachable = "codex.server-unreachable";
    public const string NoQuotaWindows = "codex.no-quota-windows";
}
