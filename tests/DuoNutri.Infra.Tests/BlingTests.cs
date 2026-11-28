using System.Net;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using DuoNutri.Core;
using DuoNutri.Infra.Bling;
using DuoNutri.Infra.Data;

namespace DuoNutri.Infra.Tests;

public class BlingTokenServiceTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    private static async Task Semear(ServiceProvider sp, string acc, string refresh, DateTimeOffset expira)
    {
        using var s = sp.CreateScope();
        var db = s.ServiceProvider.GetRequiredService<AppDbContext>();
        db.BlingTokens.Add(new BlingToken { AccessToken = acc, RefreshToken = refresh, ExpiresAt = expira, UpdatedAt = Agora });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Token_valido_nao_renova()
    {
        var auth = new HandlerFake((_, _) => throw new Exception("nao deveria chamar"));
        using var sp = Infra.Container(auth: auth, relogio: new RelogioFixo(Agora));
        await Semear(sp, "A1", "R1", Agora.AddHours(1));

        (await sp.GetRequiredService<BlingTokenService>().ObterAccessTokenAsync()).Should().Be("A1");
        auth.Chamadas.Should().BeEmpty();
    }

    [Fact]
    public async Task Renova_quando_faltam_menos_de_5_min_e_persiste_o_novo_refresh_token()
    {
        var auth = new HandlerFake((r, _) => HandlerFake.Json("""{"access_token":"A2","refresh_token":"R2","expires_in":21600}"""));
        using var sp = Infra.Container(auth: auth, relogio: new RelogioFixo(Agora));
        await Semear(sp, "A1", "R1", Agora.AddMinutes(4));

        (await sp.GetRequiredService<BlingTokenService>().ObterAccessTokenAsync()).Should().Be("A2");

        auth.Chamadas.Should().ContainSingle();
        auth.Chamadas[0].Auth.Should().StartWith("Basic ");
        using var s = sp.CreateScope();
        var t = s.ServiceProvider.GetRequiredService<AppDbContext>().BlingTokens.Single();
        t.AccessToken.Should().Be("A2");
        t.RefreshToken.Should().Be("R2");
        t.ExpiresAt.Should().Be(Agora.AddSeconds(21600));
    }

    [Fact]
    public async Task Chamadas_concorrentes_renovam_uma_unica_vez()
    {
        var auth = new HandlerFake((r, _) => HandlerFake.Json("""{"access_token":"A2","refresh_token":"R2","expires_in":21600}"""));
        using var sp = Infra.Container(auth: auth, relogio: new RelogioFixo(Agora));
        await Semear(sp, "A1", "R1", Agora.AddMinutes(1));
        var svc = sp.GetRequiredService<BlingTokenService>();

        var tokens = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => svc.ObterAccessTokenAsync()));

        tokens.Should().OnlyContain(t => t == "A2");
        auth.Chamadas.Should().HaveCount(1);
    }

    [Fact]
    public async Task Falha_na_renovacao_nao_vaza_o_corpo_da_resposta()
    {
        var auth = new HandlerFake((_, _) => HandlerFake.Json("""{"error":"invalid_grant","client_secret":"segredo"}""", HttpStatusCode.BadRequest));
        using var sp = Infra.Container(auth: auth, relogio: new RelogioFixo(Agora));
        await Semear(sp, "A1", "R1", Agora.AddMinutes(1));

        var act = () => sp.GetRequiredService<BlingTokenService>().ObterAccessTokenAsync();
        var ex = await act.Should().ThrowAsync<BlingException>();
        ex.Which.Message.Should().NotContain("segredo");
    }

    [Fact]
    public async Task Sem_conexao_pede_login()
    {
        using var sp = Infra.Container(relogio: new RelogioFixo(Agora));
        var act = () => sp.GetRequiredService<BlingTokenService>().ObterAccessTokenAsync();
        (await act.Should().ThrowAsync<BlingException>()).Which.Message.Should().Contain("nao conectado");
    }

    [Fact]
    public async Task Troca_do_code_salva_tokens_e_status_fica_conectado()
    {
        var auth = new HandlerFake((r, _) => HandlerFake.Json("""{"access_token":"A","refresh_token":"R","expires_in":3600}"""));
        using var sp = Infra.Container(auth: auth, relogio: new RelogioFixo(Agora));
        var svc = sp.GetRequiredService<BlingTokenService>();
        (await svc.StatusAsync()).Conectado.Should().BeFalse();
        await svc.TrocarCodigoAsync("codigo");
        var st = await svc.StatusAsync();
        st.Conectado.Should().BeTrue();
        st.ExpiraEm.Should().Be(Agora.AddHours(1));
    }
}

public class BlingClientTests
{
    private static readonly DateTimeOffset Agora = new(2026, 11, 24, 12, 0, 0, TimeSpan.Zero);

    private static async Task<ServiceProvider> Montar(HandlerFake api, HandlerFake? auth = null)
    {
        var sp = Infra.Container(api, auth, new RelogioFixo(Agora));
        using var s = sp.CreateScope();
        var db = s.ServiceProvider.GetRequiredService<AppDbContext>();
        db.BlingTokens.Add(new BlingToken { AccessToken = "TOKEN1", RefreshToken = "R1", ExpiresAt = Agora.AddHours(2), UpdatedAt = Agora });
        await db.SaveChangesAsync();
        return sp;
    }

    private const string Pag1 = """{"data":[{"id":1,"numero":10,"total":100,"totalProdutos":90,"situacao":{"id":9},"loja":{"id":7}},{"id":2,"numero":11}]}""";
    private const string Pag2 = """{"data":[{"id":3,"numero":12}]}""";
    private const string Vazia = """{"data":[]}""";

