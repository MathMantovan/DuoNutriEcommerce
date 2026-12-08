using DuoNutri.Api;
using FluentAssertions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace DuoNutri.Infra.Tests;

/// <summary>Hash de senha: e a primeira linha de defesa do painel, e nao tinha nenhum teste.</summary>
public class SenhaTests
{
    [Fact]
    public void Hash_verifica_a_senha_certa_e_recusa_a_errada()
    {
        var hash = Senha.Hash("uma senha forte");

        Senha.Verificar("uma senha forte", hash).Should().BeTrue();
        Senha.Verificar("uma senha fraca", hash).Should().BeFalse();
        Senha.Verificar("", hash).Should().BeFalse();
    }

    [Fact]
    public void Mesma_senha_gera_hashes_diferentes_por_causa_do_salt()
    {
        var a = Senha.Hash("igual");
        var b = Senha.Hash("igual");

        a.Should().NotBe(b);
        Senha.Verificar("igual", a).Should().BeTrue();
        Senha.Verificar("igual", b).Should().BeTrue();
    }

    [Fact]
    public void Hash_segue_o_formato_documentado()
    {
        // iteracoes.salt.hash, o que o `hash-password` imprime e o .env guarda.
        var partes = Senha.Hash("x").Split('.');

        partes.Should().HaveCount(3);
        int.Parse(partes[0]).Should().BeGreaterThanOrEqualTo(210_000);
    }

    /// <summary>
    /// Hash colado errado no .env nao pode virar excecao: seria um 500 no login, que parece falha do servidor
    /// e esconde que o problema e a configuracao.
    /// </summary>
    [Theory]
    [InlineData("")]
    [InlineData("isto-nao-e-um-hash")]
    [InlineData("a.b")]                      // partes demais/de menos
    [InlineData("a.b.c.d")]
    [InlineData("abc.AAAA.AAAA")]            // iteracoes nao numericas
    [InlineData("0.AAAA.AAAA")]              // iteracoes zero
    [InlineData("-5.AAAA.AAAA")]             // iteracoes negativas
    [InlineData("210000.@@@@.@@@@")]         // base64 invalido
    [InlineData("210000.AAAA.")]             // hash vazio
    public void Hash_malformado_e_recusado_sem_excecao(string hash)
    {
        FluentActions.Invoking(() => Senha.Verificar("qualquer", hash)).Should().NotThrow();
        Senha.Verificar("qualquer", hash).Should().BeFalse();
    }
}

/// <summary>
/// Quem pode entrar. A regra que mais importa: senha em texto puro so vale em Development, senao copiar o
/// .env.example para producao e esquecer o hash deixaria entrar com a senha de exemplo.
/// </summary>
public class AdminLoginTests
{
    private static AdminOptions Com(Action<AdminOptions> ajustar)
    {
        var o = new AdminOptions { Username = "dona" };
        ajustar(o);
        return o;
    }

    [Fact]
    public void Com_hash_entra_quem_acerta_usuario_e_senha()
    {
        var o = Com(x => x.PasswordHash = Senha.Hash("segredo"));

        o.Configurado.Should().BeTrue();
        o.Validar("dona", "segredo").Should().BeTrue();
    }

    [Fact]
    public void Com_hash_recusa_senha_errada_e_usuario_errado()
    {
        var o = Com(x => x.PasswordHash = Senha.Hash("segredo"));

        o.Validar("dona", "outra").Should().BeFalse();
        o.Validar("alguem", "segredo").Should().BeFalse();
        o.Validar("DONA", "segredo").Should().BeFalse();      // usuario diferencia maiuscula
        o.Validar("", "").Should().BeFalse();
    }

    [Fact]
    public void Senha_em_texto_fora_de_Development_e_ignorada_e_o_login_fica_indisponivel()
    {
        // Estado de producao: so Admin__Password preenchida (o que o .env.example traz), sem hash.
        var o = Com(x => { x.Password = "troque-esta-senha"; x.AceitaSenhaEmTexto = false; });

        o.Configurado.Should().BeFalse();                                    // o endpoint responde 503
        o.Validar("dona", "troque-esta-senha").Should().BeFalse();           // e a senha de exemplo nao entra
    }

