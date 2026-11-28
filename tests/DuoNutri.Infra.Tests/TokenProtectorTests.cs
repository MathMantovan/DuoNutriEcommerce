using DuoNutri.Infra.Data;
using FluentAssertions;
using Xunit;

namespace DuoNutri.Infra.Tests;

public class TokenProtectorTests
{
    [Fact]
    public void Cifra_e_decifra_ida_e_volta()
    {
        TokenProtector.Configurar(Convert.ToBase64String(new byte[32].Select((_, i) => (byte)(i + 1)).ToArray()));
        try
        {
            var c = TokenProtector.Proteger("segredo-123");
            c.Should().StartWith("enc1:").And.NotContain("segredo");
            TokenProtector.Revelar(c).Should().Be("segredo-123");
            TokenProtector.Revelar("texto-antigo").Should().Be("texto-antigo");
        }
        finally { TokenProtector.Configurar(null); }
    }

    [Fact]
    public void Sem_chave_grava_texto_puro()
    {
        TokenProtector.Configurar(null);
        TokenProtector.Proteger("x").Should().Be("x");
    }
}
