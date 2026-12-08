using System.Text.Json.Serialization;
using Hangfire;
using Hangfire.PostgreSql;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using DuoNutri.Api;
using DuoNutri.Api.Endpoints;
using DuoNutri.Infra;
using DuoNutri.Infra.Data;
using DuoNutri.Infra.Sync;
using Serilog;

if (args.Length >= 2 && args[0] == "hash-password")
{
    Console.WriteLine(Senha.Hash(args[1]));
    return;
}

CarregarDotEnv();

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((ctx, lc) => lc
    .ReadFrom.Configuration(ctx.Configuration)
    .MinimumLevel.Information()
    .MinimumLevel.Override("Microsoft.AspNetCore", Serilog.Events.LogEventLevel.Warning)
    .MinimumLevel.Override("Microsoft.EntityFrameworkCore", Serilog.Events.LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File("logs/painel-.log", rollingInterval: RollingInterval.Day, retainedFileCountLimit: 14));

DuoNutri.Infra.Data.TokenProtector.Configurar(builder.Configuration["Security:TokenKey"]);
builder.Services.AddInfra(builder.Configuration);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    o.AddPolicy("checkout", ctx => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) }));
    o.AddPolicy("login", ctx => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "?",
        _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1) }));
});
builder.Services.AddAdminOptions(builder.Configuration, builder.Environment.IsDevelopment());   // senha em texto so em Development
builder.Services.AddChavesDeSessao(builder.Configuration);
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(o =>
    {
        o.Cookie.Name = "painel.auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.ExpireTimeSpan = TimeSpan.FromDays(7);
        o.SlidingExpiration = true;
        // API: nunca redirecionar para pagina de login.
        o.Events.OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; };
        o.Events.OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; };
    });
builder.Services.AddAuthorizationBuilder()
    .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser().Build());

var conn = builder.Configuration.GetConnectionString("Default")!;
var syncOn = builder.Configuration.GetValue("Sync:Habilitado", true);
builder.Services.AddHangfire(c => c
    .SetDataCompatibilityLevel(CompatibilityLevel.Version_180)
    .UseSimpleAssemblyNameTypeSerializer()
    .UseRecommendedSerializerSettings()
    .UsePostgreSqlStorage(o => o.UseNpgsqlConnection(conn)));
builder.Services.AddHangfireServer(o => o.WorkerCount = 2);

builder.Services.Configure<Microsoft.AspNetCore.Builder.ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedFor | Microsoft.AspNetCore.HttpOverrides.ForwardedHeaders.XForwardedProto;
    o.KnownIPNetworks.Clear(); o.KnownProxies.Clear();   // a API so e publicada atras do Caddy na rede interna do compose
});

var app = builder.Build();

app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment() && !DuoNutri.Infra.Data.TokenProtector.Ativo)
    app.Logger.LogWarning("Security:TokenKey nao configurada: tokens do Bling ficam em texto puro no banco. Defina a chave (openssl rand -base64 32).");
if (!app.Environment.IsDevelopment() && string.IsNullOrWhiteSpace(app.Configuration["MercadoPago:AccessToken"]))
    app.Logger.LogWarning("MercadoPago:AccessToken nao configurado: o checkout recusara todos os pagamentos.");
var adminCfg = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<AdminOptions>>().Value;
if (!app.Environment.IsDevelopment())
{
    if (!string.IsNullOrEmpty(adminCfg.Password))
        app.Logger.LogWarning("Admin__Password e ignorada fora de Development. Defina Admin__PasswordHash (dotnet run --project src/DuoNutri.Api -- hash-password \"senha\").");
    if (string.IsNullOrWhiteSpace(app.Configuration["DataProtection:Pasta"]))
        app.Logger.LogWarning("DataProtection:Pasta nao configurada: as chaves do cookie de login se perdem quando o container e recriado e todos saem do painel a cada deploy.");
}
if (!adminCfg.Configurado)
    app.Logger.LogWarning("Nenhum usuario administrador utilizavel: /auth/login respondera 503.");

