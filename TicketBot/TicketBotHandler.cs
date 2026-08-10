using System.Text;
using Microsoft.Teams.Apps;
using Microsoft.Teams.Apps.Schema;
using Microsoft.Teams.Apps.Schema.Entities;

namespace TicketBot;

internal sealed class TicketBotHandler(
    TriageAgent triageAgent,
    TeamsFileDownloader downloader,
    YouTrackAttachments attachments,
    BotConfig config,
    ILogger<TicketBotHandler> logger)
{
    public async Task HandleMessageAsync(Context<MessageActivity> context, CancellationToken cancellationToken)
    {
        var thread = ThreadTranscript.Append(context);

        if (!IsBotMentioned(context.Activity))
        {
            return;
        }

        await context.TypingAsync(cancellationToken);

        try
        {
            var files = await downloader.DownloadAsync(
                thread.SelectMany(m => m.Attachments),
                cancellationToken);

            var result = await triageAgent.TriageAsync(
                ThreadTranscript.Render(thread),
                files,
                cancellationToken);

            var reply = await BuildReplyAsync(result, files, cancellationToken);
            await context.SendAsync(reply, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Triage failed for conversation {ConversationId}.", context.Activity.Conversation?.Id);
            await context.SendAsync(
                "Sorry, I could not create an issue for this thread. Check the bot logs for details.",
                cancellationToken);
        }
    }

    private static bool IsBotMentioned(MessageActivity activity) =>
        activity.Recipient?.Id is { Length: > 0 } botId
        && activity.GetMentions().Any(m => m.Mentioned?.Id == botId);

    private async Task<string> BuildReplyAsync(
        TriageResult result,
        IReadOnlyList<DownloadedFile> files,
        CancellationToken cancellationToken)
    {
        // Not created covers three outcomes: a question answered, an existing issue changed,
        // or nothing done. The agent's own reply already says which, so pass it through.
        if (!result.Created || result.IssueId is not { Length: > 0 } issueId)
        {
            return result.ReplyMarkdown.Length > 0
                ? result.ReplyMarkdown
                : "I could not work out what you need. Could you say what to file, look up, or change?";
        }

        var reply = new StringBuilder();
        reply.Append($"Created [{issueId}]({config.IssueUrl(issueId)})");

        if (result.IssueType is { Length: > 0 } type)
        {
            reply.Append($" — type **{type}**");
        }

        if (result.Priority is { Length: > 0 } priority)
        {
            reply.Append($", priority **{priority}**");
        }

        reply.Append('.');

        if (result.ReplyMarkdown.Length > 0)
        {
            reply.Append($" {result.ReplyMarkdown}");
        }

        if (files.Count > 0)
        {
            var outcome = await attachments.UploadAsync(issueId, files, cancellationToken);

            if (outcome.Uploaded.Count > 0)
            {
                reply.Append($"\n\nAttached: {string.Join(", ", outcome.Uploaded)}.");
            }

            if (outcome.Failed.Count > 0)
            {
                reply.Append($"\n\nCould not attach {string.Join(", ", outcome.Failed)} — please add them manually.");
            }
        }

        return reply.ToString();
    }
}
