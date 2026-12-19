using Npgsql;
using System.Text.Json;

static class Checks
{
    private static int passed;
    static void Check(bool ok,string name)
    {
        if (!ok) throw new Exception("FAIL " + name);
        Console.WriteLine($"OK {++passed:00}  {name}");
    }

    static void Reject(Action action,string expected,string name)
    {
        try { action(); }
        catch(PostgresException e) when (e.SqlState==expected)
        {
            Check(true,name+" · "+e.SqlState);
            return;
        }
        throw new Exception("Ожидался отказ: "+name);
    }

    // Временная база содержит копию схемы и контрольное наполнение. Рабочие данные не меняются.
    public static void Run(WebApplication app)
    {
        using var root=new Db();
        string testName="check_"+Guid.NewGuid().ToString("N");
        root.Sql("CREATE DATABASE "+testName);
        try
        {
            Environment.SetEnvironmentVariable("PGDATABASE",testName);
            Migrations.Run();
            Migrations.Run();
            using var admin=new Db();
            Environment.SetEnvironmentVariable("PGUSER","bank_app");
            Environment.SetEnvironmentVariable("PGPASSWORD",Db.Env("APP_PASSWORD"));
            using var db=new Db();
            Check(db.Sql("SELECT current_user") as string=="bank_app","Права прикладной роли");
            Check((long)admin.Sql("SELECT count(*) FROM schema_versions")! == Directory.GetFiles("sql","*.sql").Length &&
                (long)db.Sql("SELECT count(*) FROM cards WHERE daily_limit IS NOT NULL")! == 76,
                "Миграции повторяемы, все ранее выпущенные карты получили лимит");
            Check((long)db.Sql("SELECT count(*) FROM journal")! == 1532,"Воспроизводимый журнал");
            Reject(()=>db.Sql("UPDATE balances SET amount=0"),"42501","Нельзя менять остаток напрямую");
            Reject(()=>db.Sql("SELECT book('transfer',5,6,1,'обход',gen_random_uuid())"),"42501","Нет доступа к внутренней записи");
            Reject(()=>admin.Sql("DELETE FROM entries WHERE operation_id=1"),"P0001","История защищена триггером");
            Reject(()=>db.Sql("INSERT INTO operations(kind,memo) VALUES('transfer','пустая')"),"42501","Нельзя создать операцию в обход функции");
            Reject(()=>db.Sql("INSERT INTO entries VALUES (1,6,100)"),"42501","Нельзя внести одиночную проводку");
            Check(db.Sql("""
                SELECT o.id FROM operations o LEFT JOIN entries e ON e.operation_id=o.id
                GROUP BY o.id HAVING count(e.account_id)<>2 OR sum(e.delta)<>0
                """)==null,"У каждой операции две противоположные проводки");
            for(int i=1;i<=10;i++) db.Rows(Db.Report(i));
            Check((long)db.Sql($"SELECT count(*) FROM ({Db.Report(2)}) x")! == 5,"02 · пять активных счетов без движений");
            var first=db.Rows(Db.Report(6)+" LIMIT 1")[0];
            Check((long)first["Счёт"]! == 5 && (decimal)first["Остаток, ₽"]! == 50000m &&
                  first["Предыдущая"]==null,"06 · первое движение и отсутствие предыдущего");
            Check((long)db.Sql($"SELECT count(*) FROM ({Db.Report(7)}) x")! == 20,
                "07 · пять месяцев по четырём отделениям");
            Check((decimal)db.Sql($"SELECT sum(\"Приток, ₽\") FROM ({Db.Report(7)}) x")! == 6961428.41m,
                "07 · чистый приток всех отделений равен 6 961 428,41 ₽");
            var summary=db.Rows(Db.Report(10)).Single(x=>(string)x["Вид"]! == "Перевод");
            Check((long)summary["Операций"]! == 1122 && (long)summary["Сторно"]! == 12,
                "10 · 1122 перевода и 12 отмен");

            var c=new Client("Пример Павел","+79910000001",new(1989,1,1),"1234567801",new(2010,1,1));
            long id=Banking.Register(db,c);
            Check((long)db.Sql("SELECT client_id FROM documents WHERE number=@p0",c.Document)! == id,"Регистрация с паспортом");
            Reject(()=>Banking.Register(db,c with {Phone="+79910000002"}),"23505","Паспорт уникален");
            Check(db.Sql("SELECT id FROM clients WHERE phone='+79910000002'")==null,
                "Дубликат паспорта откатил уже добавленную анкету");
            Reject(()=>Banking.Register(db,c with {Born=new(2020,1,1)}),"P0001","Проверка возраста");
            Reject(()=>Banking.Register(db,c with {Phone="привет"}),"23514","Проверка телефона");
            Banking.Edit(db,id,c with {Name="Пример Пётр"});
            Check(Queries.List(db,"clients","Пётр",null,null,1).Count==1,"Редактирование и поиск");
            Reject(()=>Banking.Edit(db,id,c with {Name="Чужой паспорт",Document="9900000001"}),"23505","Ошибка второй команды UPDATE");
            Check((string)db.Sql("SELECT full_name FROM clients WHERE id=@p0",id)! == "Пример Пётр",
                "Изменение имени тоже откачено");
            db.Sql("DELETE FROM clients WHERE id=@p0",id);
            Check(db.Sql("SELECT 1 FROM documents WHERE client_id=@p0",id)==null,"Удаление анкеты и документа");
            Reject(()=>db.Sql("DELETE FROM clients WHERE id=1"),"23503","Владельца счёта удалить нельзя");
            var batch=JsonSerializer.SerializeToElement(Banking.Import(db,File.ReadAllText("examples/clients.csv")));
            Check(batch.GetProperty("accepted").GetInt32()==2 && batch.GetProperty("errors").GetArrayLength()==2,
                "Пакетная загрузка 2 + 2 с SAVEPOINT");
            long count=(long)admin.Sql("SELECT count(*) FROM accounts")!;
            Reject(()=>db.Sql("SELECT open_account(999999,1,true)"),"23503","Нет владельца при открытии");
            Check((long)admin.Sql("SELECT count(*) FROM accounts")! == count &&
                (long)admin.Sql("SELECT count(*) FROM balances")! == count,"Полный откат счёта и начального остатка");
            long a=(long)db.Sql("SELECT open_account(1,1,true)")!;
            long b=(long)db.Sql("SELECT open_account(2,2,false)")!;
            long card=(long)db.Sql("SELECT id FROM cards WHERE account_id=@p0",a)!;
            Reject(()=>db.Sql("SELECT issue_card(@p0,2)",a),"23503","Карта только уполномоченному лицу");
            Reject(()=>db.Sql("SELECT issue_card(@p0,1)",a),"23505","Одна незакрытая карта на держателя");
            var p=new Payment("deposit",a,null,1000,"Тестовый взнос",Guid.NewGuid(),null);
            Banking.Pay(db,p);
            Reject(()=>Banking.Pay(db,p),"23505","Повторный запрос с тем же UUID");
            Check(Balance(db,a)==1000,"Пополнение применилось ровно один раз");
            Reject(()=>db.Sql("SELECT change_account(@p0,'closed')",a),"P0001","Нельзя закрыть счёт с деньгами");
            Reject(()=>Banking.Pay(db,p with {Amount=0.005m,Token=Guid.NewGuid()}),"P0001","Нет долей копейки");
            db.Sql("SELECT change_card(@p0,'active',100)",card);
            var atm=p with {Kind="atm",CardId=card,Token=Guid.NewGuid(),Amount=80};
            Banking.Pay(db,atm);
            Reject(()=>Banking.Pay(db,atm with {Token=Guid.NewGuid()}),"P0001","Суточный лимит накопительный");
            db.Sql("SELECT change_card(@p0,'blocked',100)",card);
            Reject(()=>Banking.Pay(db,atm with {Token=Guid.NewGuid(),Amount=1}),"P0001","Блокировка карты");
            var transfer=p with {Kind="transfer",Target=b,Token=Guid.NewGuid(),Amount=920};
            Reject(()=>Banking.Pay(db,transfer with {Target=a}),"P0001","Запрет перевода на тот же счёт");
            CheckPairRollback(admin,db,transfer);
            long sent=Banking.Pay(db,transfer);
            Check(Balance(db,a)==0 && Balance(db,b)==920,"Перевод всего остатка");
            var bad=transfer with {Token=Guid.NewGuid()};
            Reject(()=>Banking.Pay(db,bad),"P0001","Отказ при недостатке средств");
            Check(db.Sql("SELECT 1 FROM operations WHERE request_id=@p0",bad.Token)==null && Balance(db,b)==920,
                "Нет заголовка отвергнутой операции и лишнего зачисления");
            db.Sql("SELECT reverse_payment(@p0,'тест',gen_random_uuid())",sent);
            Check(Balance(db,a)==920 && Balance(db,b)==0,"Сторно возвращает оба остатка");
            Reject(()=>db.Sql("SELECT reverse_payment(@p0,'повтор',gen_random_uuid())",sent),"23505","Двойное сторно");
            db.Sql("SELECT change_account(@p0,'blocked')",a);
            Reject(()=>Banking.Pay(db,transfer with {Token=Guid.NewGuid()}),"P0001","Блокировка счёта");
            db.Sql("SELECT change_account(@p0,'active')",a);
            Banking.Pay(db,p with {Kind="withdraw",Token=Guid.NewGuid(),Amount=920});
            db.Sql("SELECT change_account(@p0,'closed')",a);
            Check((string)db.Sql("SELECT status FROM cards WHERE id=@p0",card)! == "closed","Закрытие всех карт счёта");
            Check((long)admin.Sql("SELECT count(DISTINCT entity) FROM audit_log WHERE action='UPDATE' AND before_row<>after_row")! == 3,
                "Аудит анкет, счетов и карт");
            var before=(long)db.Sql("SELECT sum(movements)::bigint FROM branch_month")!;
            db.Sql("SELECT refresh_stats()");
            Check((long)db.Sql("SELECT sum(movements)::bigint FROM branch_month")! == before+7,"Обновление снимка после семи клиентских проводок");
            Race(admin,db,b);
            Check(db.Rows(Db.Report(9)).Count==0 && (decimal)db.Sql("SELECT sum(delta) FROM entries")! == 0,
                "Все остатки сверены, общая сумма движений нулевая");
            HttpChecks.Run(app,Check).GetAwaiter().GetResult();
            Console.WriteLine($"Пройдено проверок: {passed}");
        }
        finally
        {
            NpgsqlConnection.ClearAllPools();
            root.Sql("DROP DATABASE "+testName);
        }
    }

