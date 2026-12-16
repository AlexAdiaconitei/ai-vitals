namespace AIVitals.Adapters.Gemini;

public static class GeminiHealthDetail
{
    public const string CredentialsMissing = "gemini.credentials-missing";
    public const string CredentialsExpired = "gemini.credentials-expired";
    public const string ProjectUnavailable = "gemini.project-unavailable";
    public const string RateLimited = "gemini.rate-limited";
    public const string AccountRejected = "gemini.account-rejected";
    public const string AccountUnreachable = "gemini.account-unreachable";
}
