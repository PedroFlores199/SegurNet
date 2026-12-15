namespace SegurNet.Domain.Comun;

public static class Dinero
{
    /// <summary>Redondeo comercial a céntimos: 0,005 sube a 0,01.</summary>
    public static decimal Redondear(decimal importe) => Math.Round(importe, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Reparte un importe en partes iguales sin perder céntimos: cada parte se redondea hacia abajo
    /// y lo que sobra se suma a la primera.
    /// </summary>
    public static IReadOnlyList<decimal> Repartir(decimal total, int partes)
    {
        if (partes < 1) throw new ArgumentOutOfRangeException(nameof(partes));
        var cuota = Math.Floor(total * 100 / partes) / 100;
        var primera = total - cuota * (partes - 1);
        return [primera, .. Enumerable.Repeat(cuota, partes - 1)];
    }
}
