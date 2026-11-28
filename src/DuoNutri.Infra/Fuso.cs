namespace DuoNutri.Infra;

public static class Fuso
{
    public static readonly TimeZoneInfo Brasil = Resolver();

    private static TimeZoneInfo Resolver()
    {
        foreach (var id in new[] { "America/Sao_Paulo", "E. South America Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); } catch { /* tenta o proximo */ }
        }
        return TimeZoneInfo.CreateCustomTimeZone("BRT", TimeSpan.FromHours(-3), "BRT", "BRT");
    }

    public static DateOnly Hoje(DateTimeOffset agora) => DateOnly.FromDateTime(Converter(agora).DateTime);

    public static DateTimeOffset Converter(DateTimeOffset d) => TimeZoneInfo.ConvertTime(d, Brasil);

    /// <summary>Inicio do dia (America/Sao_Paulo) em UTC.</summary>
    public static DateTimeOffset InicioDoDia(DateOnly d)
    {
        var local = d.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, Brasil.GetUtcOffset(local)).ToUniversalTime();
    }

    public static DateOnly DiaDe(DateTimeOffset d) => DateOnly.FromDateTime(Converter(d).DateTime);
}
