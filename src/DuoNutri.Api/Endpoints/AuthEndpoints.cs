using System.Security.Claims;
using Hangfire;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using DuoNutri.Core;
using DuoNutri.Infra.Bling;
using DuoNutri.Infra.Data;
using DuoNutri.Infra.Sync;

namespace DuoNutri.Api.Endpoints;

public record LoginRequest(string Usuario, string Senha);

public static class AuthEndpoints
{
    public static string Usuario(this ClaimsPrincipal u) => u.Identity?.Name ?? "admin";

    public static void MapAuth(this WebApplication app)
    {
        app.MapPost("/auth/login", async (LoginRequest r, HttpContext ctx, IOptions<AdminOptions> opt, ILogger<AdminOptions> log) =>
        {
            var admin = opt.Value;
            if (!admin.Configurado)
                return Results.Problem("Usuario administrador nao configurado (Admin__PasswordHash).", statusCode: 503);
            if (!admin.Validar(r.Usuario ?? "", r.Senha ?? ""))
            {
                log.LogWarning("Login invalido para o usuario {Usuario} de {Ip}", r.Usuario, ctx.Connection.RemoteIpAddress);
                await Task.Delay(800);   // freia tentativa em massa
                return Results.Json(new { erro = "Usuario ou senha invalidos." }, statusCode: 401);
            }
            var id = new ClaimsIdentity([new Claim(ClaimTypes.Name, admin.Username)], CookieAuthenticationDefaults.AuthenticationScheme);
            await ctx.SignInAsync(new ClaimsPrincipal(id), new AuthenticationProperties { IsPersistent = true });
            return Results.Ok(new { usuario = admin.Username });
        }).AllowAnonymous().RequireRateLimiting("login");

        app.MapPost("/auth/logout", async (HttpContext ctx) =>
        {
            await ctx.SignOutAsync();
            return Results.NoContent();
        });

        app.MapGet("/auth/me", (ClaimsPrincipal u) => Results.Ok(new { usuario = u.Usuario() }));
    }

    public static void MapBling(this WebApplication app)
    {
        const string cookie = "bling.state";

        app.MapGet("/auth/bling/login", (HttpContext ctx, BlingTokenService tokens, IOptions<BlingOptions> o) =>
        {
            if (string.IsNullOrEmpty(o.Value.ClientId)) return Results.Problem("BLING_CLIENT_ID nao configurado.", statusCode: 503);
            var state = BlingTokenService.GerarState();
            ctx.Response.Cookies.Append(cookie, state, new CookieOptions
            {
                HttpOnly = true, SameSite = SameSiteMode.Lax, MaxAge = TimeSpan.FromMinutes(10), Secure = ctx.Request.IsHttps,
            });
            return Results.Redirect(tokens.MontarUrlAutorizacao(state));
        });

        app.MapGet("/auth/bling/callback", async (string? code, string? state, HttpContext ctx, BlingTokenService tokens, IConfiguration cfg) =>
        {
            var esperado = ctx.Request.Cookies[cookie];
            ctx.Response.Cookies.Delete(cookie);
            var destino = cfg["FRONTEND_URL"] ?? "/";
            if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(state) || state != esperado)
                return Results.Redirect($"{destino.TrimEnd('/')}/configuracoes?bling=erro-state");
            try { await tokens.TrocarCodigoAsync(code); }
            catch (BlingException) { return Results.Redirect($"{destino.TrimEnd('/')}/configuracoes?bling=erro"); }
            return Results.Redirect($"{destino.TrimEnd('/')}/configuracoes?bling=ok");
        });

        app.MapGet("/auth/bling/status", async (BlingTokenService tokens) => Results.Ok(await tokens.StatusAsync()));
    }

    public static void MapSync(this WebApplication app)
    {
        app.MapPost("/sync/{recurso}", (string recurso, IBackgroundJobClient jobs) =>
        {
            var r = recurso.ToLowerInvariant();
            if (r == "tudo")
            {
                // Ordem importa: canais/produtos antes de pedidos/estoque.
                var a = jobs.Enqueue<SyncJobs>(j => j.Canais(default));
                var b = jobs.ContinueJobWith<SyncJobs>(a, j => j.Produtos(default));
                var c = jobs.ContinueJobWith<SyncJobs>(b, j => j.Pedidos(default));
                jobs.ContinueJobWith<SyncJobs>(c, j => j.Estoque(default));
                return Results.Accepted(value: new { enfileirado = Recursos.Todos });
            }
            switch (r)
            {
                case Recursos.Canais: jobs.Enqueue<SyncJobs>(j => j.Canais(default)); break;
                case Recursos.Produtos: jobs.Enqueue<SyncJobs>(j => j.Produtos(default)); break;
                case Recursos.Pedidos: jobs.Enqueue<SyncJobs>(j => j.Pedidos(default)); break;
                case Recursos.Estoque: jobs.Enqueue<SyncJobs>(j => j.Estoque(default)); break;
                default: return Results.BadRequest(new { erro = $"Recurso desconhecido: {recurso}" });
            }
            return Results.Accepted(value: new { enfileirado = new[] { r } });
        });

        app.MapGet("/sync/estado", async (AppDbContext db) =>
            Results.Ok(await db.SyncEstados.AsNoTracking().OrderBy(s => s.Recurso)
                .Select(s => new { s.Recurso, s.UltimaExecucaoOk, s.UltimoResumo }).ToListAsync()));

        app.MapGet("/config", async (BlingTokenService tokens, AppDbContext db) =>
        {
            var estado = await db.SyncEstados.AsNoTracking().OrderBy(s => s.Recurso)
                .Select(s => new { s.Recurso, s.UltimaExecucaoOk, s.UltimoResumo }).ToListAsync();
            return Results.Ok(new { bling = await tokens.StatusAsync(), sincronizacoes = estado });
        });
    }
}
