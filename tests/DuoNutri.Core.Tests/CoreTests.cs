using FluentAssertions;
using DuoNutri.Core;

namespace DuoNutri.Core.Tests;

public class MargemCalculatorTests
{
    [Fact]
    public void Margem_desconta_taxas_embalagem_e_custo()
    {
        var r = MargemCalculator.Calcular(new MargemEntrada(
            TotalProdutos: 100m, Comissao: 16m, TarifaEnvio: 5m, CustoEnvio: 3m, TaxaParcelamento: 1m,
            Impostos: 4m, Afiliados: 2m, Reembolso: 0m, Embalagem: 2m, CustoMercadoria: 40m,
            CustoCompleto: true, OrigemFinanceiro.Relatorio));

        r.Taxas.Should().Be(33m);
        r.Custo.Should().Be(40m);
        r.Margem.Should().Be(27m);
        r.MargemPct.Should().Be(0.27m);
        r.Incompleta.Should().BeFalse();
    }

    [Fact]
    public void Custo_ausente_marca_margem_incompleta()
    {
        var r = MargemCalculator.Calcular(new MargemEntrada(100m, 10m, 0, 0, 0, 0, 0, 0, 0, null, false, OrigemFinanceiro.Estimado));
        r.Margem.Should().Be(90m);
        r.Incompleta.Should().BeTrue();
        r.Origem.Should().Be(OrigemFinanceiro.Estimado);
    }

    [Fact]
    public void Reembolso_reduz_a_margem_e_receita_zero_nao_divide()
    {
        MargemCalculator.Calcular(new MargemEntrada(100m, 0, 0, 0, 0, 0, 0, 100m, 0, 0m, true, OrigemFinanceiro.Bling))
            .Margem.Should().Be(0m);
        MargemCalculator.Calcular(new MargemEntrada(0m, 0, 0, 0, 0, 0, 0, 0, 0, 0m, true, OrigemFinanceiro.Bling))
            .MargemPct.Should().BeNull();
    }

    [Fact]
    public void Estimar_usa_percentuais_do_canal()
    {
        var (com, imp) = MargemCalculator.Estimar(200m, new CanalTaxas { ComissaoPct = 16, TaxaFixa = 6, ImpostoPct = 4 });
        com.Should().Be(38m);
        imp.Should().Be(8m);
        MargemCalculator.Estimar(200m, null).Should().Be((0m, 0m));
    }
}

public class CoberturaECanaisTests
{
    [Theory]
    [InlineData(30, 2, 15)]
    [InlineData(5, 0.5, 10)]
    public void Dias_de_cobertura(double saldo, double media, double esperado) =>
        Cobertura.Dias((decimal)saldo, (decimal)media).Should().Be((decimal)esperado);

    [Fact]
    public void Sem_vendas_nao_ha_cobertura_calculavel() => Cobertura.Dias(10, 0).Should().BeNull();

    [Theory]
    [InlineData("Mercado Livre Full", "Mercado Livre")]
    [InlineData("AMAZON BR", "Amazon")]
    [InlineData("Shopee", "Shopee")]
    [InlineData("TikTok Shop", "TikTok")]
    [InlineData("Loja Propria", "Loja Propria")]
    [InlineData(null, "Outros")]
    public void Normaliza_nome_do_canal(string? entrada, string esperado) =>
        Canais.Normalizar(entrada).Should().Be(esperado);

    [Theory]
    [InlineData("Cancelado", true)]
    [InlineData("cancelada pelo cliente", true)]
    [InlineData("Atendido", false)]
    [InlineData("", false)]
    public void Detecta_pedido_cancelado(string situacao, bool esperado) =>
        Situacoes.EhCancelado(situacao).Should().Be(esperado);
}
