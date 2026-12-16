using Npgsql;

sealed class Db : IDisposable
{
    public readonly NpgsqlConnection Conn;

    public Db()
    {
        var config = new NpgsqlConnectionStringBuilder
        {
            Host = Env("PGHOST"), Username = Env("PGUSER"), Password = Env("PGPASSWORD"),
            Database = Env("PGDATABASE"), Port = int.Parse(Environment.GetEnvironmentVariable("PGPORT") ?? "5432"),
            SearchPath = "bank,pg_catalog", Timezone = "Europe/Moscow", CommandTimeout = 120,
            GssEncryptionMode = GssEncryptionMode.Disable
        };
        Conn = new NpgsqlConnection(config.ConnectionString);
        Conn.Open();
    }

    public static string Env(string key) => Environment.GetEnvironmentVariable(key)
        ?? throw new InvalidOperationException($"Задайте {key}");

    // SQL и значения параметров передаются отдельно.
    private NpgsqlCommand Command(string query, object?[] values)
    {
        var command = new NpgsqlCommand(query, Conn);
        for (int i = 0; i < values.Length; i++)
            command.Parameters.AddWithValue("p" + i, values[i] ?? DBNull.Value);
        return command;
    }

    // Одна команда без результата или одно значение (например, id).
    public object? Sql(string query, params object?[] values)
    {
        using var command = Command(query, values);
        return command.ExecuteScalar();
    }

    // Каждую строку результата читаем по именам столбцов. В JSON её превратит ASP.NET.
    public List<Dictionary<string,object?>> Rows(string query, params object?[] values)
    {
        using var command = Command(query, values);
        using var reader = command.ExecuteReader();
        var rows = new List<Dictionary<string,object?>>();
        while (reader.Read())
        {
            var row = new Dictionary<string,object?>();
            for (int i=0; i<reader.FieldCount; i++)
            {
                var value = reader.IsDBNull(i) ? null : reader.GetValue(i);
                if (value is DateTime time && time.Kind == DateTimeKind.Utc)
                    value = time.ToLocalTime();
                row[reader.GetName(i)] = value;
            }
            rows.Add(row);
        }
        return rows;
    }

    public static string Report(int number)
    {
        if (number is < 1 or > 10) throw new ArgumentException("Нет такого отчёта");
        return File.ReadAllText($"sql/reports/{number:D2}.sql");
    }

    public void Dispose() => Conn.Dispose();

    public static string Message(PostgresException e) => e.SqlState switch
    {
        "P0001" => e.MessageText,
        "23505" => e.ConstraintName switch
        {
            "operations_request_id_key" => "Запрос уже проведён. Проверьте журнал.",
            "operations_original_id_key" => "Операция уже отменена",
            "clients_phone_key" => "Телефон уже зарегистрирован",
            "documents_number_key" => "Этот паспорт уже зарегистрирован",
            "one_live_card" => "У держателя уже есть карта по счёту",
            _ => "Запись уже существует"
        },
        "23503" => "Проверьте связанные записи. Удалять можно только клиентов без счетов.",
        "23514" or "23502" or "22003" or "22007" => "Проверьте формат, диапазон и обязательные поля",
        "40P01" or "40001" or "55P03" => "Конфликт транзакций. Обновите данные и повторите операцию.",
        _ => "Ошибка базы данных (" + e.SqlState + ")"
    };
}