app.UseSerilogRequestLogging();
app.UseRateLimiter();
var pastaMedia = Path.GetFullPath(app.Configuration["Media:Pasta"] ?? "media");
Directory.CreateDirectory(pastaMedia);
app.UseStaticFiles(new StaticFileOptions { FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(pastaMedia), RequestPath = "/media" });
app.UseAuthentication();
app.UseAuthorization();

// Migrations e dados base.
var migrar = app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("MIGRATE_ON_STARTUP");
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (migrar)
    {
        await EsperarBancoAsync(db, app.Logger);
        await db.Database.MigrateAsync();
    }
    if (migrar)
    {
        var seeder = scope.ServiceProvider.GetRequiredService<DbSeeder>();
        await seeder.GarantirBaseAsync();
        if (app.Configuration.GetValue<bool>("SEED_VITRINE")) await seeder.SeedVitrineAsync();
        if (app.Configuration.GetValue<bool>("SEED_FAKE_DATA")) await seeder.SeedFicticioAsync();
    }
}

var permitirRedePrivada = app.Configuration.GetValue<bool>("HANGFIRE_ALLOW_DOCKER_NETWORK");
app.MapHangfireDashboard("/hangfire", new DashboardOptions
{
    Authorization = [new HangfireLocalFilter(permitirRedePrivada)],
    IsReadOnlyFunc = _ => false,
});

if (syncOn) AgendarJobs(app);

app.MapGet("/health", async (AppDbContext db, CancellationToken ct) =>
{
    var banco = await db.Database.CanConnectAsync(ct);
    return Results.Json(new { status = banco ? "ok" : "degradado", banco }, statusCode: banco ? 200 : 503);
}).AllowAnonymous();

// Autenticacao e o shell do painel: nao pertencem a modulo nenhum.
app.MapAuth();
app.MapBling();
app.MapShell();

// Modulos do painel. Um prefixo por modulo, para a fronteira existir na rota e nao so no menu.
app.MapInicio();
app.MapLoja();
app.MapEstoque();
app.MapVendas();
app.MapFinanceiro();
app.MapSistema();

// Publico: vitrine, checkout e webhooks.
app.MapCatalogoLoja();
app.MapCheckout();
app.MapBlingWebhook();

app.Run();

static void AgendarJobs(WebApplication app)
{
    var m = app.Services.GetRequiredService<IRecurringJobManager>();
    var tz = DuoNutri.Infra.Fuso.Brasil;
    var o = new RecurringJobOptions { TimeZone = tz };
    m.AddOrUpdate<DuoNutri.Infra.Services.CheckoutJobs>("expirar-reservas", j => j.ExpirarReservas(default), "*/5 * * * *", o);
    m.AddOrUpdate<SyncJobs>("sync-canais", j => j.Canais(default), Cron.Daily(3), o);
    m.AddOrUpdate<SyncJobs>("sync-produtos", j => j.Produtos(default), Cron.Hourly(), o);
    m.AddOrUpdate<SyncJobs>("sync-pedidos", j => j.Pedidos(default), "*/10 * * * *", o);
    m.AddOrUpdate<SyncJobs>("sync-estoque", j => j.Estoque(default), "*/15 * * * *", o);
}

static async Task EsperarBancoAsync(AppDbContext db, Microsoft.Extensions.Logging.ILogger log)
{
    for (var i = 1; i <= 20; i++)
    {
        if (await db.Database.CanConnectAsync()) return;
        log.LogWarning("Aguardando o banco ficar disponivel ({Tentativa}/20)...", i);
        await Task.Delay(2000);
    }
}

// Le .env da raiz do repositorio (sobe diretorios) para `dotnet run` local; variaveis ja definidas vencem.
static void CarregarDotEnv()
{
    var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (dir is not null)
    {
        var f = Path.Combine(dir.FullName, ".env");
        if (File.Exists(f))
        {
            foreach (var linha in File.ReadAllLines(f))
            {
                var l = linha.Trim();
                if (l.Length == 0 || l.StartsWith('#')) continue;
                var i = l.IndexOf('=');
                if (i <= 0) continue;
                var k = l[..i].Trim(); var v = l[(i + 1)..].Trim().Trim('"');
                if (Environment.GetEnvironmentVariable(k) is null) Environment.SetEnvironmentVariable(k, v);
            }
            return;
        }
        dir = dir.Parent;
    }
}

public partial class Program;
