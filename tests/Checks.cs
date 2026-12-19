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
            Reject(()=>db.Sql("SELECT change_account(@p0,'closed')",a),"P0001","Нельзя закрыть счёт с деньгами");
            db.Sql("SELECT change_card(@p0,'active',100)",card);
            var atm=p with {Kind="atm",CardId=card,Token=Guid.NewGuid(),Amount=80};
            Banking.Pay(db,atm);
            var transfer=p with {Kind="transfer",Target=b,Token=Guid.NewGuid(),Amount=920};
            long sent=Banking.Pay(db,transfer);
            db.Sql("SELECT reverse_payment(@p0,'тест',gen_random_uuid())",sent);
            Check(Balance(db,a)==920 && Balance(db,b)==0,"Сторно возвращает оба остатка");
            Reject(()=>db.Sql("SELECT reverse_payment(@p0,'повтор',gen_random_uuid())",sent),"23505","Двойное сторно");
            db.Sql("SELECT change_account(@p0,'blocked')",a);
            Reject(()=>Banking.Pay(db,transfer with {Token=Guid.NewGuid()}),"P0001","Блокировка счёта");
            db.Sql("SELECT change_account(@p0,'active')",a);
            Banking.Pay(db,p with {Kind="withdraw",Token=Guid.NewGuid(),Amount=920});
            db.Sql("SELECT change_account(@p0,'closed')",a);
            Check((string)db.Sql("SELECT status FROM cards WHERE id=@p0",card)! == "closed","Закрытие всех карт счёта");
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
