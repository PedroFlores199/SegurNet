using SegurNet.Domain.Comun;
using SegurNet.Domain.Productos;

namespace SegurNet.Domain.Polizas;

public record LineaDesglose(string Concepto, decimal Importe);

public record ResultadoPrima(IReadOnlyList<LineaDesglose> Desglose, decimal PrimaAnual, IReadOnlyList<decimal> Recibos);

/// <summary>
/// Calcula la prima anual. Cada línea del desglose se redondea a céntimos y la prima es la suma
/// de las líneas, así el desglose siempre cuadra con el total.
/// Los recargos y descuentos por edad o antigüedad se calculan sobre el subtotal (base + parte variable)
/// y se suman entre sí, de modo que el orden en que se aplican no cambia el resultado.
/// </summary>
public static class CalculadoraPrima
{
    public const decimal PrecioMetroCuadrado = 0.90m;
    public const decimal PorcentajeContenido = 0.004m;
    public const decimal RecargoViviendaAntigua = 0.15m;
    public const int AnioViviendaAntigua = 1980;

    public const decimal PorcentajeValorVehiculo = 0.03m;
    public const decimal RecargoConductorJoven = 0.40m;
    public const decimal DescuentoConductorExperto = -0.10m;
    public const decimal RecargoVehiculoAntiguo = 0.10m;

    public const decimal RecargoTrimestral = 0.03m;
    public const decimal DescuentoRenovacion = -0.05m;

    public static ResultadoPrima Calcular(Producto producto, Vivienda? vivienda, Vehiculo? vehiculo,
        FormaPago formaPago, int anioActual, bool descuentoRenovacion = false)
    {
        var lineas = new List<LineaDesglose> { new("Prima base", producto.PrimaBase) };

        if (producto.Tipo == TipoProducto.Hogar)
        {
            if (vivienda is null) throw new ReglaNegocioException("Faltan los datos de la vivienda.");
            lineas.Add(new($"{vivienda.MetrosCuadrados} m² × 0,90 €", Dinero.Redondear(vivienda.MetrosCuadrados * PrecioMetroCuadrado)));
            lineas.Add(new("0,4 % del valor del contenido", Dinero.Redondear(vivienda.ValorContenido * PorcentajeContenido)));

            var subtotal = Suma(lineas);
            if (vivienda.AnioConstruccion < AnioViviendaAntigua)
                lineas.Add(new("Recargo del 15 % (vivienda anterior a 1980)", Dinero.Redondear(subtotal * RecargoViviendaAntigua)));
        }
        else
        {
            if (vehiculo is null) throw new ReglaNegocioException("Faltan los datos del vehículo.");
            lineas.Add(new("3 % del valor del vehículo", Dinero.Redondear(vehiculo.Valor * PorcentajeValorVehiculo)));

            var subtotal = Suma(lineas);
            if (vehiculo.EdadConductor < 25)
                lineas.Add(new("Recargo del 40 % (conductor menor de 25 años)", Dinero.Redondear(subtotal * RecargoConductorJoven)));
            else if (vehiculo.EdadConductor > 40)
                lineas.Add(new("Descuento del 10 % (conductor mayor de 40 años)", Dinero.Redondear(subtotal * DescuentoConductorExperto)));

            if (anioActual - vehiculo.Anio > 10)
                lineas.Add(new("Recargo del 10 % (vehículo de más de 10 años)", Dinero.Redondear(subtotal * RecargoVehiculoAntiguo)));
        }

        if (descuentoRenovacion)
            lineas.Add(new("Descuento del 5 % por renovación sin siniestros", Dinero.Redondear(Suma(lineas) * DescuentoRenovacion)));

        if (formaPago == FormaPago.Trimestral)
            lineas.Add(new("Recargo del 3 % por pago trimestral", Dinero.Redondear(Suma(lineas) * RecargoTrimestral)));

        var prima = Suma(lineas);
        var recibos = Dinero.Repartir(prima, formaPago == FormaPago.Trimestral ? 4 : 1);
        return new ResultadoPrima(lineas, prima, recibos);
    }

    private static decimal Suma(IEnumerable<LineaDesglose> lineas) => lineas.Sum(l => l.Importe);
}
