// Manual harness for exercising the bot without a real Teams channel.
// Usage: dotnet run --project Harness -- tools|triage|upload <issueId>
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;
using TicketBot;

DotEnv.LoadNearest();

var services = new ServiceCollection();
services.AddLogging(b => b.AddSimpleConsole(o => o.SingleLine = true).SetMinimumLevel(LogLevel.Information));
services.AddHttpClient();
services.AddSingleton(BotConfig.FromEnvironment());
services.AddSingleton<TriageAgent>();
services.AddSingleton<TeamsFileDownloader>();
services.AddSingleton<YouTrackAttachments>();

await using var provider = services.BuildServiceProvider();
var config = provider.GetRequiredService<BotConfig>();
var agent = provider.GetRequiredService<TriageAgent>();

// Printed so a shell-level OPENAI_MODEL override, which wins over .env, cannot silently
// make these runs test a model that is not the deployed one.
Console.WriteLine($"model: {config.OpenAIModel}");

var command = args.Length > 0 ? args[0] : "tools";

switch (command)
{
    case "tools":
    {
        Console.WriteLine($"MCP endpoint: {config.McpEndpoint}");
        var names = await agent.ListToolNamesAsync(CancellationToken.None);
        Console.WriteLine($"Tools ({names.Count}): {string.Join(", ", names)}");
        break;
    }

    case "triage":
    {
        var scenario = args.Length > 1 ? args[1] : "bug";
        var thread = Scenarios.Build(scenario);
        var images = Scenarios.Images(scenario);

        Console.WriteLine($"--- scenario: {scenario} ---");
        Console.WriteLine(ThreadTranscript.Render(thread));
        Console.WriteLine($"--- images: {images.Count} ---");

        var result = await agent.TriageAsync(ThreadTranscript.Render(thread), images, CancellationToken.None);
        Console.WriteLine($"created={result.Created} issueId={result.IssueId} type={result.IssueType} priority={result.Priority}");
        Console.WriteLine($"reply: {result.ReplyMarkdown}");
        break;
    }

    case "upload":
    {
        var issueId = args[1];
        var files = Scenarios.Images("bug");
        files.Add(new DownloadedFile("diagnostics.log", "text/plain", System.Text.Encoding.UTF8.GetBytes("timeout after 30s\nretry failed\n")));

        var outcome = await provider.GetRequiredService<YouTrackAttachments>()
            .UploadAsync(issueId, files, CancellationToken.None);
        Console.WriteLine($"uploaded=[{string.Join(", ", outcome.Uploaded)}] failed=[{string.Join(", ", outcome.Failed)}]");
        break;
    }

    default:
        Console.WriteLine("Unknown command.");
        break;
}
