using DuoNutri.Core;

namespace DuoNutri.Infra.Services;

/// <summary>Intervalo de datas locais (America/Sao_Paulo), inclusivo, convertido para limites UTC [Ini, Fim).</summary>
public readonly record struct Periodo(DateOnly De, DateOnly Ate)
{
    public DateTimeOffset Ini => Fuso.InicioDoDia(De);
    public DateTimeOffset Fim => Fuso.InicioDoDia(Ate.AddDays(1));
    public int Dias => Ate.DayNumber - De.DayNumber + 1;

    public Periodo Anterior() => new(De.AddDays(-Dias), De.AddDays(-1));

    public static Periodo Normalizar(DateOnly? de, DateOnly? ate, TimeProvider clock, int diasPadrao = 30)
    {
        var hoje = Fuso.Hoje(clock.GetUtcNow());
        var a = ate ?? hoje;
        var d = de ?? a.AddDays(-(diasPadrao - 1));
        if (d > a) (d, a) = (a, d);
        return new Periodo(d, a);
    }
}

public static class PedidoQueries
{
    /// <summary>Pedidos cancelados ficam no banco mas nao entram nos totais de venda.</summary>
    public static IQueryable<Pedido> Validos(this IQueryable<Pedido> q) =>
        q.Where(p => !p.Situacao.ToLower().Contains("cancel"));

    public static IQueryable<Pedido> NoPeriodo(this IQueryable<Pedido> q, Periodo p) =>
        q.Where(x => x.Data >= p.Ini && x.Data < p.Fim);
}
