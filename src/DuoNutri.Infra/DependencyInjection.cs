using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using DuoNutri.Infra.Bling;
using DuoNutri.Infra.Data;
using DuoNutri.Infra.Importacoes;
using DuoNutri.Infra.Services;
using DuoNutri.Infra.Sync;
using Polly;

namespace DuoNutri.Infra;

public static class DependencyInjection
{
    public static IServiceCollection AddInfra(this IServiceCollection s, IConfiguration cfg)
    {
        s.AddDbContext<AppDbContext>(o => o.UseNpgsql(
            cfg.GetConnectionString("Default") ?? throw new InvalidOperationException("ConnectionStrings:Default ausente.")));

        s.Configure<BlingOptions>(o => ConfigurarBling(o, cfg));
        s.AddSingleton(TimeProvider.System);

        s.AddHttpClient(BlingTokenService.ClienteAuth);
        s.AddSingleton<BlingTokenService>();
        s.AddTransient<BlingAuthHandler>();
        s.AddSingleton<BlingRateLimiter>();          // estado do limite: um so por processo
        s.AddTransient<BlingRateLimitHandler>();     // handler: o HttpClientFactory exige instancia nova por cadeia

        var cliente = s.AddHttpClient<IBlingClient, BlingClient>();
        cliente.AddHttpMessageHandler<BlingAuthHandler>();
        cliente.AddResilienceHandler("bling", (b, ctx) =>
            {
                var o = ctx.ServiceProvider.GetRequiredService<Microsoft.Extensions.Options.IOptions<BlingOptions>>().Value;
                b.AddTimeout(TimeSpan.FromSeconds(o.TimeoutSeconds));
                var retry = new HttpRetryStrategyOptions
                {
                    MaxRetryAttempts = o.MaxRetries,
                    BackoffType = DelayBackoffType.Exponential,
                    UseJitter = true,
                    Delay = TimeSpan.FromMilliseconds(o.RetryBaseDelayMs),
                    ShouldRetryAfterHeader = true,
                    // 429, 408 e 5xx. POST nao e repetido (evita lancar estoque em duplicidade); o Hangfire cuida.
                };
                retry.DisableForUnsafeHttpMethods();
                b.AddRetry(retry);
            });
        cliente.AddHttpMessageHandler<BlingRateLimitHandler>();

        s.AddScoped<SyncService>();
        s.AddScoped<SyncJobs>();
        s.AddScoped<MovimentacaoService>();
        s.AddScoped<MargemService>();
        s.AddScoped<DashboardService>();
        s.AddScoped<EstoqueService>();
        s.AddScoped<FinanceiroService>();
        s.AddScoped<VendaDiretaService>();
        s.AddScoped<ImportacaoService>();
        s.Configure<DuoNutri.Infra.Pagamentos.MercadoPagoOptions>(cfg.GetSection(DuoNutri.Infra.Pagamentos.MercadoPagoOptions.Secao));
        s.Configure<DuoNutri.Infra.Email.EmailOptions>(cfg.GetSection(DuoNutri.Infra.Email.EmailOptions.Secao));
        if (!string.IsNullOrWhiteSpace(cfg["MercadoPago:AccessToken"]))
            s.AddHttpClient<DuoNutri.Infra.Pagamentos.IPaymentGateway, DuoNutri.Infra.Pagamentos.MercadoPagoGateway>(c => c.Timeout = TimeSpan.FromSeconds(30));
        else if (cfg.GetValue<bool>("Pagamentos:Fake"))
            s.AddSingleton<DuoNutri.Infra.Pagamentos.IPaymentGateway, DuoNutri.Infra.Pagamentos.FakePaymentGateway>();   // SOMENTE dev/testes
        else
            s.AddSingleton<DuoNutri.Infra.Pagamentos.IPaymentGateway, DuoNutri.Infra.Pagamentos.GatewayNaoConfigurado>();  // producao sem credenciais: nunca aprova nada
        s.AddSingleton<DuoNutri.Infra.Email.IEmailSender, DuoNutri.Infra.Email.SmtpEmailSender>();
        s.AddScoped<CheckoutService>();
        s.AddScoped<CheckoutJobs>();
        s.AddScoped<AlertasService>();
        s.AddScoped<DreService>();
        s.AddScoped<EmbalagemService>();
        s.AddScoped<CatalogoService>();
        s.AddScoped<CatalogoJobs>();
        s.AddScoped<DbSeeder>();
        return s;
    }

    private static void ConfigurarBling(BlingOptions o, IConfiguration c)
    {
        c.GetSection(BlingOptions.Secao).Bind(o);
        string? V(string k) => c[k];
        if (V("BLING_CLIENT_ID") is { Length: > 0 } id) o.ClientId = id;
        if (V("BLING_CLIENT_SECRET") is { Length: > 0 } sec) o.ClientSecret = sec;
        if (V("BLING_REDIRECT_URI") is { Length: > 0 } uri) o.RedirectUri = uri;
        if (bool.TryParse(V("BLING_READ_ONLY"), out var ro)) o.ReadOnly = ro;
        if (long.TryParse(V("BLING_DEPOSITO_ID"), out var dep)) o.DepositoId = dep;
        if (V("BLING_SKUS_PILOTO") is { Length: > 0 } piloto) o.SkusPiloto = piloto.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (long.TryParse(V("BLING_LOJA_PROPRIO_ID"), out var lp)) o.LojaProprioId = lp;
        if (double.TryParse(V("BLING_REQUESTS_PER_SECOND"), System.Globalization.CultureInfo.InvariantCulture, out var rps)) o.RequestsPerSecond = rps;
    }
}
