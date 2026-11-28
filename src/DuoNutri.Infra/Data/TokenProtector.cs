using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace DuoNutri.Infra.Data;

/// <summary>
/// Cifra tokens do Bling em repouso (AES-256-GCM). A chave vem de Security:TokenKey (base64, 32 bytes).
/// Sem chave configurada o valor e gravado em texto puro (apenas desenvolvimento/testes).
/// Formato cifrado: "enc1:" + base64(nonce|tag|cipher). Valores antigos em texto puro continuam legiveis.
/// </summary>
public static class TokenProtector
{
    private const string Prefixo = "enc1:";
    private static byte[]? _key;

    public static void Configurar(string? base64Key)
    {
        if (string.IsNullOrWhiteSpace(base64Key)) { _key = null; return; }
        var k = Convert.FromBase64String(base64Key);
        if (k.Length != 32) throw new InvalidOperationException("Security:TokenKey deve ter 32 bytes (base64).");
        _key = k;
    }

    public static bool Ativo => _key is not null;

    public static string Proteger(string valor)
    {
        if (_key is null || string.IsNullOrEmpty(valor)) return valor;
        var nonce = RandomNumberGenerator.GetBytes(12);
        var plain = Encoding.UTF8.GetBytes(valor);
        var cipher = new byte[plain.Length];
        var tag = new byte[16];
        using var aes = new AesGcm(_key, 16);
        aes.Encrypt(nonce, plain, cipher, tag);
        return Prefixo + Convert.ToBase64String([.. nonce, .. tag, .. cipher]);
    }

    public static string Revelar(string valor)
    {
        if (string.IsNullOrEmpty(valor) || !valor.StartsWith(Prefixo)) return valor;
        if (_key is null) throw new InvalidOperationException("Token cifrado no banco, mas Security:TokenKey nao esta configurada.");
        var raw = Convert.FromBase64String(valor[Prefixo.Length..]);
        var nonce = raw[..12]; var tag = raw[12..28]; var cipher = raw[28..];
        var plain = new byte[cipher.Length];
        using var aes = new AesGcm(_key, 16);
        aes.Decrypt(nonce, cipher, tag, plain);
        return Encoding.UTF8.GetString(plain);
    }

    public static ValueConverter<string, string> Converter { get; } = new(v => Proteger(v), v => Revelar(v));
}
