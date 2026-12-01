using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Options;
using DuoNutri.Infra.Bling;

namespace DuoNutri.Infra.Tests;

/// <summary>
/// O HttpClientFactory recria a cadeia de handlers periodicamente (HandlerLifetime, 2 min por padrao). Um DelegatingHandler
/// singleton quebra a segunda montagem com "The 'InnerHandler' property must be null" (aconteceu nos jobs de sync).
/// </summary>
public class BlingHttpPipelineTests
{
    private static ServiceProvider ContainerReal()
    {
        var cfg = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Default"] = "Host=localhost;Database=x" })
            .Build();
        return new ServiceCollection().AddLogging().AddInfra(cfg).BuildServiceProvider();
    }

    private static HttpMessageHandler MontarCadeia(IServiceProvider sp, string nome)
    {
        // Mesmo caminho do DefaultHttpClientFactory ao (re)criar o handler de um cliente.
        var builder = sp.GetRequiredService<HttpMessageHandlerBuilder>();
        builder.Name = nome;
        var acoes = sp.GetRequiredService<IOptionsMonitor<HttpClientFactoryOptions>>().Get(nome).HttpMessageHandlerBuilderActions;
        acoes.Should().NotBeEmpty("o cliente do Bling deve estar registrado com este nome");
        foreach (var a in acoes) a(builder);
        return builder.Build();
    }

    [Fact]
    public void Cadeia_do_cliente_Bling_pode_ser_recriada()
    {
        using var sp = ContainerReal();
        var nome = nameof(IBlingClient);

        using var primeira = MontarCadeia(sp, nome);
        var segunda = () => MontarCadeia(sp, nome);

        segunda.Should().NotThrow();
    }

    [Fact]
    public void Handlers_sao_novos_mas_o_limite_de_taxa_e_compartilhado()
    {
        using var sp = ContainerReal();

        sp.GetRequiredService<BlingRateLimitHandler>().Should().NotBeSameAs(sp.GetRequiredService<BlingRateLimitHandler>());
        sp.GetRequiredService<BlingRateLimiter>().Should().BeSameAs(sp.GetRequiredService<BlingRateLimiter>());
    }
}
