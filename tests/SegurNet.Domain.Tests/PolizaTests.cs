using System.Reflection;
using SegurNet.Domain.Comun;
using SegurNet.Domain.Polizas;
using SegurNet.Domain.Productos;

namespace SegurNet.Domain.Tests;

public class PolizaTests
{
    private static readonly DateOnly Inicio = new(2026, 1, 10);
    private static readonly DateTime Ahora = new(2026, 1, 10, 9, 0, 0, DateTimeKind.Utc);

    internal static Poliza NuevaPoliza(FormaPago pago = FormaPago.Trimestral, DateOnly? inicio = null)
    {
        var producto = new Producto(TipoProducto.Hogar, "Hogar", 120m);
        var fecha = inicio ?? Inicio;
        return new Poliza(1, producto, fecha, pago, new Vivienda("Calle Mayor 1", 100, 2000, 20000m), null, 290m,
            fecha.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc).AddDays(-1), "agente");
    }

    internal static Poliza PolizaActiva(FormaPago pago = FormaPago.Trimestral, DateOnly? inicio = null)
    {
        var poliza = NuevaPoliza(pago, inicio);
        var fecha = inicio ?? Inicio;
        poliza.Emitir("HOG-2026-000001", Dinero.Repartir(290m, pago == FormaPago.Trimestral ? 4 : 1), fecha,
            fecha.ToDateTime(new TimeOnly(9, 0), DateTimeKind.Utc), "agente");
        // Sin base de datos los recibos no tienen Id; se les pone uno para poder pagarlos.
        var id = 1;
        foreach (var recibo in poliza.Recibos)
            typeof(Recibo).GetProperty(nameof(Recibo.Id))!.SetValue(recibo, id++);
        return poliza;
    }

    [Fact]
    public void Una_poliza_nueva_esta_en_borrador_y_sin_numero()
    {
        var poliza = NuevaPoliza();
        Assert.Equal(EstadoPoliza.Borrador, poliza.Estado);
        Assert.Null(poliza.Numero);
        Assert.Equal(new DateOnly(2027, 1, 9), poliza.FechaFin);
    }

    [Fact]
    public void Emitir_la_activa_y_crea_cuatro_recibos_trimestrales()
    {
        var poliza = PolizaActiva();

        Assert.Equal(EstadoPoliza.Activa, poliza.Estado);
        Assert.Equal("HOG-2026-000001", poliza.Numero);
        Assert.Equal(4, poliza.Recibos.Count);
        Assert.Equal(290m, poliza.Recibos.Sum(r => r.Importe));
        Assert.Equal([new DateOnly(2026, 1, 10), new DateOnly(2026, 4, 10), new DateOnly(2026, 7, 10), new DateOnly(2026, 10, 10)],
            poliza.Recibos.Select(r => r.FechaVencimiento));
        Assert.All(poliza.Recibos, r => Assert.Equal(EstadoRecibo.Pendiente, r.Estado));
    }

    [Fact]
    public void No_se_puede_emitir_dos_veces()
    {
        var poliza = PolizaActiva();
        Assert.Throws<TransicionNoPermitidaException>(() => poliza.Emitir("HOG-2026-000002", [290m], Inicio, Ahora, "agente"));
    }

    [Fact]
    public void Anular_pasa_los_recibos_pendientes_a_anulados_y_no_toca_los_pagados()
    {
        var poliza = PolizaActiva();
        poliza.PagarRecibo(1, Inicio, Ahora, "cliente");

        poliza.Anular("A petición del cliente", Ahora, "agente");

        Assert.Equal(EstadoPoliza.Anulada, poliza.Estado);
        Assert.Equal(EstadoRecibo.Pagado, poliza.Recibos[0].Estado);
        Assert.All(poliza.Recibos.Skip(1), r => Assert.Equal(EstadoRecibo.Anulado, r.Estado));
    }

    [Fact]
    public void Anular_una_poliza_ya_anulada_da_error_de_estado()
    {
        var poliza = PolizaActiva();
        poliza.Anular("Primera vez", Ahora, "agente");

        var error = Assert.Throws<TransicionNoPermitidaException>(() => poliza.Anular("Otra vez", Ahora, "agente"));
        Assert.Contains("anulada", error.Message);
    }

    [Fact]
    public void No_se_puede_anular_un_borrador()
    {
        Assert.Throws<TransicionNoPermitidaException>(() => NuevaPoliza().Anular("x", Ahora, "agente"));
    }

    [Fact]
    public void Cada_cambio_de_estado_queda_en_el_historial()
    {
        var poliza = PolizaActiva();
        poliza.Anular("Venta del piso", Ahora, "Alberto");

        Assert.Equal([null, "Borrador", "Activa"], poliza.Historial.Select(h => h.EstadoAnterior));
        Assert.Equal(["Borrador", "Activa", "Anulada"], poliza.Historial.Select(h => h.EstadoNuevo));
        Assert.Equal("Venta del piso", poliza.Historial[^1].Motivo);
        Assert.Equal("Alberto", poliza.Historial[^1].Usuario);
    }

    [Theory]
    [InlineData(14, EstadoRecibo.Pendiente, EstadoPoliza.Activa)]
    [InlineData(15, EstadoRecibo.Impagado, EstadoPoliza.Activa)]
    [InlineData(29, EstadoRecibo.Impagado, EstadoPoliza.Activa)]
    [InlineData(30, EstadoRecibo.Impagado, EstadoPoliza.Suspendida)]
    public void Impagos_a_los_15_dias_y_suspension_a_los_30(int dias, EstadoRecibo estadoRecibo, EstadoPoliza estadoPoliza)
    {
        var poliza = PolizaActiva();
        var hoy = Inicio.AddDays(dias);

        // Lo que hace la tarea cada noche, día a día.
        for (var d = Inicio; d <= hoy; d = d.AddDays(1))
            poliza.ProcesarImpagos(d, d.ToDateTime(new TimeOnly(2, 0), DateTimeKind.Utc));

        Assert.Equal(estadoRecibo, poliza.Recibos[0].Estado);
        Assert.Equal(estadoPoliza, poliza.Estado);
    }

    [Fact]
    public void Pagar_lo_impagado_reactiva_una_poliza_suspendida()
    {
        var poliza = PolizaActiva();
        var hoy = Inicio.AddDays(30);
        poliza.ProcesarImpagos(hoy, Ahora.AddDays(30));
        Assert.Equal(EstadoPoliza.Suspendida, poliza.Estado);

        poliza.PagarRecibo(1, hoy, Ahora.AddDays(30), "cliente");

        Assert.Equal(EstadoPoliza.Activa, poliza.Estado);
        Assert.Equal(EstadoRecibo.Pagado, poliza.Recibos[0].Estado);
    }

    [Fact]
    public void No_se_puede_pagar_dos_veces_el_mismo_recibo()
    {
        var poliza = PolizaActiva();
        poliza.PagarRecibo(1, Inicio, Ahora, "cliente");
        Assert.Throws<TransicionNoPermitidaException>(() => poliza.PagarRecibo(1, Inicio, Ahora, "cliente"));
    }

    [Fact]
    public void Vence_solo_despues_de_la_fecha_de_fin_y_se_renueva_una_sola_vez()
    {
        var poliza = PolizaActiva(FormaPago.Anual);
        Assert.Throws<ReglaNegocioException>(() => poliza.Vencer(poliza.FechaFin, Ahora));

        poliza.Vencer(poliza.FechaFin.AddDays(1), Ahora);
        Assert.Equal(EstadoPoliza.Vencida, poliza.Estado);

        poliza.MarcarRenovada();
        Assert.Throws<TransicionNoPermitidaException>(poliza.MarcarRenovada);
    }

    [Fact]
    public void Solo_se_renueva_una_poliza_vencida()
    {
        Assert.Throws<TransicionNoPermitidaException>(PolizaActiva().MarcarRenovada);
    }

    [Fact]
    public void Una_poliza_de_hogar_necesita_vivienda()
    {
        var producto = new Producto(TipoProducto.Hogar, "Hogar", 120m);
        Assert.Throws<ReglaNegocioException>(() => new Poliza(1, producto, Inicio, FormaPago.Anual, null,
            new Vehiculo("1234BCD", "Seat", "Ibiza", 2020, 10000m, 30), 100m, Ahora, "agente"));
    }

    [Fact]
    public void Estaba_activa_mira_el_historial_y_las_fechas()
    {
        var poliza = PolizaActiva(FormaPago.Anual);
        poliza.Anular("Baja", new DateTime(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc), "agente");

        Assert.False(poliza.EstabaActivaEn(Inicio.AddDays(-1)));          // antes de empezar
        Assert.True(poliza.EstabaActivaEn(Inicio));
        Assert.True(poliza.EstabaActivaEn(new DateOnly(2026, 2, 28)));
        Assert.False(poliza.EstabaActivaEn(new DateOnly(2026, 3, 1)));    // anulada ese día
        Assert.False(poliza.EstabaActivaEn(new DateOnly(2026, 6, 1)));
    }
}
