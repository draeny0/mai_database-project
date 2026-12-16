static class Migrations
{
    public static void Run()
    {
        using var db = new Db();
        // Compose запускает один migrate до запуска веб-приложения.
        using (var tx = db.Conn.BeginTransaction())
        {
            db.Sql("""
                REVOKE CREATE ON SCHEMA public FROM PUBLIC;
                CREATE SCHEMA IF NOT EXISTS bank;
                ALTER DEFAULT PRIVILEGES REVOKE EXECUTE ON FUNCTIONS FROM PUBLIC;
                CREATE TABLE IF NOT EXISTS schema_versions (
                  filename text PRIMARY KEY, applied_at timestamptz NOT NULL DEFAULT now())
                """);
            if (db.Sql("SELECT 1 FROM pg_roles WHERE rolname='bank_app'") is null)
            {
                var password = (string)db.Sql("SELECT quote_literal(@p0)", Db.Env("APP_PASSWORD"))!;
                db.Sql($"CREATE ROLE bank_app LOGIN PASSWORD {password}");
            }
            tx.Commit();
        }
        foreach (var file in Directory.GetFiles("sql","*.sql").Order())
        {
            var name = Path.GetFileName(file);
            if (db.Sql("SELECT 1 FROM schema_versions WHERE filename=@p0", name) != null)
                continue;

            // Первичный ключ защищает от повторной версии. При ошибке откатится и отметка.
            using var tx = db.Conn.BeginTransaction();
            db.Sql("INSERT INTO schema_versions(filename) VALUES(@p0)", name);
            db.Sql(File.ReadAllText(file));
            if (name == "003_data.sql") DemoData.AddOperations(db);
            tx.Commit();
            Console.WriteLine("OK " + name);
        }
        Console.WriteLine("База готова");
    }
}
