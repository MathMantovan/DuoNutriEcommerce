using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using DuoNutri.Infra;
using DuoNutri.Infra.Data;

namespace DuoNutri.Infra.Tests;

public class RelogioFixo(DateTimeOffset agora) : TimeProvider
{
    public DateTimeOffset Agora { get; set; } = agora;
    public override DateTimeOffset GetUtcNow() => Agora;
}

/// <summary>Handler fake: responde por fila de respostas e registra as requisicoes.</summary>
public class HandlerFake : HttpMessageHandler
{
    public List<(HttpMethod Metodo, string Url, string? Auth)> Chamadas { get; } = new();
    private readonly Func<HttpRequestMessage, int, HttpResponseMessage> _resp;
    public HandlerFake(Func<HttpRequestMessage, int, HttpResponseMessage> resp) => _resp = resp;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
    {
        Chamadas.Add((r.Method, r.RequestUri!.ToString(), r.Headers.Authorization?.ToString()));
        return Task.FromResult(_resp(r, Chamadas.Count));
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode s = HttpStatusCode.OK) =>
        new(s) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
}

public static class Infra
{
    public static AppDbContext NovoDb(string? nome = null) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(nome ?? Guid.NewGuid().ToString()).Options);

    /// <summary>Container de DI completo (Infra) com banco em memoria e handlers HTTP fakes.</summary>
    public static ServiceProvider Container(HandlerFake? api = null, HandlerFake? auth = null, TimeProvider? relogio = null,
        Dictionary<string, string?>? cfg = null, Action<IServiceCollection>? ajustar = null)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = "Host=nao-usado",
            ["Bling:ClientId"] = "cid", ["Bling:ClientSecret"] = "segredo",
            ["Bling:RequestsPerSecond"] = "1000", ["Bling:RetryBaseDelayMs"] = "1", ["Bling:MaxRetries"] = "3",
            ["Bling:ReadOnly"] = "false",
        }.Concat(cfg ?? new()).GroupBy(k => k.Key).ToDictionary(g => g.Key, g => g.Last().Value)).Build();

        var s = new ServiceCollection();
        s.AddLogging();
        s.AddSingleton<Microsoft.Extensions.Configuration.IConfiguration>(config);
        s.AddInfra(config);
        var nome = Guid.NewGuid().ToString();
        s.RemoveAll<DbContextOptions<AppDbContext>>();
        s.RemoveAll<Microsoft.EntityFrameworkCore.Infrastructure.IDbContextOptionsConfiguration<AppDbContext>>();
        s.RemoveAll<AppDbContext>();
        s.AddDbContext<AppDbContext>(o => o.UseInMemoryDatabase(nome));
        if (relogio is not null) { s.RemoveAll<TimeProvider>(); s.AddSingleton(relogio); }
        if (api is not null)
            s.AddHttpClient<DuoNutri.Infra.Bling.IBlingClient, DuoNutri.Infra.Bling.BlingClient>()
                .ConfigurePrimaryHttpMessageHandler(() => api);
        if (auth is not null)
            s.AddHttpClient(DuoNutri.Infra.Bling.BlingTokenService.ClienteAuth).ConfigurePrimaryHttpMessageHandler(() => auth);
        ajustar?.Invoke(s);
        return s.BuildServiceProvider();
    }
}
