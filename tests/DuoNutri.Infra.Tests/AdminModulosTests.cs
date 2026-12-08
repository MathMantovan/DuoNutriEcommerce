using DuoNutri.Api;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace DuoNutri.Infra.Tests;

/// <summary>
/// Modulos do painel ligados/desligados por env. O contrato que quem opera o servidor usa e o nome da variavel
/// (<c>Admin__Modulos__Loja=false</c>), entao o teste le pela mesma rota do processo: variavel de ambiente.
/// </summary>
public class AdminModulosTests
{
    private static AdminOptions Ler(IConfiguration config) =>
        new ServiceCollection().Configure<AdminOptions>(config.GetSection("Admin")).BuildServiceProvider()
            .GetRequiredService<IOptions<AdminOptions>>().Value;

    [Fact]
    public void Todos_os_modulos_ficam_ligados_por_padrao()
    {
        var m = Ler(new ConfigurationBuilder().Build()).Modulos;

        m.Loja.Should().BeTrue();
        m.Estoque.Should().BeTrue();
        m.Vendas.Should().BeTrue();
        m.Financeiro.Should().BeTrue();
    }

    [Fact]
    public void Variavel_de_ambiente_desliga_so_os_modulos_indicados()
    {
        // MVP so com o Financeiro: os outros tres desligados, do jeito que iriam no .env.
        var nomes = new[] { "Loja", "Estoque", "Vendas" };
        try
        {
            foreach (var n in nomes) Environment.SetEnvironmentVariable($"Admin__Modulos__{n}", "false");

            var m = Ler(new ConfigurationBuilder().AddEnvironmentVariables().Build()).Modulos;

            m.Loja.Should().BeFalse();
            m.Estoque.Should().BeFalse();
            m.Vendas.Should().BeFalse();
            m.Financeiro.Should().BeTrue();        // nao mencionado: continua no padrao
        }
        finally
        {
            foreach (var n in nomes) Environment.SetEnvironmentVariable($"Admin__Modulos__{n}", null);
        }
    }

    [Fact]
    public void Modulos_nao_atrapalham_as_credenciais_da_mesma_secao()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Admin:Username"] = "dona", ["Admin:PasswordHash"] = Senha.Hash("segredo"), ["Admin:Modulos:Estoque"] = "false",
        }).Build();

        var o = Ler(config);

        o.Username.Should().Be("dona");
        o.Validar("dona", "segredo").Should().BeTrue();
        o.Modulos.Estoque.Should().BeFalse();
    }
}
