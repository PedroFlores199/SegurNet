using SegurNet.Domain.Clientes;

namespace SegurNet.Domain.Tests;

public class ValidadorDniTests
{
    [Theory]
    [InlineData("12345678Z")]
    [InlineData("12345678z")]
    [InlineData("12345678-Z")]
    [InlineData("00000000T")]
    [InlineData("X1234567L")] // NIE
    [InlineData("Y0000000Z")]
    public void Acepta_dni_y_nie_con_letra_correcta(string dni) => Assert.True(ValidadorDni.EsValido(dni));

    [Theory]
    [InlineData("12345678A")] // letra que no toca
    [InlineData("1234567Z")]  // faltan cifras
    [InlineData("123456789")] // sin letra
    [InlineData("ABCDEFGHZ")]
    [InlineData("")]
    [InlineData(null)]
    public void Rechaza_dni_mal_formado(string? dni) => Assert.False(ValidadorDni.EsValido(dni));

    [Fact]
    public void Normaliza_quitando_espacios_y_guiones() => Assert.Equal("12345678Z", ValidadorDni.Normalizar(" 12345678-z "));
}
