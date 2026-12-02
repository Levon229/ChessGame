using ChessGame.Server.Components;
using ChessGame.Server.Game;
using ChessGame.Server.Hubs;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveWebAssemblyComponents();

builder.Services.AddSignalR(o =>
{
    o.MaximumReceiveMessageSize = 4 * 1024; // moves are tiny; reject junk early
    o.EnableDetailedErrors = builder.Environment.IsDevelopment();
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<GameManager>();
builder.Services.AddHostedService<GameMonitor>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
    app.UseWebAssemblyDebugging();
else
    app.UseExceptionHandler("/", createScopeForErrors: true);

app.UseAntiforgery();
app.MapStaticAssets();
app.MapHub<GameHub>("/hub/chess");
app.MapRazorComponents<App>()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(ChessGame.Web._Imports).Assembly);

app.Run();
