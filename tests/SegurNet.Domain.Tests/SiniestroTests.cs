using SegurNet.Domain.Comun;
using SegurNet.Domain.Polizas;
using SegurNet.Domain.Siniestros;

namespace SegurNet.Domain.Tests;

public class SiniestroTests
{
    private static readonly DateOnly Inicio = new(2026, 1, 10);
    private static readonly DateTime Ahora = new(2026, 2, 1, 10, 0, 0, DateTimeKind.Utc);

    private static Siniestro Abrir(Poliza? poliza = null, DateOnly? suceso = null, DateOnly? hoy = null) =>
        Siniestro.Abrir(poliza ?? PolizaTests.PolizaActiva(FormaPago.Anual), "SIN-2026-000001",
            suceso ?? new DateOnly(2026, 1, 25), hoy ?? new DateOnly(2026, 2, 1), "Rotura de tubería", 1500m, Ahora, "cliente");

    private static Siniestro EnPeritaje()
    {
        var s = Abrir();
        s.AsignarPerito("perito-1", "Pablo", Ahora, "agente");
        return s;
    }

    [Fact]
    public void Se_abre_si_la_poliza_estaba_activa_y_dentro_de_30_dias()
    {
        var s = Abrir();
        Assert.Equal(EstadoSiniestro.Abierto, s.Estado);
        Assert.Equal(new DateOnly(2026, 2, 1), s.FechaApertura);
    }

    [Theory]
    [InlineData(30, true)]
    [InlineData(31, false)]
    public void Como_mucho_30_dias_despues_del_suceso(int dias, bool permitido)
    {
        var suceso = new DateOnly(2026, 2, 1);
        var poliza = PolizaTests.PolizaActiva(FormaPago.Anual);
        var abrir = () => Abrir(poliza, suceso, suceso.AddDays(dias));

        if (permitido) abrir();
        else Assert.Throws<ReglaNegocioException>(abrir);
    }

    [Fact]
    public void No_se_abre_si_la_poliza_esta_anulada()
    {
        var poliza = PolizaTests.PolizaActiva(FormaPago.Anual);
        poliza.Anular("Baja", new DateTime(2026, 1, 20, 9, 0, 0, DateTimeKind.Utc), "agente");

        var error = Assert.Throws<ReglaNegocioException>(() => Abrir(poliza, new DateOnly(2026, 1, 25)));
        Assert.Contains("no estaba activa", error.Message);
    }

    [Fact]
    public void Si_se_abre_por_un_suceso_anterior_a_la_anulacion()
    {
        var poliza = PolizaTests.PolizaActiva(FormaPago.Anual);
        poliza.Anular("Baja", new DateTime(2026, 1, 20, 9, 0, 0, DateTimeKind.Utc), "agente");

        Assert.Equal(EstadoSiniestro.Abierto, Abrir(poliza, new DateOnly(2026, 1, 15)).Estado);
    }

    [Fact]
    public void No_se_abre_con_fecha_futura()
    {
        Assert.Throws<ReglaNegocioException>(() => Abrir(suceso: new DateOnly(2026, 2, 2)));
    }

    [Fact]
    public void Ciclo_completo_abierto_peritaje_aprobado_pagado()
    {
        var s = EnPeritaje();
        Assert.Equal(EstadoSiniestro.EnPeritaje, s.Estado);
        Assert.Equal("perito-1", s.PeritoId);

        s.Valorar(1200m, 20000m, esAdministrador: false, Ahora, "Pablo");
        Assert.Equal(EstadoSiniestro.Aprobado, s.Estado);

        s.Pagar(new DateOnly(2026, 2, 10), Ahora, "admin");
        Assert.Equal(EstadoSiniestro.Pagado, s.Estado);
        Assert.Equal(["Abierto", "EnPeritaje", "Aprobado", "Pagado"], s.Historial.Select(h => h.EstadoNuevo));
    }

    [Fact]
    public void No_se_puede_valorar_sin_perito()
    {
        Assert.Throws<TransicionNoPermitidaException>(() => Abrir().Valorar(100m, 20000m, false, Ahora, "Pablo"));
    }

    [Fact]
    public void El_importe_no_puede_pasar_del_valor_asegurado()
    {
        var s = EnPeritaje();
        Assert.Throws<ReglaNegocioException>(() => s.Valorar(20000.01m, 20000m, false, Ahora, "Pablo"));
        s.Valorar(20000m, 20000m, true, Ahora, "admin");
        Assert.Equal(EstadoSiniestro.Aprobado, s.Estado);
    }

    [Theory]
    [InlineData(3000.00, false)]
    [InlineData(3000.01, true)]
    public void Mas_de_3000_euros_queda_pendiente_de_un_administrador(decimal importe, bool pendiente)
    {
        var s = EnPeritaje();
        s.Valorar(importe, 20000m, esAdministrador: false, Ahora, "Pablo");

        Assert.Equal(pendiente, s.PendienteAprobacion);
        Assert.Equal(pendiente ? EstadoSiniestro.EnPeritaje : EstadoSiniestro.Aprobado, s.Estado);
    }

    [Fact]
    public void El_administrador_aprueba_lo_pendiente()
    {
        var s = EnPeritaje();
        s.Valorar(4500m, 20000m, false, Ahora, "Pablo");

        s.AprobarValoracion(Ahora, "admin");

        Assert.Equal(EstadoSiniestro.Aprobado, s.Estado);
        Assert.False(s.PendienteAprobacion);
    }

    [Fact]
    public void No_se_puede_pagar_lo_pendiente_de_aprobacion()
    {
        var s = EnPeritaje();
        s.Valorar(4500m, 20000m, false, Ahora, "Pablo");
        Assert.Throws<TransicionNoPermitidaException>(() => s.Pagar(new DateOnly(2026, 2, 10), Ahora, "admin"));
    }

    [Fact]
    public void Rechazado_no_se_puede_pagar()
    {
        var s = EnPeritaje();
        s.Rechazar("Daño previo a la póliza", Ahora, "Pablo");

        Assert.Equal(EstadoSiniestro.Rechazado, s.Estado);
        Assert.Throws<TransicionNoPermitidaException>(() => s.Pagar(new DateOnly(2026, 2, 10), Ahora, "admin"));
    }
}
