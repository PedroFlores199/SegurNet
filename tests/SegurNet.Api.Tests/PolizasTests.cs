using System.Net;
using System.Net.Http.Json;
using SegurNet.Application.Polizas;
using SegurNet.Domain.Polizas;

namespace SegurNet.Api.Tests;

[Collection(nameof(ColeccionApi))]
public class PolizasTests(FabricaApi api)
{
    [Fact]
    public async Task Simular_devuelve_precio_y_desglose_sin_guardar_nada()
    {
        var agente = await api.ComoAsync(Ayudas.Agente);
        var antes = (await (await agente.GetAsync("/api/polizas")).LeerAsync<SegurNet.Application.Comun.Pagina<PolizaResumenDto>>()).Total;

        // Hogar Esencial (120 €), 90 m², contenido 20.000 €: 120 + 81 + 80 = 281; trimestral +3 % = 289,43
        var simulacion = await (await agente.PostAsJsonAsync("/api/polizas/simular",
                new SimularPolizaRequest(1, FormaPago.Trimestral, new DatosVivienda("Calle Mayor 1", 90, 1995, 20000m), null), FabricaApi.Json))
            .LeerAsync<SimulacionDto>();

        Assert.Equal(289.43m, simulacion.PrimaAnual);
        Assert.Equal(simulacion.PrimaAnual, simulacion.Desglose.Sum(l => l.Importe));
        Assert.Equal(simulacion.PrimaAnual, simulacion.Recibos.Sum());
        var despues = (await (await agente.GetAsync("/api/polizas")).LeerAsync<SegurNet.Application.Comun.Pagina<PolizaResumenDto>>()).Total;
        Assert.Equal(antes, despues);
    }

    [Fact]
    public async Task Emitir_le_da_numero_y_crea_los_recibos()
    {
        var agente = await api.ComoAsync(Ayudas.Agente);

        var poliza = await agente.CrearPolizaActivaAsync(api.Hoy);

        Assert.Equal(EstadoPoliza.Activa, poliza.Estado);
        Assert.Matches(@"^HOG-2026-\d{6}$", poliza.Numero);
        Assert.Equal(4, poliza.Recibos.Count);
        Assert.Equal(poliza.PrimaAnual, poliza.Recibos.Sum(r => r.Importe));
    }

    [Fact]
    public async Task Veinte_emisiones_a_la_vez_salen_con_numeros_seguidos_y_sin_repetir()
    {
        var agente = await api.ComoAsync(Ayudas.Agente);
        var borradores = new List<PolizaDetalleDto>();
        for (var i = 0; i < 20; i++) borradores.Add(await agente.CrearBorradorAsync(api.Hoy));

        // Las 20 a la vez, cada una con su propia conexión HTTP.
        var tareas = borradores.Select(async b =>
        {
            var http = await api.ComoAsync(Ayudas.Agente);
            return await (await http.PostAsync($"/api/polizas/{b.Id}/emitir", null)).LeerAsync<PolizaDetalleDto>();
        });
        var emitidas = await Task.WhenAll(tareas);

        var numeros = emitidas.Select(p => int.Parse(p.Numero![^6..])).Order().ToList();
        Assert.Equal(20, numeros.Distinct().Count());
        Assert.Equal(Enumerable.Range(numeros[0], 20), numeros);
    }

