using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Teams.Apps;
using TicketBot;

DotEnv.LoadNearest();

var builder = WebApplication.CreateBuilder(args);

var statePath = Environment.GetEnvironmentVariable("STATE_DB_PATH")
    ?? Path.Combine(builder.Environment.ContentRootPath, "state.db");

builder.Services.AddDbContextFactory<CacheDbContext>(o => o.UseSqlite($"Data Source={statePath}"));
builder.Services.AddSingleton<IDistributedCache, SqliteDistributedCache>();

builder.Services.AddTeamsBotApplication(options => options.UseState());
builder.Services.AddHttpClient();
builder.Services.AddSingleton(BotConfig.FromEnvironment());
builder.Services.AddSingleton<TriageAgent>();
builder.Services.AddSingleton<TeamsFileDownloader>();
builder.Services.AddSingleton<YouTrackAttachments>();
builder.Services.AddSingleton<TicketBotHandler>();

var app = builder.Build();

await using (var db = await app.Services.GetRequiredService<IDbContextFactory<CacheDbContext>>().CreateDbContextAsync())
{
    await db.Database.EnsureCreatedAsync();
}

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