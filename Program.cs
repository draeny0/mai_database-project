using Npgsql;

if (args.FirstOrDefault() == "health")
{
    using var client = new HttpClient();
    using var response = await client.GetAsync("http://127.0.0.1:8080/health");
    response.EnsureSuccessStatusCode();
    return;
}
if (args.FirstOrDefault() == "migrate") { Migrations.Run(); return; }

bool testing = args.FirstOrDefault() == "test";
var builder = WebApplication.CreateBuilder(testing ? Array.Empty<string>() : args);
if (testing) builder.Logging.ClearProviders();
builder.Services.AddScoped<Db>();
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 1_000_000);
var app = builder.Build();
app.Use(async (context,next) =>
{
    var req = context.Request;
    context.Response.Headers.CacheControl = "no-cache";
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Content-Security-Policy"] =
        "default-src 'self'; style-src 'self' 'unsafe-inline'; frame-ancestors 'none'; base-uri 'none'";
    if (req.Path.StartsWithSegments("/api"))
    {
        context.Response.Headers.CacheControl = "no-store";
        if (req.Method != "GET" && req.Headers["X-Operator"] != "1")
        {
            context.Response.StatusCode = 403;
            return;
        }
    }
    try { await next(); }
    catch (PostgresException e)
    {
        context.Response.StatusCode = e.SqlState is "23505" or "23503" or "40P01" or "40001" ? 409 : 422;
        await context.Response.WriteAsJsonAsync(new {error=Db.Message(e)});
    }
    catch (NpgsqlException)
    {
        context.Response.StatusCode = 503;
        await context.Response.WriteAsJsonAsync(new {error="Нет соединения с базой данных"});
    }
    catch (ArgumentException e)
    {
        context.Response.StatusCode = 400;
        await context.Response.WriteAsJsonAsync(new {error=e.Message});
    }
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/health", (Db db) => db.Sql("SELECT 1 FROM bank.branches LIMIT 1") is int
    ? Results.Ok() : Results.StatusCode(503));

var api=app.MapGroup("/api");
app.Run();
