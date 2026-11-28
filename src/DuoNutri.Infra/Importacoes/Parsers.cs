using System.Globalization;
using System.Text;
using ClosedXML.Excel;

namespace DuoNutri.Infra.Importacoes;

/// <summary>Linha normalizada de um relatorio de marketplace (valores de custo sempre positivos).</summary>
public class LinhaRelatorio
{
    public int Numero { get; set; }
    public string IdPedido { get; set; } = "";
    public DateOnly? Data { get; set; }
    public decimal Comissao { get; set; }
    public decimal TarifaEnvio { get; set; }
    public decimal CustoEnvio { get; set; }
    public decimal TaxaParcelamento { get; set; }
    public decimal Impostos { get; set; }
    public decimal Afiliados { get; set; }
    public decimal Reembolso { get; set; }
    public decimal DescontoPlataforma { get; set; }
    public decimal? ValorLiquido { get; set; }
}

public class RelatorioInvalidoException(string msg) : Exception(msg);

public interface IParserRelatorio
{
    string Canal { get; }
    List<LinhaRelatorio> Ler(Tabela tabela);
}

public enum Campo
{
    IdPedido, Data, Comissao, TarifaEnvio, CustoEnvio, TaxaParcelamento, Impostos, Afiliados, Reembolso,
    DescontoPlataforma, ValorLiquido,
}

/// <summary>Parser por mapeamento de colunas: todo o layout de um marketplace fica em UM dicionario.</summary>
public class ParserPorColunas(string canal, Dictionary<Campo, string[]> mapa, Campo[] obrigatorios) : IParserRelatorio
{
    public string Canal => canal;

    public List<LinhaRelatorio> Ler(Tabela t)
    {
        var cab = t.Cabecalho.Select(Tabela.Normalizar).ToList();
        var indices = Enum.GetValues<Campo>().ToDictionary(c => c, _ => new List<int>());
        foreach (var (campo, aliases) in mapa)
        {
            var achados = new List<int>();
            foreach (var a in aliases)
            {
                var i = cab.IndexOf(Tabela.Normalizar(a));
                if (i >= 0) achados.Add(i);
            }
            indices[campo] = achados;
        }
        var faltando = obrigatorios.Where(c => indices[c].Count == 0).ToList();
        if (faltando.Count > 0)
            throw new RelatorioInvalidoException(
                $"Layout do relatorio de {Canal} nao reconhecido. Colunas ausentes: " +
                string.Join(", ", faltando.Select(f => $"{f} (esperado: {string.Join(" | ", mapa[f])})")));

        decimal Soma(string[] cel, Campo c) => indices[c].Sum(i => Math.Abs(Tabela.Numero(cel.ElementAtOrDefault(i))));
        decimal? Primeiro(string[] cel, Campo c)
        {
            foreach (var i in indices[c])
                if (!string.IsNullOrWhiteSpace(cel.ElementAtOrDefault(i))) return Tabela.Numero(cel[i]);
            return null;
        }

        var linhas = new List<LinhaRelatorio>();
        for (var n = 0; n < t.Linhas.Count; n++)
        {
            var cel = t.Linhas[n];
            var id = indices[Campo.IdPedido].Select(i => cel.ElementAtOrDefault(i)?.Trim()).FirstOrDefault(s => !string.IsNullOrEmpty(s));
            if (string.IsNullOrEmpty(id)) continue;     // linha de total/rodape
            linhas.Add(new LinhaRelatorio
            {
                Numero = t.PrimeiraLinhaDados + n,
                IdPedido = Tabela.LimparId(id),
                Data = indices[Campo.Data].Select(i => Tabela.Data(cel.ElementAtOrDefault(i))).FirstOrDefault(d => d != null),
                Comissao = Soma(cel, Campo.Comissao), TarifaEnvio = Soma(cel, Campo.TarifaEnvio),
                CustoEnvio = Soma(cel, Campo.CustoEnvio), TaxaParcelamento = Soma(cel, Campo.TaxaParcelamento),
                Impostos = Soma(cel, Campo.Impostos), Afiliados = Soma(cel, Campo.Afiliados),
                Reembolso = Soma(cel, Campo.Reembolso), DescontoPlataforma = Soma(cel, Campo.DescontoPlataforma),
                ValorLiquido = Primeiro(cel, Campo.ValorLiquido),
            });
        }
        return linhas;
    }
}

