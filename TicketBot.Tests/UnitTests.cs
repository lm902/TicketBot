using System.Text.Json;
using Microsoft.Teams.Apps;
using Microsoft.Teams.Apps.Schema;
using Microsoft.Teams.Core.Schema;

namespace TicketBot.Tests;

public class TriageResultParsingTests
{
    [Fact]
    public void ParsesBareJson()
    {
        var result = TriageAgent.ParseResult(
            """{"created":true,"issueId":"ABC-1","issueType":"Bug","priority":"Major","replyMarkdown":"done"}""");

        Assert.True(result.Created);
        Assert.Equal("ABC-1", result.IssueId);
        Assert.Equal("Bug", result.IssueType);
        Assert.Equal("Major", result.Priority);
        Assert.Equal("done", result.ReplyMarkdown);
    }

    [Fact]
    public void ParsesJsonInsideMarkdownFence()
    {
        var result = TriageAgent.ParseResult(
            """
            Here you go:
            ```json
            {"created":false,"issueId":null,"replyMarkdown":"which project?"}
            ```
            """);

        Assert.False(result.Created);
        Assert.Null(result.IssueId);
        Assert.Equal("which project?", result.ReplyMarkdown);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("I need more information before I can file this.")]
    [InlineData("{ not json at all")]
    public void RejectsNonJson(string? text) => Assert.False(TriageAgent.TryParseResult(text, out _));

    [Fact]
    public void RejectsUnclosedObject() => Assert.False(TriageAgent.TryParseResult("{\"created\":true", out _));
}

public class AttachmentExtractionTests
{
    private const string FileDownloadInfo = "application/vnd.microsoft.teams.file.download.info";

    [Fact]
    public void ExtractsTeamsFileDownloadInfo()
    {
        var extracted = ThreadTranscript.ExtractAttachments(
        [
            Attachment(FileDownloadInfo, name: "screenshot.png", content: """{"downloadUrl":"https://files.invalid/a","uniqueId":"1","fileType":"png"}"""),
            Attachment(FileDownloadInfo, name: "trace.log", content: """{"downloadUrl":"https://files.invalid/b","uniqueId":"2","fileType":"log"}"""),
        ]);

        Assert.Equal(2, extracted.Count);
        Assert.Equal("https://files.invalid/a", extracted[0].DownloadUrl);
        Assert.True(extracted[0].IsImage);
        Assert.False(extracted[1].IsImage);
    }

    [Fact]
    public void ExtractsInlineImageFromContentUrl()
    {
        var extracted = ThreadTranscript.ExtractAttachments(
        [
            new TeamsAttachment
            {
                ContentType = new AttachmentContentType("image/png"),
                ContentUrl = new Uri("https://files.invalid/pasted"),
            },
        ]);

        var only = Assert.Single(extracted);
        Assert.True(only.IsImage);
        Assert.Equal("image.png", only.Name);
    }

    [Fact]
    public void IgnoresCardsAndMalformedDownloadInfo()
    {
        var extracted = ThreadTranscript.ExtractAttachments(
        [
            Attachment("application/vnd.microsoft.card.adaptive", name: "card", content: """{"type":"AdaptiveCard"}"""),
            Attachment(FileDownloadInfo, name: "broken", content: """{"uniqueId":"3"}"""),
        ]);

        Assert.Empty(extracted);
    }

    [Fact]
    public void HandlesNullAttachments() => Assert.Empty(ThreadTranscript.ExtractAttachments(null));

    private static TeamsAttachment Attachment(string contentType, string name, string content) => new()
    {
        ContentType = new AttachmentContentType(contentType),
        Name = name,
        Content = JsonDocument.Parse(content).RootElement,
    };
}

public class ThreadKeyTests
{
    [Fact]
    public void RootPostAndItsRepliesShareOneThreadKey()
    {
        const string channel = "19:chan@thread.tacv2";

        var root = ThreadTranscript.ThreadKey(Activity(channel, id: "1759881511856"));
        var reply = ThreadTranscript.ThreadKey(Activity($"{channel};messageid=1759881511856", id: "1759944781430"));

        Assert.Equal(root, reply);
    }

    [Fact]
    public void SeparateThreadsInOneChannelGetSeparateKeys()
    {
        const string channel = "19:chan@thread.tacv2";

        var first = ThreadTranscript.ThreadKey(Activity(channel, id: "1000"));
        var second = ThreadTranscript.ThreadKey(Activity(channel, id: "2000"));
        var replyToFirst = ThreadTranscript.ThreadKey(Activity($"{channel};messageid=1000", id: "1001"));

        Assert.NotEqual(first, second);
        Assert.Equal(first, replyToFirst);
    }

    [Fact]
    public void PersonalChatStillProducesAStableKey()
    {
        var a = ThreadTranscript.ThreadKey(Activity("a:1x2y3z", id: "m1"));
        var b = ThreadTranscript.ThreadKey(Activity("a:1x2y3z", id: "m1"));

        Assert.Equal(a, b);
    }

    // MessageActivity is inbound-only with read-only properties, so build it from JSON like the SDK does.
    private static MessageActivity Activity(string conversationId, string id) =>
        MessageActivity.FromActivity(JsonSerializer.Deserialize<CoreActivity>($$"""
            {
              "type": "message",
              "id": "{{id}}",
              "channelId": "msteams",
              "conversation": {
                "id": "{{conversationId}}",
                "conversationType": "channel",
                "isGroup": true
              }
            }
            """)!);
}

public class BotConfigTests
{
    [Fact]
    public void BuildsMcpEndpointWithToolWhitelist()
    {
        var config = Config("https://acme.youtrack.cloud");

        Assert.Equal("https://acme.youtrack.cloud/mcp", config.McpEndpoint.GetLeftPart(UriPartial.Path));
        Assert.Contains("tools=find_projects", config.McpEndpoint.Query);
        Assert.Contains("create_issue", config.McpEndpoint.Query);
        Assert.DoesNotContain("update_issue", config.McpEndpoint.Query);
    }

    [Fact]
    public void BuildsRestUrlsUnderTheInstanceRoot()
    {
        var config = Config("https://acme.youtrack.cloud");

        Assert.Equal(
            "https://acme.youtrack.cloud/api/issues/ABC-1/attachments?fields=id,name",
            config.IssueAttachmentsUrl("ABC-1").ToString());
        Assert.Equal("https://acme.youtrack.cloud/issue/ABC-1", config.IssueUrl("ABC-1").ToString());
    }

    [Fact]
    public void PreservesSubPathInstances()
    {
        var config = Config("https://host.example.com/youtrack");

        Assert.Equal("https://host.example.com/youtrack/mcp", config.McpEndpoint.GetLeftPart(UriPartial.Path));
        Assert.StartsWith("https://host.example.com/youtrack/api/issues/", config.IssueAttachmentsUrl("A-1").ToString());
    }

    private static BotConfig Config(string youTrackUrl) => new(
        "key",
        new Uri("https://gateway.invalid/v1/"),
        "model",
        new Uri(youTrackUrl.TrimEnd('/') + "/"),
        "perm-token");
}
