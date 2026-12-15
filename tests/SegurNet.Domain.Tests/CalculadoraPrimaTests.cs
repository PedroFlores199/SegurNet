using SegurNet.Domain.Comun;
using SegurNet.Domain.Polizas;
using SegurNet.Domain.Productos;

namespace SegurNet.Domain.Tests;

public class CalculadoraPrimaTests
{
    private static readonly Producto Hogar = new(TipoProducto.Hogar, "Hogar", 120m);
    private static readonly Producto Auto = new(TipoProducto.Auto, "Auto", 250m);
    private const int Anio = 2026;

    private static Vivienda Casa(int anio = 2000, int m2 = 100, decimal contenido = 20000m) => new("Calle Mayor 1", m2, anio, contenido);
    private static Vehiculo Coche(int edad = 30, int anio = 2020, decimal valor = 10000m) => new("1234BCD", "Seat", "Ibiza", anio, valor, edad);

    [Fact]
    public void Hogar_suma_base_metros_y_contenido()
    {
        // 120 + 100 × 0,90 + 0,4 % de 20.000 = 120 + 90 + 80
        var r = CalculadoraPrima.Calcular(Hogar, Casa(), null, FormaPago.Anual, Anio);

        Assert.Equal(290m, r.PrimaAnual);
        Assert.Equal(3, r.Desglose.Count);
        Assert.Equal(r.PrimaAnual, r.Desglose.Sum(l => l.Importe));
    }

    [Theory]
    [InlineData(1979, 333.50)] // 290 + 15 % = 333,50
    [InlineData(1980, 290.00)] // 1980 ya no es «antes de 1980»
    public void Hogar_recargo_del_15_solo_si_es_anterior_a_1980(int anioConstruccion, decimal esperado)
    {
        var r = CalculadoraPrima.Calcular(Hogar, Casa(anioConstruccion), null, FormaPago.Anual, Anio);
        Assert.Equal(esperado, r.PrimaAnual);
    }

    [Fact]
    public void Auto_suma_base_y_3_por_ciento_del_valor()
    {
        // 250 + 3 % de 10.000 = 550
        var r = CalculadoraPrima.Calcular(Auto, null, Coche(), FormaPago.Anual, Anio);
        Assert.Equal(550m, r.PrimaAnual);
    }

    [Theory]
    [InlineData(24, 770.00)] // +40 %
    [InlineData(25, 550.00)] // 25 años ya no es «menos de 25»
    [InlineData(40, 550.00)] // 40 años no es «más de 40»
    [InlineData(41, 495.00)] // −10 %
    public void Auto_edad_del_conductor(int edad, decimal esperado)
    {
        var r = CalculadoraPrima.Calcular(Auto, null, Coche(edad), FormaPago.Anual, Anio);
        Assert.Equal(esperado, r.PrimaAnual);
    }

    [Theory]
    [InlineData(2016, 550.00)] // 10 años: sin recargo
    [InlineData(2015, 605.00)] // 11 años: +10 %
    public void Auto_recargo_si_el_coche_tiene_mas_de_10_anios(int anioCoche, decimal esperado)
    {
        var r = CalculadoraPrima.Calcular(Auto, null, Coche(anio: anioCoche), FormaPago.Anual, Anio);
        Assert.Equal(esperado, r.PrimaAnual);
    }

    [Fact]
    public void Auto_los_porcentajes_se_suman_sobre_el_subtotal()
    {
        // Conductor de 22 y coche de 2010: 550 + 40 % (220) + 10 % (55) = 825
        var r = CalculadoraPrima.Calcular(Auto, null, Coche(22, 2010), FormaPago.Anual, Anio);
        Assert.Equal(825m, r.PrimaAnual);
    }

    [Fact]
    public void Trimestral_suma_un_3_por_ciento_y_hace_cuatro_recibos()
    {
        // 550 + 3 % = 566,50 → 141,62 × 3 + 141,64
        var r = CalculadoraPrima.Calcular(Auto, null, Coche(), FormaPago.Trimestral, Anio);

        Assert.Equal(566.50m, r.PrimaAnual);
        Assert.Equal([141.64m, 141.62m, 141.62m, 141.62m], r.Recibos);
        Assert.Equal(r.PrimaAnual, r.Recibos.Sum());
    }

    [Theory]
    [InlineData(100.00, 25.00, 25.00)]
    [InlineData(100.01, 25.01, 25.00)]
    [InlineData(100.02, 25.02, 25.00)]
    [InlineData(100.03, 25.03, 25.00)]
    [InlineData(333.35, 83.36, 83.33)]
    public void Repartir_en_cuatro_el_centimo_que_sobra_va_al_primero(decimal total, decimal primero, decimal resto)
    {
        var partes = Dinero.Repartir(total, 4);

        Assert.Equal(total, partes.Sum());
        Assert.Equal(primero, partes[0]);
        Assert.All(partes.Skip(1), p => Assert.Equal(resto, p));
    }

    [Fact]
    public void Anual_es_un_solo_recibo_por_la_prima_entera()
    {
        var r = CalculadoraPrima.Calcular(Hogar, Casa(), null, FormaPago.Anual, Anio);
        Assert.Equal([r.PrimaAnual], r.Recibos);
    }

    [Fact]
    public void Renovacion_sin_siniestros_tiene_un_5_por_ciento_de_descuento()
    {
        var r = CalculadoraPrima.Calcular(Auto, null, Coche(), FormaPago.Anual, Anio, descuentoRenovacion: true);
        Assert.Equal(522.50m, r.PrimaAnual); // 550 − 5 %
    }

    [Fact]
    public void Se_redondea_a_centimos()
    {
        // 120 + 33 × 0,90 (29,70) + 0,4 % de 1.234,56 (4,93824 → 4,94) = 154,64
        var r = CalculadoraPrima.Calcular(Hogar, Casa(m2: 33, contenido: 1234.56m), null, FormaPago.Anual, Anio);
        Assert.Equal(154.64m, r.PrimaAnual);
    }

    [Fact]
    public void Hogar_sin_vivienda_es_un_error()
    {
        Assert.Throws<ReglaNegocioException>(() => CalculadoraPrima.Calcular(Hogar, null, null, FormaPago.Anual, Anio));
    }
}
