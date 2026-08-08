using System.Net.Http.Headers;

namespace TicketBot;

internal sealed record UploadOutcome(List<string> Uploaded, List<string> Failed);

internal sealed class YouTrackAttachments(
    IHttpClientFactory httpClientFactory,
    BotConfig config,
    ILogger<YouTrackAttachments> logger)
{
    /// <summary>
    /// Uploads files to an existing issue. YouTrack cannot accept attachments during issue
    /// creation, and the official MCP server exposes no attachment tool, so this uses REST.
    /// </summary>
    public async Task<UploadOutcome> UploadAsync(
        string issueId,
        IReadOnlyList<DownloadedFile> files,
        CancellationToken cancellationToken)
    {
        var outcome = new UploadOutcome([], []);
        if (files.Count == 0)
        {
            return outcome;
        }

        using var form = new MultipartFormDataContent();
        for (var i = 0; i < files.Count; i++)
        {
            var file = files[i];
            var content = new ByteArrayContent(file.Bytes);
            content.Headers.ContentType = new MediaTypeHeaderValue(file.MediaType);

            // YouTrack requires a distinct form field name per file.
            form.Add(content, $"upload{i + 1}", file.Name);
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, config.IssueAttachmentsUrl(issueId))
        {
            Content = form,
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", config.YouTrackToken);

        var client = httpClientFactory.CreateClient("youtrack");

        try
        {
            using var response = await client.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                outcome.Uploaded.AddRange(files.Select(f => f.Name));
                return outcome;
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            logger.LogWarning(
                "Attachment upload to {IssueId} failed with {Status}: {Body}",
                issueId,
                (int)response.StatusCode,
                body);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Attachment upload to {IssueId} threw.", issueId);
        }

        outcome.Failed.AddRange(files.Select(f => f.Name));
        return outcome;
    }
}
