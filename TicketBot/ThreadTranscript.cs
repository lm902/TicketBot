using System.Text;
using System.Text.Json;
using Microsoft.Teams.Apps;
using Microsoft.Teams.Apps.Schema;

namespace TicketBot;

internal sealed record BufferedAttachment(string Name, string DownloadUrl, string MediaType)
{
    public bool IsImage => MediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
}

internal sealed record BufferedMessage(
    string Author,
    string Text,
    string Timestamp,
    List<BufferedAttachment> Attachments);

internal static class ThreadTranscript
{
    public const string StateKey = "thread";

    private const int MaxBufferedMessages = 200;
    private const string MessageIdSeparator = ";messageid=";
    private const string TeamsFileDownloadInfo = "application/vnd.microsoft.teams.file.download.info";

    /// <summary>
    /// Teams gives a channel root post and its replies different conversation ids: the root has no
    /// <c>;messageid=</c> suffix, replies carry the root's message id. Normalising both to the same
    /// key keeps one buffer per thread instead of splitting the root away from its replies.
    /// </summary>
    public static string ThreadKey(MessageActivity activity)
    {
        var conversationId = activity.Conversation?.Id ?? string.Empty;

        return conversationId.Contains(MessageIdSeparator, StringComparison.Ordinal)
            ? conversationId
            : $"{conversationId}{MessageIdSeparator}{activity.Id}";
    }

    /// <summary>Appends the activity to the per-thread buffer and returns the whole thread.</summary>
    public static List<BufferedMessage> Append(Context<MessageActivity> context)
    {
        var state = context.State.ConversationState;
        var key = $"{StateKey}:{ThreadKey(context.Activity)}";
        var thread = state.Get<List<BufferedMessage>>(key) ?? [];

        thread.Add(new BufferedMessage(
            Author: context.Activity.From?.Name ?? context.Activity.From?.Id ?? "unknown",
            Text: context.Activity.TextWithoutMentions ?? context.Activity.Text ?? string.Empty,
            Timestamp: context.Activity.Timestamp ?? string.Empty,
            Attachments: ExtractAttachments(context.Activity.Attachments)));

        if (thread.Count > MaxBufferedMessages)
        {
            thread.RemoveRange(0, thread.Count - MaxBufferedMessages);
        }

        // TurnState does not track mutations of a retrieved object, so write it back to mark it dirty.
        state.Set(key, thread);
        return thread;
    }

    public static List<BufferedAttachment> ExtractAttachments(IList<TeamsAttachment>? attachments)
    {
        var extracted = new List<BufferedAttachment>();
        if (attachments is null)
        {
            return extracted;
        }

        foreach (var attachment in attachments)
        {
            var contentType = attachment.ContentType?.ToString() ?? string.Empty;

            if (contentType.Equals(TeamsFileDownloadInfo, StringComparison.OrdinalIgnoreCase))
            {
                var url = ReadStringProperty(attachment.Content, "downloadUrl");
                if (url is not null)
                {
                    var name = attachment.Name ?? "attachment";
                    extracted.Add(new BufferedAttachment(name, url, GuessMediaType(name)));
                }
            }
            else if (contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
                     && attachment.ContentUrl is { } contentUrl)
            {
                // Inline pasted images arrive as image/* with a contentUrl instead of file download info.
                extracted.Add(new BufferedAttachment(
                    attachment.Name ?? $"image{ExtensionFor(contentType)}",
                    contentUrl.ToString(),
                    contentType));
            }
        }

        return extracted;
    }

    public static string Render(IReadOnlyList<BufferedMessage> thread)
    {
        var builder = new StringBuilder();
        builder.AppendLine("<thread>");

        for (var i = 0; i < thread.Count; i++)
        {
            var message = thread[i];
            builder.AppendLine($"[{i + 1}] {message.Author} at {message.Timestamp}");
            builder.AppendLine(message.Text.Length > 0 ? message.Text : "(no text)");

            foreach (var attachment in message.Attachments)
            {
                builder.AppendLine(attachment.IsImage
                    ? $"(attached image: {attachment.Name} — provided to you below)"
                    : $"(attached file: {attachment.Name} — contents not shown to you; it is uploaded to the issue)");
            }

            builder.AppendLine();
        }

        builder.AppendLine("</thread>");
        return builder.ToString();
    }

    private static string? ReadStringProperty(object? content, string propertyName) => content switch
    {
        JsonElement element when element.ValueKind == JsonValueKind.Object
            && element.TryGetProperty(propertyName, out var value)
            && value.ValueKind == JsonValueKind.String => value.GetString(),
        _ => null,
    };

    private static string GuessMediaType(string fileName) => Path.GetExtension(fileName).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        _ => "application/octet-stream",
    };

    private static string ExtensionFor(string mediaType) => mediaType.ToLowerInvariant() switch
    {
        "image/png" => ".png",
        "image/jpeg" => ".jpg",
        "image/gif" => ".gif",
        "image/webp" => ".webp",
        _ => ".bin",
    };
}