    [Fact]
    public async Task Pagina_ate_vir_vazia_e_envia_bearer()
    {
        var api = new HandlerFake((r, n) => HandlerFake.Json(n switch { 1 => Pag1, 2 => Pag2, _ => Vazia }));
        using var sp = await Montar(api);
        var client = sp.GetRequiredService<IBlingClient>();

        var itens = new List<BlingPedidoResumo>();
        await foreach (var p in client.ListarPedidosAsync(null, null)) itens.Add(p);

        itens.Select(i => i.Id).Should().Equal(1, 2, 3);
        itens[0].Total.Should().Be(100m);
        itens[0].Situacao!.Id.Should().Be(9);
        api.Chamadas.Should().HaveCount(3);
        api.Chamadas[0].Url.Should().Contain("pagina=1").And.Contain("/pedidos/vendas");
        api.Chamadas[2].Url.Should().Contain("pagina=3");
        api.Chamadas.Should().OnlyContain(c => c.Auth == "Bearer TOKEN1");
    }

    [Fact]
    public async Task Retry_em_429_com_backoff_e_depois_sucesso()
    {
        var api = new HandlerFake((r, n) => n <= 2
            ? HandlerFake.Json("""{"error":"rate"}""", (HttpStatusCode)429)
            : HandlerFake.Json(n == 3 ? Pag2 : Vazia));
        using var sp = await Montar(api);

        var itens = new List<BlingPedidoResumo>();
        await foreach (var p in sp.GetRequiredService<IBlingClient>().ListarPedidosAsync(null, null)) itens.Add(p);

        itens.Should().ContainSingle();
        api.Chamadas.Should().HaveCount(4);   // 2x 429 + pagina 1 + pagina vazia
    }

    [Fact]
    public async Task Retry_em_5xx_e_desiste_apos_o_maximo()
    {
        var api = new HandlerFake((r, n) => HandlerFake.Json("{}", HttpStatusCode.BadGateway));
        using var sp = await Montar(api);
        var act = async () => { await foreach (var _ in sp.GetRequiredService<IBlingClient>().ListarCanaisAsync()) { } };
        await act.Should().ThrowAsync<BlingException>();
        api.Chamadas.Should().HaveCount(4);   // 1 tentativa + 3 retries
    }

    [Fact]
    public async Task Em_401_renova_o_token_uma_vez_e_repete()
    {
        var api = new HandlerFake((r, n) => r.Headers.Authorization!.Parameter == "TOKEN1"
            ? HandlerFake.Json("{}", HttpStatusCode.Unauthorized)
            : HandlerFake.Json("""{"data":{"id":5,"numero":50,"itens":[{"codigo":"SKU1","quantidade":2,"valor":10}]}}"""));
        var auth = new HandlerFake((r, n) => HandlerFake.Json("""{"access_token":"TOKEN2","refresh_token":"R2","expires_in":3600}"""));
        using var sp = await Montar(api, auth);

        var pedido = await sp.GetRequiredService<IBlingClient>().ObterPedidoAsync(5);

        pedido!.Itens.Should().ContainSingle().Which.Codigo.Should().Be("SKU1");
        api.Chamadas.Select(c => c.Auth).Should().Equal("Bearer TOKEN1", "Bearer TOKEN2");
        auth.Chamadas.Should().HaveCount(1);
    }

    [Fact]
    public async Task Post_de_estoque_nao_e_repetido_automaticamente_em_5xx()
    {
        var api = new HandlerFake((r, n) => HandlerFake.Json("{}", HttpStatusCode.InternalServerError));
        using var sp = await Montar(api);
        var act = () => sp.GetRequiredService<IBlingClient>().LancarEstoqueAsync(99, 'E', 5, 10m, "teste");
        await act.Should().ThrowAsync<BlingException>();
        api.Chamadas.Should().ContainSingle();
    }

    [Fact]
    public async Task Post_de_estoque_envia_json_esperado()
    {
        string? corpo = null;
        var api = new HandlerFake((r, n) => { corpo = r.Content!.ReadAsStringAsync().Result; return HandlerFake.Json("{}", HttpStatusCode.Created); });
        using var sp = await Montar(api);
        await sp.GetRequiredService<IBlingClient>().LancarEstoqueAsync(99, 'E', 5, 10m, "obs");
        corpo.Should().Contain("\"operacao\":\"E\"").And.Contain("\"quantidade\":5").And.Contain("\"id\":99");
    }

    [Fact]
    public async Task Rate_limiter_espaca_as_chamadas()
    {
        var api = new HandlerFake((r, n) => HandlerFake.Json(Vazia));
        using var sp = Infra.Container(api, null, new RelogioFixo(Agora), new() { ["Bling:RequestsPerSecond"] = "20" });
        using (var s = sp.CreateScope())
        {
            var db = s.ServiceProvider.GetRequiredService<AppDbContext>();
            db.BlingTokens.Add(new BlingToken { AccessToken = "T", RefreshToken = "R", ExpiresAt = Agora.AddHours(2), UpdatedAt = Agora });
            await db.SaveChangesAsync();
        }
        var client = sp.GetRequiredService<IBlingClient>();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (var i = 0; i < 6; i++) await foreach (var _ in client.ListarCanaisAsync()) { }
        sw.Elapsed.TotalMilliseconds.Should().BeGreaterThan(200);   // 5 intervalos de 50ms
    }
}
