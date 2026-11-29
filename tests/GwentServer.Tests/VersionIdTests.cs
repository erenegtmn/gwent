using System.Globalization;
using GwentNet;
using Xunit;

namespace GwentServer.Tests;

/// <summary>Sürüm kimliği Windows bölge ayarından bağımsız olmalı (tr-TR "0,6" / en-US "0.6" yüzünden iki bilgisayar uyuşmuyordu).</summary>
public class VersionIdTests
{
    [Theory]
    [InlineData("tr-TR")]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    [InlineData("fr-FR")]
    public void Version_is_the_same_in_every_culture(string name)
    {
        var old = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(name);
            Assert.Equal(ProtocolInfo.Version, ProtocolInfo.Compute());
        }
        finally { CultureInfo.CurrentCulture = old; }
    }
}
