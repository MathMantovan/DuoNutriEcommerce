namespace DuoNutri.Core;

public record MargemEntrada(
    decimal TotalProdutos,
    decimal Comissao,
    decimal TarifaEnvio,
    decimal CustoEnvio,
    decimal TaxaParcelamento,
    decimal Impostos,
    decimal Afiliados,
    decimal Reembolso,
    decimal Embalagem,
    decimal? CustoMercadoria,
    bool CustoCompleto,
    OrigemFinanceiro Origem,
    /// <summary>Frete cobrado do cliente (entra como receita da venda).</summary>
    decimal FreteCobrado = 0m);

public record MargemResultado(
    decimal Receita,
    decimal Taxas,
    decimal Custo,
    decimal Margem,
    decimal? MargemPct,
    bool Incompleta,
    OrigemFinanceiro Origem);

public static class MargemCalculator
{
    /// <summary>
    /// Margem = total dos produtos - comissao/tarifas - frete pago pela loja - impostos - afiliados
    /// - reembolsos - embalagem - custo da mercadoria.
    /// </summary>
    public static MargemResultado Calcular(MargemEntrada e)
    {
        var receita = e.TotalProdutos;
        var taxas = e.Comissao + e.TarifaEnvio + e.CustoEnvio + e.TaxaParcelamento
                    + e.Impostos + e.Afiliados + e.Reembolso + e.Embalagem;
        var custo = e.CustoMercadoria ?? 0m;
        var margem = receita + e.FreteCobrado - taxas - custo;
        decimal? pct = receita > 0 ? Math.Round(margem / receita, 4) : null;
        return new MargemResultado(receita, taxas, custo, margem, pct, !e.CustoCompleto, e.Origem);
    }

    /// <summary>Estimativa quando nao ha dado real: usa os percentuais cadastrados por canal.</summary>
    public static (decimal comissao, decimal impostos) Estimar(decimal totalProdutos, CanalTaxas? t, decimal unidades = 1m)
    {
        if (t is null) return (0m, 0m);
        var fixa = t.TaxaFixaPorItem ? t.TaxaFixa * Math.Max(unidades, 1m) : t.TaxaFixa;
        var comissao = Math.Round(totalProdutos * t.ComissaoPct / 100m + fixa, 2);
        var impostos = Math.Round(totalProdutos * t.ImpostoPct / 100m, 2);
        return (comissao, impostos);
    }
}

public static class Cobertura
{
    /// <summary>Dias de cobertura = saldo / media diaria. Sem vendas retorna null.</summary>
    public static decimal? Dias(decimal saldo, decimal mediaDiaria) =>
        mediaDiaria <= 0 ? null : Math.Round(saldo / mediaDiaria, 1);
}

public static class Canais
{
    public const string VendaDireta = "Venda Direta/WhatsApp";
    public const string Loja = "Loja Própria";

    /// <summary>Mapeia o nome vindo do Bling para o nome canonico do marketplace.</summary>
    public static string Normalizar(string? nome)
    {
        var n = (nome ?? "").ToLowerInvariant();
        if (n.Contains("mercado")) return "Mercado Livre";
        if (n.Contains("amazon")) return "Amazon";
        if (n.Contains("shopee")) return "Shopee";
        if (n.Contains("tiktok") || n.Contains("tik tok")) return "TikTok";
        return string.IsNullOrWhiteSpace(nome) ? "Outros" : nome!.Trim();
    }
}
