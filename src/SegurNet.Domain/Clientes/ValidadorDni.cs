namespace SegurNet.Domain.Clientes;

/// <summary>Comprueba la letra del DNI (8 cifras y letra) y del NIE (X, Y o Z, 7 cifras y letra).</summary>
public static class ValidadorDni
{
    private const string Letras = "TRWAGMYFPDXBNJZSQVHLCKE";

    public static string Normalizar(string? valor) =>
        (valor ?? "").Trim().Replace("-", "").Replace(" ", "").ToUpperInvariant();

    public static bool EsValido(string? valor)
    {
        var dni = Normalizar(valor);
        if (dni.Length != 9) return false;

        var cifras = dni[0] switch
        {
            'X' => "0" + dni[1..8],
            'Y' => "1" + dni[1..8],
            'Z' => "2" + dni[1..8],
            _ => dni[..8]
        };
        if (!cifras.All(char.IsAsciiDigit)) return false;

        return Letras[int.Parse(cifras) % 23] == dni[8];
    }
}