    [Fact]
    public void Senha_em_texto_vale_em_Development()
    {
        var o = Com(x => { x.Password = "dev"; x.AceitaSenhaEmTexto = true; });

        o.Configurado.Should().BeTrue();
        o.Validar("dona", "dev").Should().BeTrue();
        o.Validar("dona", "errada").Should().BeFalse();
    }

    [Fact]
    public void Havendo_hash_a_senha_em_texto_nunca_e_considerada()
    {
        // Mesmo em Development: o hash manda, e a senha em texto nao vira porta dos fundos.
        var o = Com(x => { x.PasswordHash = Senha.Hash("do-hash"); x.Password = "em-texto"; x.AceitaSenhaEmTexto = true; });

        o.Validar("dona", "do-hash").Should().BeTrue();
        o.Validar("dona", "em-texto").Should().BeFalse();
    }

    [Fact]
    public void Hash_malformado_na_config_recusa_o_login_em_vez_de_quebrar()
    {
        var o = Com(x => x.PasswordHash = "colado-errado");

        o.Configurado.Should().BeTrue();                                      // ha "algo" configurado...
        FluentActions.Invoking(() => o.Validar("dona", "x")).Should().NotThrow();
        o.Validar("dona", "x").Should().BeFalse();                            // ...mas ninguem entra
    }

    [Fact]
    public void Sem_nada_configurado_o_login_fica_indisponivel()
    {
        var o = Com(_ => { });

        o.Configurado.Should().BeFalse();
        o.Validar("dona", "").Should().BeFalse();
    }

    /// <summary>
    /// O flag nao pode ser ligado pela configuracao: quem liga e o ambiente, depois de ler o .env. O binding
    /// le o valor tentado e o PostConfigure o sobrescreve.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Flag_de_senha_em_texto_vem_do_ambiente_e_nao_da_config(bool development)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Admin:Password"] = "troque-esta-senha",
            ["Admin:AceitaSenhaEmTexto"] = "true",       // tentativa de ligar pelo .env
        }).Build();

        var o = new ServiceCollection()
            .AddAdminOptions(config, development)       // a mesma fiacao do Program.cs
            .BuildServiceProvider().GetRequiredService<Microsoft.Extensions.Options.IOptions<AdminOptions>>().Value;

        o.AceitaSenhaEmTexto.Should().Be(development);
        o.Configurado.Should().Be(development);
    }
}

/// <summary>
/// Chaves do cookie persistidas: o que faz um deploy nao deslogar a administradora. Prova o efeito (um cookie
/// emitido antes de "reiniciar" ainda abre depois), nao so que a pasta foi criada.
/// </summary>
public class ChavesDeSessaoTests : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "duonutri-chaves-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_pasta, recursive: true); } catch (IOException) { /* limpeza best-effort */ }
    }

    private static IDataProtector NovoProcesso(string? pasta)
    {
        var cfg = new ConfigurationBuilder().AddInMemoryCollection(
            pasta is null ? [] : new Dictionary<string, string?> { ["DataProtection:Pasta"] = pasta }).Build();
        // No host real o AddAuthentication ja registra a protecao de dados; o helper faz o mesmo antes da extensao.
        var sp = new ServiceCollection().AddDataProtection().Services.AddChavesDeSessao(cfg).BuildServiceProvider();
        return sp.GetRequiredService<IDataProtectionProvider>().CreateProtector("cookie-de-teste");
    }

    [Fact]
    public void Cookie_emitido_antes_do_restart_continua_valido_depois()
    {
        var antes = NovoProcesso(_pasta).Protect("sessao-da-dona");

        // "Reinicia": container novo, ServiceProvider novo, mesma pasta (volume).
        var depois = NovoProcesso(_pasta);

        depois.Unprotect(antes).Should().Be("sessao-da-dona");
    }

    [Fact]
    public void Cria_a_pasta_se_ela_nao_existir()
    {
        Directory.Exists(_pasta).Should().BeFalse();

        NovoProcesso(_pasta);

        Directory.Exists(_pasta).Should().BeTrue();
    }

    [Fact]
    public void Sem_a_pasta_configurada_nada_e_gravado_e_o_servico_continua_funcionando()
    {
        var p = NovoProcesso(null);

        p.Unprotect(p.Protect("x")).Should().Be("x");
        Directory.Exists(_pasta).Should().BeFalse();
    }
}
