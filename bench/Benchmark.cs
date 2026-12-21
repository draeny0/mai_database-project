using System.Text.Json;

static class Benchmark
{
    static JsonElement Plan(Db db, int number, string query)
    {
        db.Sql("SAVEPOINT measurement");

        if (number == 5)
            db.Sql(File.ReadAllText("bench/04.sql"));

        var raw = (string)db.Sql("EXPLAIN (ANALYZE, BUFFERS, FORMAT JSON) " + query)!;

        db.Sql("ROLLBACK TO measurement; RELEASE measurement");

        return JsonSerializer.Deserialize<JsonElement>(raw)[0];
    }

    static double Time(JsonElement plan) =>
        plan.GetProperty("Execution Time").GetDouble();

    public static void Run(string[] args)
    {
        int n = args.Length < 2 ? 120000 : int.Parse(args[1]);

        if (n < 100000 || n > 2000000)
            throw new ArgumentException("Укажите 100000–2000000");

        using var db = new Db();
        using var tx = db.Conn.BeginTransaction();

        db.Sql(File.ReadAllText("bench/setup.sql"), n);

        var results = new List<object>();

        for (int step = 0; step < 2; step++)
        {
            if (step == 1)
                db.Sql(File.ReadAllText("sql/006_search.sql"));

            for (int i = 1; i <= 5; i++)
            {
                string query = File.ReadAllText($"bench/{i:D2}.sql");
                Plan(db, i, query);

                var sample = new List<JsonElement>();

                for (int run = 0; run < 5; run++)
                    sample.Add(Plan(db, i, query));

                sample = sample.OrderBy(Time).ToList();
                var median = sample[2];

                results.Add(new
                {
                    query = i,
                    indexes = step == 1,
                    times = sample.Select(Time),
                    median
                });
            }
        }

        tx.Rollback();

        Console.WriteLine(JsonSerializer.Serialize(
            new { postgres = db.Conn.ServerVersion, operations = n, results },
            new JsonSerializerOptions { WriteIndented = true }));
    }
}
