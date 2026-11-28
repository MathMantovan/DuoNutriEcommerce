using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Options;

namespace DuoNutri.Infra.Bling;

/// <summary>Injeta o Bearer token; em 401 renova o token uma vez e repete a chamada.</summary>
public class BlingAuthHandler(BlingTokenService tokens) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var token = await tokens.ObterAccessTokenAsync(ct);
        var copia = await ClonarAsync(request, ct);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var resp = await base.SendAsync(request, ct);
        if (resp.StatusCode != HttpStatusCode.Unauthorized) return resp;

        resp.Dispose();
        var novo = await tokens.RenovarAposRejeicaoAsync(token, ct);
        copia.Headers.Authorization = new AuthenticationHeaderValue("Bearer", novo);
        return await base.SendAsync(copia, ct);
    }

    private static async Task<HttpRequestMessage> ClonarAsync(HttpRequestMessage r, CancellationToken ct)
    {
        var c = new HttpRequestMessage(r.Method, r.RequestUri) { Version = r.Version };
        foreach (var h in r.Headers) c.Headers.TryAddWithoutValidation(h.Key, h.Value);
        if (r.Content is not null)
        {
            var bytes = await r.Content.ReadAsByteArrayAsync(ct);
            c.Content = new ByteArrayContent(bytes);
            foreach (var h in r.Content.Headers) c.Content.Headers.TryAddWithoutValidation(h.Key, h.Value);
        }
        return c;
    }
}

/// <summary>Limita a taxa de requisicoes (padrao ~3/s) espacando as chamadas.</summary>
public class BlingRateLimitHandler(IOptions<BlingOptions> options) : DelegatingHandler
{
    private readonly SemaphoreSlim _trava = new(1, 1);
    private long _proxima; // Stopwatch ticks
    private readonly TimeSpan _intervalo =
        TimeSpan.FromSeconds(1.0 / Math.Max(0.1, options.Value.RequestsPerSecond));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        await _trava.WaitAsync(ct);
        try
        {
            var agora = System.Diagnostics.Stopwatch.GetTimestamp();
            if (_proxima > agora)
            {
                var espera = TimeSpan.FromSeconds((_proxima - agora) / (double)System.Diagnostics.Stopwatch.Frequency);
                await Task.Delay(espera, ct);
            }
            _proxima = System.Diagnostics.Stopwatch.GetTimestamp()
                       + (long)(_intervalo.TotalSeconds * System.Diagnostics.Stopwatch.Frequency);
        }
        finally { _trava.Release(); }
        return await base.SendAsync(request, ct);
    }
}
