using System.Net;
using System.Text.Json;

static class HttpChecks
{
    // Настоящий Kestrel со случайным портом на loopback, с той же тестовой БД.
    public static async Task Run(WebApplication app,Action<bool,string> check)
    {
        app.Urls.Add("http://127.0.0.1:0");
        await app.StartAsync();
        try
        {
            using var http=new HttpClient { BaseAddress=new Uri(app.Urls.Single()+"/api/") };
            var c=new Client("Тест Интерфейса","+79161112099",new(1990,1,1),"4500900001",new(2010,1,1));
            var forbidden=await http.PostAsJsonAsync("clients",c);
            check(forbidden.StatusCode==HttpStatusCode.Forbidden,"HTTP · запрос записи без заголовка отклонён");
            http.DefaultRequestHeaders.Add("X-Operator","1");
            var created=await http.PostAsJsonAsync("clients",c);
            created.EnsureSuccessStatusCode();
            var id=(await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt64();
            (await http.PutAsJsonAsync($"clients/{id}",c with { Name="Тест Изменённый" })).EnsureSuccessStatusCode();
            var found=await http.GetFromJsonAsync<JsonElement>("list/clients?q=изменённый");
            check(found.GetArrayLength()==1 && found[0].GetProperty("id").GetInt64()==id,
                "HTTP · создание, изменение, регистронезависимый поиск");
            (await http.DeleteAsync($"clients/{id}")).EnsureSuccessStatusCode();
            check((await http.GetFromJsonAsync<JsonElement>("list/clients?q=изменённый")).GetArrayLength()==0,
                "HTTP · удаление и повторное чтение");
            var list=await http.GetFromJsonAsync<JsonElement>("list/accounts?filter=active&sort=first&page=2");
            check(list.GetArrayLength()==11 && list[0].GetProperty("id").GetInt64()==15,
                "HTTP · фильтрация, сортировка, вторая страница и признак продолжения");
            var payment=new {kind="transfer",accountId=5,target=6,amount=1.25m,memo="Проверка API",token=Guid.NewGuid()};
            var result=await http.PostAsJsonAsync("operations",payment);
            result.EnsureSuccessStatusCode();
            var op=(await result.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt64();
            var entries=await http.GetFromJsonAsync<JsonElement>($"operations/{op}/entries");
            check(entries.GetArrayLength()==2 &&
                  entries[0].GetProperty("delta").GetDecimal()==-1.25m &&
                  entries[1].GetProperty("delta").GetDecimal()==1.25m &&
                  entries[1].GetProperty("total").GetDecimal()==0,
                  "HTTP · у перевода две проводки, −1,25 и +1,25 ₽, сумма равна нулю");
            check((await http.PostAsJsonAsync("operations",payment)).StatusCode==HttpStatusCode.Conflict,
                "HTTP · 409 при повторной отправке");
            (await http.PostAsJsonAsync($"operations/{op}/reverse",new Reversal("Ошибка ввода",Guid.NewGuid()))).EnsureSuccessStatusCode();
            check((await http.GetFromJsonAsync<JsonElement>("reports/9")).GetArrayLength()==0,
                "HTTP · перевод, сторно, сверка");
            using var csv=new StringContent(await File.ReadAllTextAsync("examples/clients.csv"));
            var response=await http.PostAsync("import",csv);
            response.EnsureSuccessStatusCode();
            check((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accepted").GetInt32()==0,
                "HTTP · повторная загрузка не создала дубликаты");
            // Дополнительные проверки используют новую анкету и отдельный перевод.
            var again=await http.PostAsJsonAsync("clients",c);
            again.EnsureSuccessStatusCode();
            id=(await again.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt64();
            var younger=c with {Born=new(2000,1,1), Issued=new(2016,1,1)};
            (await http.PutAsJsonAsync($"clients/{id}",younger)).EnsureSuccessStatusCode();
            var changed=await http.GetFromJsonAsync<JsonElement>("list/clients?q=79161112099");
            check(changed[0].GetProperty("born").Deserialize<DateOnly>()==younger.Born &&
                  changed[0].GetProperty("issued_on").Deserialize<DateOnly>()==younger.Issued,
                  "HTTP · одновременное изменение даты рождения и выдачи паспорта");
            (await http.PutAsJsonAsync($"clients/{id}",c)).EnsureSuccessStatusCode();
            var invalid=await http.PutAsJsonAsync($"clients/{id}",younger with {Issued=new(2013,1,1)});
            var saved=await http.GetFromJsonAsync<JsonElement>("list/clients?q=79161112099");
            check(invalid.StatusCode==HttpStatusCode.UnprocessableEntity &&
                  saved[0].GetProperty("born").Deserialize<DateOnly>()==c.Born &&
                  saved[0].GetProperty("issued_on").Deserialize<DateOnly>()==c.Issued,
                  "HTTP · при недопустимой паре дат обе даты сохранены без изменений");
            var missing=await http.PostAsJsonAsync("operations",
                new {payment.kind,payment.accountId,payment.target,payment.amount,payment.memo});
            check(missing.StatusCode==HttpStatusCode.BadRequest,"HTTP · платёж без token отклонён");
            var another=await http.PostAsJsonAsync("operations",payment with {token=Guid.NewGuid()});
            another.EnsureSuccessStatusCode();
            op=(await another.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt64();
            var empty=await http.PostAsJsonAsync($"operations/{op}/reverse",new Reversal("Ошибка ввода",Guid.Empty));
            check(empty.StatusCode==HttpStatusCode.BadRequest,"HTTP · сторно с нулевым token отклонено");
            (await http.PostAsJsonAsync($"operations/{op}/reverse",new Reversal("Ошибка ввода",Guid.NewGuid()))).EnsureSuccessStatusCode();
            using var mixed=new StringContent("name;phone;born;document;issued\n"+
                "Орлова Алина;+79993000010;1999-02-13;8850000021;2019-01-03\n"+
                "Василь\0ев Пётр;+79993000011;1999-02-13;8850000022;2019-01-03");
            var partial=await http.PostAsync("import",mixed);
            partial.EnsureSuccessStatusCode();
            var stats=await partial.Content.ReadFromJsonAsync<JsonElement>();
            check(stats.GetProperty("accepted").GetInt32()==1 && stats.GetProperty("errors").GetArrayLength()==1 &&
                  (await http.GetFromJsonAsync<JsonElement>("list/clients?q=79993000010")).GetArrayLength()==1,
                  "HTTP · нулевой символ в CSV отклоняет только ошибочную строку");
        }
        finally { await app.StopAsync(); }
    }
}