public static class Parsers
{
    // Colunas conforme as abas "Mercado Livre" e "TikTok" da planilha da cliente.
    // O ID do pedido NAO existe na planilha atual: o relatorio original do marketplace traz essa coluna.
    public static readonly IParserRelatorio MercadoLivre = new ParserPorColunas("Mercado Livre",
        new()
        {
            [Campo.IdPedido] = ["N.º de venda", "Nº de venda", "N° de venda", "# de venda", "Numero de venda", "ID da venda"],
            [Campo.Data] = ["Data de venda"],
            [Campo.Comissao] = ["Tarifa de venda e impostos (BRL)", "Tarifa de venda e impostos"],
            [Campo.TaxaParcelamento] = ["Taxa de parcelamento equivalente ao acréscimo"],
            [Campo.TarifaEnvio] = ["Tarifas de envio (BRL)", "Tarifas de envio"],
            [Campo.CustoEnvio] = ["Custo de envio com base nas medidas e peso declarados",
                                  "Custo por diferenças nas medidas e no peso do pacote"],
            [Campo.Reembolso] = ["Cancelamentos e reembolsos (BRL)", "Cancelamentos e reembolsos"],
            [Campo.DescontoPlataforma] = ["Descontos e bônus", "Descontos ML"],
            [Campo.ValorLiquido] = ["Total creditado em conta", "Valor a receber"],
        }, [Campo.IdPedido]);

    public static readonly IParserRelatorio TikTok = new ParserPorColunas("TikTok",
        new()
        {
            [Campo.IdPedido] = ["ID do pedido", "Order ID", "Order/adjustment ID", "ID do pedido/ajuste"],
            [Campo.Data] = ["Data de criação do pedido", "Order created time"],
            [Campo.Comissao] = ["Tarifa de comissão da plataforma", "Taxas de serviço", "Taxa de serviço do SFP"],
            [Campo.CustoEnvio] = ["Custo líquido de frete"],
            [Campo.Impostos] = ["Impostos", "ICMS DIFAL", "Multa de ICMS"],
            [Campo.Afiliados] = ["Comissões de afiliados"],
            [Campo.DescontoPlataforma] = ["Desconto da plataforma"],
            [Campo.ValorLiquido] = ["Valor estimado a ser liquidado"],
        }, [Campo.IdPedido]);

    private static readonly Dictionary<string, IParserRelatorio> PorCanal =
        new[] { MercadoLivre, TikTok }.ToDictionary(p => Tabela.Normalizar(p.Canal));

    /// <summary>Amazon e Shopee ainda nao tem parser: dependem de um relatorio real de exemplo.</summary>
    public static IParserRelatorio Obter(string canalNome) =>
        PorCanal.TryGetValue(Tabela.Normalizar(canalNome), out var p)
            ? p
            : throw new RelatorioInvalidoException(
                $"A importacao de relatorios de '{canalNome}' ainda nao e suportada. Envie um relatorio de exemplo para criar o parser.");

    public static bool Suportado(string canalNome) => PorCanal.ContainsKey(Tabela.Normalizar(canalNome));
}

/// <summary>Tabela lida de xlsx ou csv: cabecalho + linhas de texto.</summary>
public class Tabela
{
    public List<string> Cabecalho { get; init; } = new();
    public List<string[]> Linhas { get; init; } = new();
    public int PrimeiraLinhaDados { get; init; } = 2;