    static decimal Balance(Db db,long id) =>
        (decimal)db.Sql("SELECT amount FROM account_list WHERE id=@p0",id)!;

    // Только в базе теста создаём заведомую ошибку: вторая строка меньше на рубль.
    // Убеждаемся, что проверка в book отменяет в том числе уже изменённые остатки.
    static void CheckPairRollback(Db admin, Db db, Payment transfer)
    {
        admin.Sql("""
            CREATE FUNCTION wrong_credit() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF NEW.delta>0 THEN NEW.delta:=NEW.delta-1; END IF;
                RETURN NEW;
            END $$;
            CREATE TRIGGER simulate_error BEFORE INSERT ON entries
            FOR EACH ROW EXECUTE FUNCTION wrong_credit();
            """);
        Reject(()=>Banking.Pay(db,transfer),"P0001","Перевод с разными суммами отвергнут");
        admin.Sql("DROP TRIGGER simulate_error ON entries; DROP FUNCTION wrong_credit()");
        Check(Balance(db,transfer.AccountId)==920 && Balance(db,transfer.Target!.Value)==0 &&
            db.Sql("SELECT id FROM operations WHERE request_id=@p0",transfer.Token)==null,
            "Оба остатка восстановлены, операции с ошибкой нет");
    }

    static void Race(Db admin,Db db,long account)
    {
        // Контрольный антипример с отдельным ресурсом и двумя устаревшими чтениями.
        admin.Sql("CREATE TABLE bank.race_sample(amount int); INSERT INTO bank.race_sample VALUES (100); GRANT SELECT,UPDATE ON bank.race_sample TO bank_app");
        using var other=new Db();
        using(var t1=db.Conn.BeginTransaction())
        using(var t2=other.Conn.BeginTransaction())
        {
            var x=(int)db.Sql("SELECT amount FROM race_sample")!;
            var y=(int)other.Sql("SELECT amount FROM race_sample")!;
            db.Sql("UPDATE race_sample SET amount=@p0",x-80);
            t1.Commit();
            other.Sql("UPDATE race_sample SET amount=@p0",y-80);
            t2.Commit();
        }
        Check((int)db.Sql("SELECT amount FROM race_sample")! == 20,"Антипример · два успеха по 80 из 100, потеряно одно обновление");
        var p=new Payment("deposit",account,null,100,"Гонка",Guid.NewGuid(),null);
        Banking.Pay(db,p);
        var debit=p with {Kind="withdraw",Amount=80,Token=Guid.NewGuid()};
        var loser=debit with {Token=Guid.NewGuid()};
        int pid1=db.Conn.ProcessID, pid2=other.Conn.ProcessID;
        using var tx=db.Conn.BeginTransaction();
        Banking.Pay(db,debit);
        var task=Task.Run(()=>
        {
            using var competing=other.Conn.BeginTransaction();
            try { Banking.Pay(other,loser); competing.Commit(); return "unexpected"; }
            catch(PostgresException e) { competing.Rollback(); return e.SqlState+" "+Db.Message(e); }
        });
        bool waiting=SpinWait.SpinUntil(()=>
          (bool)admin.Sql("SELECT @p0=ANY(pg_blocking_pids(@p1))",pid1,pid2)!,TimeSpan.FromSeconds(6));
        tx.Commit();
        string error=task.GetAwaiter().GetResult();
        Check(waiting && pid1!=pid2,"Наблюдалась блокировка второй сессии через pg_blocking_pids");
        Check(error.StartsWith("P0001 Недостаточно") && Balance(db,account)==20 &&
              db.Sql("SELECT 1 FROM operations WHERE request_id=@p0",loser.Token)==null,
              $"Защита · один успех, второй запрос отклонён ({error}), остаток 20");
    }
}
