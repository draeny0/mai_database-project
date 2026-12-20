using Npgsql;

if (args.FirstOrDefault() == "health")
{
    using var client = new HttpClient();
    using var response = await client.GetAsync("http://127.0.0.1:8080/health");
    response.EnsureSuccessStatusCode();
    return;
}
if (args.FirstOrDefault() == "migrate") { Migrations.Run(); return; }
if (args.FirstOrDefault() == "bench") { Benchmark.Run(args); return; }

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
app.MapGet("/clients.csv", () => Results.File(Path.GetFullPath("examples/clients.csv"),"text/csv","clients.csv"));
app.MapGet("/health", (Db db) => db.Sql("SELECT 1 FROM bank.branches LIMIT 1") is int
    ? Results.Ok() : Results.StatusCode(503));

var api=app.MapGroup("/api");
// Главная страница и справочники для выбора счёта или карты.
api.MapGet("/overview", (Db db) => new
{
    metrics=db.Rows("""
        SELECT (SELECT count(*) FROM clients) clients,
          (SELECT count(*) FROM account_list WHERE status='active') accounts,
          coalesce(sum(amount),0) funds,(SELECT count(*) FROM operations) operations
        FROM account_list
        """)[0],
    chart=db.Rows("""
        SELECT booked_at::date AS day, sum(amount) total,count(*) qty FROM journal
        WHERE kind='transfer' AND reversed_by IS NULL GROUP BY 1 ORDER BY 1 DESC LIMIT 14
        """),
    branches=db.Rows("""
        SELECT b.name,count(a.id) qty,coalesce(sum(amount),0) total FROM branches b
        LEFT JOIN account_list a ON a.branch_id=b.id GROUP BY b.id ORDER BY total DESC,b.id
        """),
    latest=db.Rows("SELECT * FROM journal ORDER BY booked_at DESC,id DESC LIMIT 6")
});

api.MapGet("/options", (Db db) => new
{
    branches=db.Rows("SELECT id,name FROM branches ORDER BY id"),
    accounts=db.Rows("SELECT id,full_name,amount FROM account_list WHERE status='active' ORDER BY id"),
    cards=db.Rows("SELECT id,account_id FROM cards WHERE status='active' AND expires_on>=current_date ORDER BY id"),
    holders=db.Rows("SELECT h.account_id,h.client_id,c.full_name FROM holders h JOIN clients c ON c.id=h.client_id ORDER BY h.account_id,h.authority DESC")
});
// Списки, две проводки одной операции и выписка по счёту.
api.MapGet("/list/{entity}", Queries.List);
api.MapGet("/operations/{id:long}/entries", (Db db,long id) => db.Rows("""
    SELECT account_id, delta, sum(delta) OVER () AS total
    FROM entries WHERE operation_id=@p0 ORDER BY delta
    """,id));
api.MapGet("/accounts/{id:long}/statement", (Db db,long id,int? page) => db.Rows("""
    SELECT e.operation_id,o.booked_at,o.memo,e.delta FROM
      (SELECT operation_id,delta FROM entries WHERE account_id=@p0
       ORDER BY operation_id DESC LIMIT 11 OFFSET @p1) e
      JOIN operations o ON o.id=e.operation_id ORDER BY e.operation_id DESC
    """,id,Queries.Offset(page)));
// Анкеты клиентов.
api.MapPost("/clients", (Db db,Client c) => new { id=Banking.Register(db,c) });
api.MapPut("/clients/{id:long}", (Db db,long id,Client c) => new { id=Banking.Edit(db,id,c) });
api.MapDelete("/clients/{id:long}", (Db db,long id) =>
    db.Sql("DELETE FROM clients WHERE id=@p0 RETURNING id",id) is long
        ? Results.Ok(new {id}) : Results.NotFound(new {error="Клиент не найден"}));
api.MapPost("/import", async (Db db,HttpRequest request) =>
{
    using var reader=new StreamReader(request.Body);
    return Banking.Import(db,await reader.ReadToEndAsync());
});
// Счета и карты.
api.MapPost("/accounts", (Db db,Account a) => new
    {id=db.Sql("SELECT open_account(@p0,@p1,@p2)",a.ClientId,a.BranchId,a.WithCard)});
api.MapPost("/cards", (Db db,Card c) => new {id=db.Sql("SELECT issue_card(@p0,@p1)",c.AccountId,c.ClientId)});
api.MapPut("/accounts/{id:long}", (Db db,long id,State s) =>
{
    db.Sql("SELECT change_account(@p0,@p1)",id,s.Status);
    return new {id};
});
api.MapPut("/cards/{id:long}", (Db db,long id,State s) =>
{
    db.Sql("SELECT change_card(@p0,@p1,@p2::numeric)",id,s.Status,s.Limit);
    return new {id};
});
// Перевод из формы попадает сюда, затем в Banking.Pay и SQL-функцию pay.
api.MapPost("/operations", (Db db,Payment p) => new {id=Banking.Pay(db,p)});
api.MapPost("/operations/{id:long}/reverse", (Db db,long id,Reversal r) =>
    new {id=db.Sql("SELECT reverse_payment(@p0,@p1,@p2)",id,r.Memo,Banking.RequireToken(r.Token))});
// В каждом файле sql/reports один готовый SELECT.
api.MapGet("/reports/{number:int}", (Db db,int number,int? page) =>
    db.Rows(Db.Report(number)+" LIMIT 11 OFFSET @p0",Queries.Offset(page)));
api.MapPost("/refresh", (Db db) =>
{
    db.Sql("SELECT refresh_stats()");
    return new {ok=true};
});
if (testing) Checks.Run(app);
else app.Run();