    public static string Normalizar(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        var d = s.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var c in d)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }
        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    public static string LimparId(string id)
    {
        id = id.Trim();
        if (decimal.TryParse(id, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && id.Any(c => c is 'E' or 'e' or '.'))
            return n.ToString("0", CultureInfo.InvariantCulture);
        return id;
    }

    public static decimal Numero(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return 0m;
        s = s.Trim().Replace("R$", "").Replace(" ", "").Replace(" ", "");
        var neg = s.StartsWith('(') && s.EndsWith(')');
        s = s.Trim('(', ')');
        if (s.Contains(',') && s.Contains('.')) s = s.LastIndexOf(',') > s.LastIndexOf('.') ? s.Replace(".", "").Replace(',', '.') : s.Replace(",", "");
        else if (s.Contains(',')) s = s.Replace(',', '.');
        var ok = decimal.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v);
        return ok ? (neg ? -v : v) : 0m;
    }

    public static DateOnly? Data(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        s = s.Trim();
        var pt = CultureInfo.GetCultureInfo("pt-BR");
        string[] fmts = ["dd/MM/yyyy", "dd/MM/yyyy HH:mm", "dd/MM/yyyy HH:mm:ss", "yyyy-MM-dd", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-ddTHH:mm:ss"];
        if (DateTime.TryParseExact(s, fmts, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)) return DateOnly.FromDateTime(d);
        if (DateTime.TryParse(s, pt, DateTimeStyles.None, out d)) return DateOnly.FromDateTime(d);
        // "10 de maio de 2026 20:30 hs" (formato do ML)
        var m = System.Text.RegularExpressions.Regex.Match(s.ToLowerInvariant(), @"(\d{1,2}) de (\w+) de (\d{4})");
        if (m.Success && DateTime.TryParse($"{m.Groups[1].Value} {m.Groups[2].Value} {m.Groups[3].Value}", pt, DateTimeStyles.None, out d))
            return DateOnly.FromDateTime(d);
        return null;
    }

    public static Tabela Ler(byte[] bytes, string nomeArquivo)
    {
        var ext = Path.GetExtension(nomeArquivo).ToLowerInvariant();
        return ext switch
        {
            ".xlsx" or ".xlsm" => LerXlsx(bytes),
            ".csv" or ".txt" => LerCsv(bytes),
            _ => throw new RelatorioInvalidoException("Formato nao suportado. Envie .xlsx ou .csv."),
        };
    }

    private static Tabela LerXlsx(byte[] bytes)
    {
        using var ms = new MemoryStream(bytes);
        using var wb = new XLWorkbook(ms);
        var ws = wb.Worksheets.First();
        var rows = ws.RowsUsed().ToList();
        var max = ws.LastColumnUsed()?.ColumnNumber() ?? 1;
        var cels = rows.Select(r => Enumerable.Range(1, max).Select(c =>
        {
            var cell = r.Cell(c);
            if (cell.DataType == XLDataType.DateTime) return cell.GetDateTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
            if (cell.DataType == XLDataType.Number) return cell.GetDouble().ToString("R", CultureInfo.InvariantCulture);
            return cell.GetString();
        }).ToArray()).ToList();
        return Montar(cels, rows.Select(r => r.RowNumber()).ToList());
    }

    private static Tabela LerCsv(byte[] bytes)
    {
        var texto = Encoding.UTF8.GetString(bytes).TrimStart('﻿');
        var primeira = texto.Split('\n').FirstOrDefault() ?? "";
        var sep = primeira.Count(c => c == ';') >= primeira.Count(c => c == ',') ? ';' : ',';
        var linhas = new List<string[]>();
        var rows = new List<int>();
        var linhaNum = 0;
        foreach (var bruta in texto.Split('\n'))
        {
            linhaNum++;
            var l = bruta.TrimEnd('\r');
            if (string.IsNullOrWhiteSpace(l)) continue;
            linhas.Add(SplitCsv(l, sep)); rows.Add(linhaNum);
        }
        return Montar(linhas, rows);
    }

    private static string[] SplitCsv(string l, char sep)
    {
        var res = new List<string>(); var sb = new StringBuilder(); var asp = false;
        for (var i = 0; i < l.Length; i++)
        {
            var c = l[i];
            if (c == '"') { if (asp && i + 1 < l.Length && l[i + 1] == '"') { sb.Append('"'); i++; } else asp = !asp; }
            else if (c == sep && !asp) { res.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(c);
        }
        res.Add(sb.ToString());
        return res.ToArray();
    }

    /// <summary>Acha o cabecalho nas primeiras linhas (relatorios costumam ter linhas de titulo antes).</summary>
    private static Tabela Montar(List<string[]> linhas, List<int> numeros)
    {
        if (linhas.Count == 0) throw new RelatorioInvalidoException("Arquivo vazio.");
        var idx = 0; var melhor = -1;
        for (var i = 0; i < Math.Min(15, linhas.Count); i++)
        {
            var preenchidas = linhas[i].Count(c => !string.IsNullOrWhiteSpace(c));
            if (preenchidas > melhor) { melhor = preenchidas; idx = i; }
        }
        return new Tabela
        {
            Cabecalho = linhas[idx].Select(c => c ?? "").ToList(),
            Linhas = linhas.Skip(idx + 1).ToList(),
            PrimeiraLinhaDados = numeros[Math.Min(idx + 1, numeros.Count - 1)],
        };
    }
}
