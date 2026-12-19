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
            http.DefaultRequestHeaders.Add("X-Operator","1");
            var list=await http.GetFromJsonAsync<JsonElement>("list/accounts?filter=active&sort=first&page=2");
            check(list.GetArrayLength()==11 && list[0].GetProperty("id").GetInt64()==15,
                "HTTP · фильтрация, сортировка, вторая страница и признак продолжения");
            var payment=new {kind="transfer",accountId=5,target=6,amount=1.25m,memo="Проверка API",token=Guid.NewGuid()};
            var result=await http.PostAsJsonAsync("operations",payment);
            result.EnsureSuccessStatusCode();
            var op=(await result.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt64();
            (await http.PostAsJsonAsync($"operations/{op}/reverse",new Reversal("Ошибка ввода",Guid.NewGuid()))).EnsureSuccessStatusCode();
            check((await http.GetFromJsonAsync<JsonElement>("reports/9")).GetArrayLength()==0,
                "HTTP · перевод, сторно, сверка");
        }
        finally { await app.StopAsync(); }
    }
}
