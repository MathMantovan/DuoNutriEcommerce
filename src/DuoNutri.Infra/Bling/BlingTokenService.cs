using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using DuoNutri.Core;
using DuoNutri.Infra.Data;

namespace DuoNutri.Infra.Bling;

public record BlingStatus(bool Conectado, DateTimeOffset? ExpiraEm, bool ReadOnly);

/// <summary>
/// Devolve um access token valido, renovando quando faltam menos de N minutos.
/// O refresh token muda a cada renovacao, entao o novo e sempre persistido.
/// Nunca loga tokens nem o client secret.
/// </summary>
public class BlingTokenService(
    IServiceScopeFactory scopes,
    IHttpClientFactory httpFactory,
    IOptions<BlingOptions> options,
    TimeProvider clock,
    ILogger<BlingTokenService> log)
{
    public const string ClienteAuth = "bling-auth";
    private static readonly SemaphoreSlim Trava = new(1, 1);
    private readonly BlingOptions _o = options.Value;

    public static string GerarState() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    public string MontarUrlAutorizacao(string state) =>
        $"{_o.AuthorizeUrl}?response_type=code&client_id={Uri.EscapeDataString(_o.ClientId)}&state={Uri.EscapeDataString(state)}";

    public async Task<string> ObterAccessTokenAsync(CancellationToken ct = default)
    {
        await Trava.WaitAsync(ct);
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var token = await db.BlingTokens.OrderBy(t => t.Id).FirstOrDefaultAsync(ct)
                ?? throw new BlingException("Bling nao conectado. Faca o login em /auth/bling/login.");

            var margem = TimeSpan.FromMinutes(_o.RefreshMarginMinutes);
            if (token.ExpiresAt - clock.GetUtcNow() > margem)
                return token.AccessToken;

            return await RenovarAsync(db, token, ct);
        }
        finally { Trava.Release(); }
    }

    /// <summary>Forca renovacao (usado em 401). Se outro thread ja renovou desde o token rejeitado, so o reutiliza.</summary>
    public async Task<string> RenovarAposRejeicaoAsync(string tokenRejeitado, CancellationToken ct = default)
    {
        await Trava.WaitAsync(ct);
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var token = await db.BlingTokens.OrderBy(t => t.Id).FirstOrDefaultAsync(ct)
                ?? throw new BlingException("Bling nao conectado.");
            if (token.AccessToken != tokenRejeitado) return token.AccessToken;
            return await RenovarAsync(db, token, ct);
        }
        finally { Trava.Release(); }
    }

    public async Task TrocarCodigoAsync(string code, CancellationToken ct = default)
    {
        var resp = await PostTokenAsync(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
        }, ct);

        await Trava.WaitAsync(ct);
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var token = await db.BlingTokens.OrderBy(t => t.Id).FirstOrDefaultAsync(ct);
            if (token is null) { token = new BlingToken(); db.BlingTokens.Add(token); }
            Aplicar(token, resp);
            await db.SaveChangesAsync(ct);
        }
        finally { Trava.Release(); }
        log.LogInformation("Bling conectado; token salvo.");
    }

    public async Task<BlingStatus> StatusAsync(CancellationToken ct = default)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var token = await db.BlingTokens.AsNoTracking().OrderBy(t => t.Id).FirstOrDefaultAsync(ct);
        return new BlingStatus(token is not null, token?.ExpiresAt, _o.ReadOnly);
    }

    private async Task<string> RenovarAsync(AppDbContext db, BlingToken token, CancellationToken ct)
    {
        var resp = await PostTokenAsync(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = token.RefreshToken,
        }, ct);
        Aplicar(token, resp);
        await db.SaveChangesAsync(ct);
        log.LogInformation("Token do Bling renovado; expira em {Expira:u}", token.ExpiresAt);
        return token.AccessToken;
    }

    private void Aplicar(BlingToken token, BlingTokenResposta r)
    {
        token.AccessToken = r.AccessToken;
        token.RefreshToken = r.RefreshToken;
        token.ExpiresAt = clock.GetUtcNow().AddSeconds(r.ExpiresIn);
        token.UpdatedAt = clock.GetUtcNow();
    }

    private async Task<BlingTokenResposta> PostTokenAsync(Dictionary<string, string> form, CancellationToken ct)
    {
        var http = httpFactory.CreateClient(ClienteAuth);
        using var req = new HttpRequestMessage(HttpMethod.Post, _o.TokenUrl) { Content = new FormUrlEncodedContent(form) };
        var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{_o.ClientId}:{_o.ClientSecret}"));
        req.Headers.Authorization = new AuthenticationHeaderValue("Basic", basic);
        req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));

        using var resp = await http.SendAsync(req, ct);
        if (!resp.IsSuccessStatusCode)
            // Nao inclui o corpo na mensagem: pode ecoar credenciais.
            throw new BlingException($"Falha ao obter token do Bling (HTTP {(int)resp.StatusCode}).", (int)resp.StatusCode);

        var body = await resp.Content.ReadAsStringAsync(ct);
        var r = JsonSerializer.Deserialize<BlingTokenResposta>(body)
            ?? throw new BlingException("Resposta de token invalida.");
        if (string.IsNullOrEmpty(r.AccessToken) || string.IsNullOrEmpty(r.RefreshToken))
            throw new BlingException("Resposta de token sem access/refresh token.");
        return r;
    }
}
