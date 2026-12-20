using System.Globalization;
using Npgsql;

record Client(string Name, string Phone, DateOnly Born, string Document, DateOnly Issued);
record Account(long ClientId, int BranchId, bool WithCard);
record Card(long AccountId, long ClientId);
record State(string Status, decimal? Limit);
record Payment(string Kind, long AccountId, long? Target, decimal Amount, string Memo, Guid Token, long? CardId);
record Reversal(string Memo, Guid Token);

static class Banking
{
    public static long Register(Db db, Client c) =>
        (long)db.Sql("SELECT register_client(@p0,@p1,@p2,@p3,@p4)",
            c.Name, c.Phone, c.Born, c.Document, c.Issued)!;

    public static long Edit(Db db, long id, Client c)
    {
        using var tx = db.Conn.BeginTransaction();
        if (db.Sql("SELECT born FROM clients WHERE id=@p0 FOR UPDATE",id) is not DateOnly oldBorn)
            throw new ArgumentException("Клиент не найден");

        void UpdatePassport() =>
            db.Sql("UPDATE documents SET number=@p0,issued_on=@p1 WHERE client_id=@p2",c.Document,c.Issued,id);

        // Триггеры проверяют возраст при каждой записи. Если клиент стал моложе,
        // сначала заменяем паспорт, иначе сначала исправляем дату рождения.
        if (c.Born > oldBorn) UpdatePassport();
        db.Sql("UPDATE clients SET full_name=btrim(@p0),phone=@p1,born=@p2 WHERE id=@p3",
            c.Name,c.Phone,c.Born,id);
        if (c.Born <= oldBorn) UpdatePassport();
        tx.Commit();
        return id;
    }

    public static Guid RequireToken(Guid token)
    {
        if (token == Guid.Empty) throw new ArgumentException("Укажите непустой UUID запроса в поле token");
        return token;
    }

    public static long Pay(Db db, Payment p) =>
        (long)db.Sql("SELECT pay(@p0,@p1,@p2::bigint,@p3,@p4,@p5,@p6::bigint)",
            p.Kind,p.AccountId,p.Target,p.Amount,p.Memo,RequireToken(p.Token),p.CardId)!;

    public static object Import(Db db, string csv)
    {
        // Фиксированный диалект: пять полей без кавычек, даты ISO. Ошибка одной строки локальна.
        var lines = csv.TrimStart('\uFEFF').ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');
        if (lines.Length is < 2 or > 1001 || lines[0] != "name;phone;born;document;issued")
            throw new ArgumentException("Нужны заголовок по образцу и от 1 до 1000 строк");
        int accepted = 0;
        var errors = new List<string>();
        using var tx = db.Conn.BeginTransaction();
        for (int i = 1; i < lines.Length; i++)
        {
            var fields = lines[i].Split(';',StringSplitOptions.TrimEntries);
            if (lines[i].Contains('\0') || fields.Length != 5 || !DateOnly.TryParseExact(fields[2],"yyyy-MM-dd",
                CultureInfo.InvariantCulture,DateTimeStyles.None,out var born)
                || !DateOnly.TryParseExact(fields[4],"yyyy-MM-dd",CultureInfo.InvariantCulture,
                    DateTimeStyles.None,out var issued))
            {
                errors.Add($"Строка {i+1} · проверьте поля и даты");
                continue;
            }
            tx.Save("item");
            try
            {
                Register(db,new(fields[0],fields[1],born,fields[3],issued));
                accepted++;
            }
            catch (PostgresException e) when (e.SqlState.StartsWith("23") || e.SqlState=="P0001")
            {
                tx.Rollback("item");
                errors.Add($"Строка {i+1} · {Db.Message(e)}");
            }
            tx.Release("item");
        }
        tx.Commit();
        return new { accepted, errors };
    }
}
