using SpotifyController.Api.Infrastructure;
using SpotifyController.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
    {
        policy.WithOrigins("http://127.0.0.1:5173", "http://localhost:5173")
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

builder.Services.AddInfrastructure(builder.Configuration);

var app = builder.Build();

app.UseExceptionHandler();

// In development, use CORS for the separate Vite dev server.
// In production, the frontend is served as static files from the same origin.
if (app.Environment.IsDevelopment())
{
    app.UseCors("Frontend");
}

// Discord: the agent's inbound link and the browser event stream. The keep-alive keeps
// idle connections from being reaped by anything in between.
app.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(15) });

// Serve the built React frontend from wwwroot. Without Cache-Control, Chromium guesses
// how long index.html stays fresh (a tenth of its age) and the kiosk kept running an old
// build for hours after a deploy. index.html is now revalidated on every load (a cheap
// 304 through its ETag), and the Vite assets it names, whose file names change with
// their content, are cached for good.
var frontendFiles = new StaticFileOptions
{
    OnPrepareResponse = context =>
    {
        context.Context.Response.Headers.CacheControl =
            context.Context.Request.Path.StartsWithSegments("/assets")
                ? "public, max-age=31536000, immutable"
                : "no-cache";
    }
};

app.UseDefaultFiles();
app.UseStaticFiles(frontendFiles);

app.MapControllers();

// SPA fallback: any unmatched route serves index.html so React Router works
app.MapFallbackToFile("index.html", frontendFiles);

app.Run();
