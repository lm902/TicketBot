namespace TicketBot;

internal sealed record BotConfig(
    string OpenAIApiKey,
    Uri OpenAIBaseUrl,
    string OpenAIModel,
    Uri YouTrackUrl,
    string YouTrackToken)
{
    // No ?tools= filter: the bot is internal, so the agent gets the server's full tool set.
    // The YouTrack token's own permissions are the boundary.
    public Uri McpEndpoint { get; } = new(YouTrackUrl, "mcp");

    public static BotConfig FromEnvironment() => new(
        Required("OPENAI_API_KEY"),
        RequiredUri("OPENAI_BASE_URL"),
        Required("OPENAI_MODEL"),
        RequiredUri("YOUTRACK_URL"),
        Required("YOUTRACK_TOKEN"));

    public Uri IssueAttachmentsUrl(string issueId) =>
        new(YouTrackUrl, $"api/issues/{Uri.EscapeDataString(issueId)}/attachments?fields=id,name");

    public Uri IssueUrl(string issueId) => new(YouTrackUrl, $"issue/{issueId}");

    private static string Required(string name) =>
        Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
            ? value
            : throw new InvalidOperationException(
                $"Missing required environment variable '{name}'. Set it in the environment or in .env.");

    private static Uri RequiredUri(string name)
    {
        var value = Required(name);

        // Trailing slash keeps relative Uri composition from eating the last path segment.
        if (!value.EndsWith('/'))
        {
            value += '/';
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || uri.Scheme is not ("http" or "https"))
        {
            throw new InvalidOperationException(
                $"Environment variable '{name}' must be an absolute http(s) URL.");
        }

        return uri;
    }
}
