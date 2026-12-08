using System.Security.Cryptography;

namespace DuoNutri.Api;

/// <summary>Hash PBKDF2 no formato "iteracoes.salt.hash" (base64). Usuario unico da administradora.</summary>
public static class Senha
{
    private const int Iteracoes = 210_000;

    public static string Hash(string senha)
    {
        var salt = RandomNumberGenerator.GetBytes(16);
        var h = Rfc2898DeriveBytes.Pbkdf2(senha, salt, Iteracoes, HashAlgorithmName.SHA256, 32);
        return $"{Iteracoes}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(h)}";
    }

    public static bool Verificar(string senha, string hash)
    {
        var p = hash.Split('.');
        if (p.Length != 3 || !int.TryParse(p[0], out var it)) return false;
        var salt = Convert.FromBase64String(p[1]);
        var esperado = Convert.FromBase64String(p[2]);
        var h = Rfc2898DeriveBytes.Pbkdf2(senha, salt, it, HashAlgorithmName.SHA256, esperado.Length);
        return CryptographicOperations.FixedTimeEquals(h, esperado);
    }
}

/// <summary>
/// Quais modulos do painel aparecem. Todos ligados por padrao. Serve para lancar o MVP com so parte do painel
/// (ex.: so o Financeiro) sem rebuild: <c>Admin__Modulos__Loja=false</c> no .env e <c>docker compose up -d</c>.
/// Esconde menu e rotas do front; NAO bloqueia a API (o painel tem um unico usuario autenticado).
/// </summary>
public class ModulosAdmin
{
    public bool Loja { get; set; } = true;
    public bool Estoque { get; set; } = true;
    public bool Vendas { get; set; } = true;
    public bool Financeiro { get; set; } = true;
}

public class AdminOptions
{
    public ModulosAdmin Modulos { get; set; } = new();
    public string Username { get; set; } = "admin";
    public string PasswordHash { get; set; } = "";
    public string Password { get; set; } = "";

    public bool Validar(string usuario, string senha)
    {
        if (!string.Equals(usuario, Username, StringComparison.Ordinal)) return false;
        if (!string.IsNullOrEmpty(PasswordHash)) return Senha.Verificar(senha, PasswordHash);
        // Apenas para desenvolvimento: senha em texto puro na config.
        return !string.IsNullOrEmpty(Password)
               && CryptographicOperations.FixedTimeEquals(
                   System.Text.Encoding.UTF8.GetBytes(Password), System.Text.Encoding.UTF8.GetBytes(senha));
    }

    public bool Configurado => !string.IsNullOrEmpty(PasswordHash) || !string.IsNullOrEmpty(Password);
}

/// <summary>Painel do Hangfire: so localhost (ou rede do Docker quando habilitado) e exige o login da administradora.</summary>
public class HangfireLocalFilter(bool permitirRedePrivada) : Hangfire.Dashboard.IDashboardAuthorizationFilter
{
    public bool Authorize(Hangfire.Dashboard.DashboardContext context)
    {
        var http = ((Hangfire.Dashboard.AspNetCoreDashboardContext)context).HttpContext;
        if (http.User.Identity?.IsAuthenticated != true) return false;
        var ip = http.Connection.RemoteIpAddress;
        if (ip is null) return false;
        if (System.Net.IPAddress.IsLoopback(ip)) return true;
        if (!permitirRedePrivada) return false;
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        var b = ip.GetAddressBytes();
        return b.Length == 4 && (b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168));
    }
}
