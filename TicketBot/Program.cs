using Microsoft.Teams.Apps;
using TicketBot;

DotEnv.LoadNearest();

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddTeamsBotApplication(options => options.UseState());
builder.Services.AddHttpClient();
builder.Services.AddSingleton(BotConfig.FromEnvironment());
builder.Services.AddSingleton<TriageAgent>();
builder.Services.AddSingleton<TeamsFileDownloader>();
builder.Services.AddSingleton<YouTrackAttachments>();
builder.Services.AddSingleton<TicketBotHandler>();

var app = builder.Build();

var config = app.Services.GetRequiredService<BotConfig>();
app.Logger.LogInformation(
    "TicketBot configured. Model {Model} at {OpenAI}. YouTrack {YouTrack}, MCP {Mcp}.",
    config.OpenAIModel,
    config.OpenAIBaseUrl,
    config.YouTrackUrl,
    config.McpEndpoint);

var teams = app.UseTeamsBotApplication();
teams.OnMessage(app.Services.GetRequiredService<TicketBotHandler>().HandleMessageAsync);

app.Run();