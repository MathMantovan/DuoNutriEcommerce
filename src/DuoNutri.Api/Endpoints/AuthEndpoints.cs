using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;
using DuoNutri.Infra.Bling;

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

        // `modulos` vem junto porque e o que o painel precisa saber antes de desenhar o menu: nao muda durante
        // a sessao (so com restart da API), entao nao justifica uma segunda chamada.
        app.MapGet("/auth/me", (ClaimsPrincipal u, IOptions<AdminOptions> opt) =>
            Results.Ok(new { usuario = u.Usuario(), modulos = opt.Value.Modulos }));
    }

    // Fica em /auth/bling/* mesmo com o resto da integracao em /admin/sistema/*: o link de redirecionamento
    // esta registrado no app do Bling e em docs/DEPLOY.md, e mover exigiria reconfigurar fora do repositorio.
    public static void MapBling(this WebApplication app)
    {
        const string cookie = "bling.state";
        const string destinoPainel = "/sistema/bling";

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
            var destino = (cfg["FRONTEND_URL"] ?? "/").TrimEnd('/') + destinoPainel;
            if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(state) || state != esperado)
                return Results.Redirect($"{destino}?bling=erro-state");
            try { await tokens.TrocarCodigoAsync(code); }
            catch (BlingException) { return Results.Redirect($"{destino}?bling=erro"); }
            return Results.Redirect($"{destino}?bling=ok");
        });

        app.MapGet("/auth/bling/status", async (BlingTokenService tokens) => Results.Ok(await tokens.StatusAsync()));
    }
}