    [Fact]
    public async Task Anular_una_poliza_ya_anulada_responde_409()
    {
        var agente = await api.ComoAsync(Ayudas.Agente);
        var poliza = await agente.CrearPolizaActivaAsync(api.Hoy);

        var anulada = await (await agente.PostAsJsonAsync($"/api/polizas/{poliza.Id}/anular", new AnularPolizaRequest("Venta"), FabricaApi.Json))
            .LeerAsync<PolizaDetalleDto>();
        Assert.Equal(EstadoPoliza.Anulada, anulada.Estado);
        Assert.All(anulada.Recibos, r => Assert.Equal(EstadoRecibo.Anulado, r.Estado));

        var otraVez = await agente.PostAsJsonAsync($"/api/polizas/{poliza.Id}/anular", new AnularPolizaRequest("Otra"), FabricaApi.Json);
        var problema = await otraVez.ProblemaAsync(HttpStatusCode.Conflict);
        Assert.Contains("anulada", problema.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Emitir_dos_veces_responde_409()
    {
        var agente = await api.ComoAsync(Ayudas.Agente);
        var poliza = await agente.CrearPolizaActivaAsync(api.Hoy);
        await (await agente.PostAsync($"/api/polizas/{poliza.Id}/emitir", null)).ProblemaAsync(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Si_dos_personas_editan_el_mismo_borrador_la_segunda_recibe_409()
    {
        var agente = await api.ComoAsync(Ayudas.Agente);
        var borrador = await agente.CrearBorradorAsync(api.Hoy);
        var vivienda = new DatosVivienda("Calle Mayor 1", 90, 1995, 20000m);

        // Las dos leyeron la misma versión.
        var primera = new ActualizarPolizaRequest(api.Hoy, FormaPago.Anual, vivienda, null, borrador.Version);
        var segunda = new ActualizarPolizaRequest(api.Hoy, FormaPago.Trimestral, vivienda with { MetrosCuadrados = 120 }, null, borrador.Version);

        (await agente.PutAsJsonAsync($"/api/polizas/{borrador.Id}", primera, FabricaApi.Json)).EnsureSuccessStatusCode();
        await (await agente.PutAsJsonAsync($"/api/polizas/{borrador.Id}", segunda, FabricaApi.Json)).ProblemaAsync(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Renovar_crea_una_poliza_nueva_enlazada_con_descuento_si_no_hubo_siniestros()
    {
        var agente = await api.ComoAsync(Ayudas.Agente);
        var admin = await api.ComoAsync(Ayudas.Admin);
        var poliza = await agente.CrearPolizaActivaAsync(api.Hoy, pago: FormaPago.Anual);

        // Antes de vencer no se puede renovar.
        await (await agente.PostAsync($"/api/polizas/{poliza.Id}/renovar", null)).ProblemaAsync(HttpStatusCode.Conflict);

        // Se adelanta el reloj un año y un día, y la tarea nocturna la da por vencida.
        (await admin.PostAsync($"/api/recibos/{poliza.Recibos[0].Id}/pagar", null)).EnsureSuccessStatusCode();
        api.Reloj.Advance(TimeSpan.FromDays(366));
        try
        {
            admin = await api.ComoAsync(Ayudas.Admin);
            (await admin.PostAsync("/api/tareas/proceso-nocturno", null)).EnsureSuccessStatusCode();
            var vencida = await (await admin.GetAsync($"/api/polizas/{poliza.Id}")).LeerAsync<PolizaDetalleDto>();
            Assert.Equal(EstadoPoliza.Vencida, vencida.Estado);

            var nueva = await (await admin.PostAsync($"/api/polizas/{poliza.Id}/renovar", null)).LeerAsync<PolizaDetalleDto>();

            Assert.Equal(EstadoPoliza.Activa, nueva.Estado);
            Assert.Equal(poliza.Id, nueva.PolizaAnteriorId);
            Assert.Equal(poliza.FechaFin.AddDays(1), nueva.FechaInicio);
            Assert.Equal(Math.Round(poliza.PrimaAnual * 0.95m, 2), nueva.PrimaAnual);
            await (await admin.PostAsync($"/api/polizas/{poliza.Id}/renovar", null)).ProblemaAsync(HttpStatusCode.Conflict);
        }
        finally
        {
            api.Reloj.Reiniciar();
        }
    }

    [Fact]
    public async Task El_pdf_de_la_poliza_es_un_pdf()
    {
        var agente = await api.ComoAsync(Ayudas.Agente);
        var poliza = await agente.CrearPolizaActivaAsync(api.Hoy);

        var respuesta = await agente.GetAsync($"/api/polizas/{poliza.Id}/pdf");

        respuesta.EnsureSuccessStatusCode();
        Assert.Equal("application/pdf", respuesta.Content.Headers.ContentType?.MediaType);
        var bytes = await respuesta.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF"u8.ToArray(), bytes[..4]);
    }
}
