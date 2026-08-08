namespace TicketBot;

internal sealed record DownloadedFile(string Name, string MediaType, byte[] Bytes)
{
    public bool IsImage => MediaType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
}

internal sealed class TeamsFileDownloader(IHttpClientFactory httpClientFactory, ILogger<TeamsFileDownloader> logger)
{
    public const int MaxFileBytes = 10 * 1024 * 1024;

    /// <summary>
    /// Downloads each attachment once so the bytes can be reused for both the model and the upload.
    /// Teams download URLs are pre-signed and short-lived, so failures are expected and non-fatal.
    /// </summary>
    public async Task<List<DownloadedFile>> DownloadAsync(
        IEnumerable<BufferedAttachment> attachments,
        CancellationToken cancellationToken)
    {
        // No Authorization header: Teams download URLs are pre-signed and reject bearer tokens.
        var client = httpClientFactory.CreateClient("teams-files");
        var downloaded = new List<DownloadedFile>();

        foreach (var attachment in attachments)
        {
            try
            {
                using var response = await client.GetAsync(
                    attachment.DownloadUrl,
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken);
                response.EnsureSuccessStatusCode();

                if (response.Content.Headers.ContentLength > MaxFileBytes)
                {
                    logger.LogWarning(
                        "Skipping attachment {Name}: {Length} bytes exceeds the {Limit} byte limit.",
                        attachment.Name,
                        response.Content.Headers.ContentLength,
                        MaxFileBytes);
                    continue;
                }

                var bytes = await ReadBoundedAsync(response, cancellationToken);
                if (bytes is null)
                {
                    logger.LogWarning("Skipping attachment {Name}: exceeded the size limit while reading.", attachment.Name);
                    continue;
                }

                var mediaType = response.Content.Headers.ContentType?.MediaType ?? attachment.MediaType;
                downloaded.Add(new DownloadedFile(attachment.Name, mediaType, bytes));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Failed to download attachment {Name}.", attachment.Name);
            }
        }

        return downloaded;
    }

    private static async Task<byte[]?> ReadBoundedAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[81920];

        while (true)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken);
            if (read == 0)
            {
                return buffer.ToArray();
            }

            if (buffer.Length + read > MaxFileBytes)
            {
                return null;
            }

            buffer.Write(chunk, 0, read);
        }
    }
}
