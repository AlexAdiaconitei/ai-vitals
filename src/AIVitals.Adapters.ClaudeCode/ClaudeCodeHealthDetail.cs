namespace AIVitals.Adapters.ClaudeCode;

public static class ClaudeCodeHealthDetail
{
    public const string WaitingForActivity = "claude-code.waiting-for-activity";
    public const string BridgeUnreadable = "claude-code.bridge-unreadable";
    public const string PayloadUnsupported = "claude-code.payload-unsupported";
    public const string PayloadWithoutMetrics = "claude-code.payload-without-metrics";
    public const string CredentialsMissing = "claude-code.credentials-missing";
    public const string CredentialsExpired = "claude-code.credentials-expired";
    public const string MissingScope = "claude-code.missing-scope";
    public const string NonSubscriptionAuth = "claude-code.non-subscription-auth";
    public const string RateLimited = "claude-code.rate-limited";
    public const string AccountRejected = "claude-code.account-rejected";
    public const string AccountUnreachable = "claude-code.account-unreachable";
}
