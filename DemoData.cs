// Только для первого запуска. Формируем один и тот же пример для каждой группы.
static class DemoData
{
    public static void AddOperations(Db db)
    {
        int request = 0;
        long Record(string kind, int from, int to, decimal amount, string note,
                    DateTime utc, long? original = null)
        {
            // Отдельный UUID для каждой учебной операции.
            var token = new Guid(++request, 0, 0, new byte[8]);
            return (long)db.Sql("""
                SELECT book(@p0,@p1,@p2,@p3,@p4,@p5,NULL,@p6::bigint,@p7)
                """, kind, from, to, amount, note, token, original, utc)!;
        }

        // 09:00 по Москве. Счета 1–4 принадлежат кассам, 5–84 — клиентам.
        var start = new DateTime(2025, 1, 1, 6, 0, 0, DateTimeKind.Utc);
        for (int i = 0; i < 80; i++)
            Record("deposit", 1+i%4, 5+i, 50000+750*i, "Взнос при открытии", start.AddMinutes(i*5));

        // По 12 операций в день в течение 120 дней. Есть повторные переводы и отмены.
        string[] notes = ["Возврат долга", "Семейный перевод", "Аренда", "Личные средства"];
        for (int i = 0; i < 120*12; i++)
        {
            int from = 5 + i*13%80;
            int to = 5 + (i*13 + 1 + i/80%8)%80;
            int cash = 1 + (from-5)%4;
            decimal amount = 100 + i*1371%350000/100m;
            DateTime date = start.AddDays(1+i/12).AddHours(1).AddMinutes(i%12*47);

            if (i%11 == 1)
                Record("deposit", cash, from, amount*4, "Пополнение в кассе", date);
            else if (i%7 == 2)
                Record("withdraw", from, cash, amount, "Выдача наличных", date);
            else
            {
                long id = Record("transfer", from, to, amount, notes[i%4], date);
                if (i%101 == 0)
                    Record("reversal", to, from, amount, "Ошибочный получатель", date.AddMinutes(2), id);
            }
        }

        db.Sql("UPDATE accounts SET status='blocked' WHERE id IN (21,44,85)");
        db.Sql("UPDATE accounts SET status='closed' WHERE id IN (91,92)");
        db.Sql("UPDATE accounts SET closed_at='2025-05-04 15:00+03' WHERE status='closed'");
        db.Sql("UPDATE cards SET status='blocked' WHERE id IN (4,13)");
    }
}
