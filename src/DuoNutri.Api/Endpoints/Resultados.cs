namespace DuoNutri.Api.Endpoints;

internal static class Resultados
{
    // Erro de validacao do servico vira 400; conflito de estado vira 409. Mensagens em portugues.
    internal static async Task<IResult> Seguro(Func<Task<IResult>> f)
    {
        try { return await f(); }
        catch (ArgumentException ex) { return Results.BadRequest(new { erro = ex.Message }); }
        catch (InvalidOperationException ex) { return Results.Conflict(new { erro = ex.Message }); }
    }
}
