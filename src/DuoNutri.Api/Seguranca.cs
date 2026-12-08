using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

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

    /// <summary>
    /// Hash vindo da configuracao pode estar malformado (colado errado no .env). Isso tem de dar "senha invalida",
    /// nao excecao: um 500 no login esconde o problema e ainda parece falha do servidor.
    /// </summary>
    public static bool Verificar(string senha, string hash)
    {
        var p = hash.Split('.');
        if (p.Length != 3 || !int.TryParse(p[0], out var it) || it < 1) return false;
        try
        {
            var salt = Convert.FromBase64String(p[1]);
            var esperado = Convert.FromBase64String(p[2]);
            if (esperado.Length == 0) return false;
            var h = Rfc2898DeriveBytes.Pbkdf2(senha, salt, it, HashAlgorithmName.SHA256, esperado.Length);
            return CryptographicOperations.FixedTimeEquals(h, esperado);
        }
        catch (FormatException) { return false; }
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

    /// <summary>
    /// Senha em texto puro so vale em Development. Quem liga isto e o Program.cs (PostConfigure, depois de ler a
    /// config), nao o .env: assim copiar o .env.example para producao e esquecer o hash nao deixa entrar com a
    /// senha de exemplo. Falha fechada: sem hash e fora de Development, o login responde 503.
    /// </summary>
    public bool AceitaSenhaEmTexto { get; set; }

    public bool Validar(string usuario, string senha)
    {
        if (!string.Equals(usuario, Username, StringComparison.Ordinal)) return false;
        if (!string.IsNullOrEmpty(PasswordHash)) return Senha.Verificar(senha, PasswordHash);
        return AceitaSenhaEmTexto && !string.IsNullOrEmpty(Password)
               && CryptographicOperations.FixedTimeEquals(
                   System.Text.Encoding.UTF8.GetBytes(Password), System.Text.Encoding.UTF8.GetBytes(senha));
    }

    public bool Configurado => !string.IsNullOrEmpty(PasswordHash) || (AceitaSenhaEmTexto && !string.IsNullOrEmpty(Password));
}

public static class AutenticacaoExtensions
{
    /// <summary>
    /// Liga a secao <c>Admin</c> e decide, por cima dela, se senha em texto puro vale. O ambiente manda: a config
    /// (.env) nao consegue ligar isto em producao, nem escrevendo <c>Admin__AceitaSenhaEmTexto=true</c>.
    /// </summary>
    public static IServiceCollection AddAdminOptions(this IServiceCollection servicos, IConfiguration cfg, bool development)
    {
        servicos.Configure<AdminOptions>(cfg.GetSection("Admin"));
        servicos.PostConfigure<AdminOptions>(o => o.AceitaSenhaEmTexto = development);
        return servicos;
    }

    /// <summary>
    /// Guarda as chaves que assinam/cifram o cookie de login numa pasta (<c>DataProtection:Pasta</c>). Sem isto,
    /// cada vez que o container e recriado as chaves nascem de novo e todo mundo sai do painel. Sem a pasta
    /// configurada nada muda (dev local usa o repositorio de chaves padrao do usuario).
    /// </summary>
    public static IServiceCollection AddChavesDeSessao(this IServiceCollection servicos, IConfiguration cfg)
    {
        var pasta = cfg["DataProtection:Pasta"];
        if (string.IsNullOrWhiteSpace(pasta)) return servicos;
        // Cria agora: se a pasta nao for gravavel, o erro aparece no boot e nao como 500 no primeiro login.
        Directory.CreateDirectory(pasta);
        servicos.AddDataProtection()
            .SetApplicationName("DuoNutri")
            .PersistKeysToFileSystem(new DirectoryInfo(pasta));
        return servicos;
    }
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
