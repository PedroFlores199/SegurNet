using System.Net;
using System.Net.Http.Json;
using SegurNet.Application.Comun;
using SegurNet.Application.Polizas;
using SegurNet.Application.Siniestros;
using SegurNet.Application.Tareas;
using SegurNet.Application.Usuarios;
using SegurNet.Domain.Polizas;
using SegurNet.Domain.Siniestros;

namespace SegurNet.Api.Tests;

[Collection(nameof(ColeccionApi))]
public class SiniestrosYTareasTests(FabricaApi api)
{
    private async Task<string> IdDeAsync(HttpClient http, string email)
    {
        var peritos = await (await http.GetAsync("/api/usuarios?rol=Perito")).LeerAsync<List<UsuarioDto>>();
        return peritos.Single(p => p.Email == email).Id;
    }

    private async Task<SiniestroDetalleDto> AbrirAsync(HttpClient http, int polizaId, DateOnly? suceso = null) =>
        await (await http.PostAsJsonAsync("/api/siniestros",
                new AbrirSiniestroRequest(polizaId, suceso ?? api.Hoy, "Rotura de tubería en la cocina", 1500m), FabricaApi.Json))
            .LeerAsync<SiniestroDetalleDto>(HttpStatusCode.Created);

    [Fact]
    public async Task Un_parte_de_una_poliza_anulada_se_rechaza()
    {
        var agente = await api.ComoAsync(Ayudas.Agente);
        var poliza = await agente.CrearPolizaActivaAsync(api.Hoy);
        (await agente.PostAsJsonAsync($"/api/polizas/{poliza.Id}/anular", new AnularPolizaRequest("Baja"), FabricaApi.Json)).EnsureSuccessStatusCode();

        var respuesta = await agente.PostAsJsonAsync("/api/siniestros",
            new AbrirSiniestroRequest(poliza.Id, api.Hoy, "Incendio", 500m), FabricaApi.Json);

        var problema = await respuesta.ProblemaAsync(HttpStatusCode.BadRequest);
        Assert.Contains("no estaba activa", problema.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Ciclo_completo_y_el_perito_solo_toca_lo_suyo()
    {
        var agente = await api.ComoAsync(Ayudas.Agente);
        var perito = await api.ComoAsync(Ayudas.Perito);
        var perito2 = await api.ComoAsync(Ayudas.Perito2);
        var poliza = await agente.CrearPolizaActivaAsync(api.Hoy);

        var siniestro = await AbrirAsync(agente, poliza.Id);
        Assert.Matches(@"^SIN-2026-\d{6}$", siniestro.Numero);
        Assert.Equal(EstadoSiniestro.Abierto, siniestro.Estado);

        var idPerito = await IdDeAsync(agente, Ayudas.Perito);
        (await agente.PostAsJsonAsync($"/api/siniestros/{siniestro.Id}/asignar", new AsignarPeritoRequest(idPerito), FabricaApi.Json)).EnsureSuccessStatusCode();

        // El otro perito ni lo ve en su bandeja ni puede abrirlo o valorarlo.
        var bandeja2 = await (await perito2.GetAsync("/api/siniestros")).LeerAsync<Pagina<SiniestroResumenDto>>();
        Assert.DoesNotContain(bandeja2.Elementos, s => s.Id == siniestro.Id);
        await (await perito2.GetAsync($"/api/siniestros/{siniestro.Id}")).ProblemaAsync(HttpStatusCode.Forbidden);
        await (await perito2.PostAsJsonAsync($"/api/siniestros/{siniestro.Id}/valorar", new ValorarSiniestroRequest(100m), FabricaApi.Json))
            .ProblemaAsync(HttpStatusCode.Forbidden);

        // El suyo sí. Por encima del valor asegurado, 400.
        var bandeja = await (await perito.GetAsync("/api/siniestros")).LeerAsync<Pagina<SiniestroResumenDto>>();
        Assert.Contains(bandeja.Elementos, s => s.Id == siniestro.Id);
        await (await perito.PostAsJsonAsync($"/api/siniestros/{siniestro.Id}/valorar", new ValorarSiniestroRequest(20000.01m), FabricaApi.Json))
            .ProblemaAsync(HttpStatusCode.BadRequest);

        var valorado = await (await perito.PostAsJsonAsync($"/api/siniestros/{siniestro.Id}/valorar", new ValorarSiniestroRequest(1200m), FabricaApi.Json))
            .LeerAsync<SiniestroDetalleDto>();
        Assert.Equal(EstadoSiniestro.Aprobado, valorado.Estado);

        var pagado = await (await agente.PostAsync($"/api/siniestros/{siniestro.Id}/pagar", null)).LeerAsync<SiniestroDetalleDto>();
        Assert.Equal(EstadoSiniestro.Pagado, pagado.Estado);
        Assert.Equal(["Abierto", "EnPeritaje", "Aprobado", "Pagado"], pagado.Historial.Select(h => h.EstadoNuevo));
    }

    [Fact]
    public async Task Mas_de_3000_euros_necesita_la_aprobacion_de_un_administrador()
    {
        var agente = await api.ComoAsync(Ayudas.Agente);
        var perito = await api.ComoAsync(Ayudas.Perito);
        var admin = await api.ComoAsync(Ayudas.Admin);
        var poliza = await agente.CrearPolizaActivaAsync(api.Hoy);
        var siniestro = await AbrirAsync(agente, poliza.Id);
        (await agente.PostAsJsonAsync($"/api/siniestros/{siniestro.Id}/asignar", new AsignarPeritoRequest(await IdDeAsync(agente, Ayudas.Perito)), FabricaApi.Json))
            .EnsureSuccessStatusCode();

        var valorado = await (await perito.PostAsJsonAsync($"/api/siniestros/{siniestro.Id}/valorar", new ValorarSiniestroRequest(4500m), FabricaApi.Json))
            .LeerAsync<SiniestroDetalleDto>();
        Assert.True(valorado.PendienteAprobacion);
        Assert.Equal(EstadoSiniestro.EnPeritaje, valorado.Estado);

        // Ni el perito ni el agente pueden aprobarlo; el administrador sí.
        await (await perito.PostAsync($"/api/siniestros/{siniestro.Id}/aprobar", null)).ProblemaAsync(HttpStatusCode.Forbidden);
        await (await agente.PostAsync($"/api/siniestros/{siniestro.Id}/pagar", null)).ProblemaAsync(HttpStatusCode.Conflict);
        var aprobado = await (await admin.PostAsync($"/api/siniestros/{siniestro.Id}/aprobar", null)).LeerAsync<SiniestroDetalleDto>();
        Assert.Equal(EstadoSiniestro.Aprobado, aprobado.Estado);
    }

    [Fact]
    public async Task Con_el_reloj_adelantado_el_recibo_pasa_a_impagado_y_la_poliza_se_suspende()
    {
        var agente = await api.ComoAsync(Ayudas.Agente);
        var poliza = await agente.CrearPolizaActivaAsync(api.Hoy);
        var primerRecibo = poliza.Recibos[0];

        try
        {
            // 15 días después del vencimiento: Impagado.
            api.Reloj.Advance(TimeSpan.FromDays(15));
            var admin = await api.ComoAsync(Ayudas.Admin);
            var resultado = await (await admin.PostAsync("/api/tareas/proceso-nocturno", null)).LeerAsync<ResultadoProcesoNocturno>();
            Assert.True(resultado.RecibosImpagados >= 1);

            var tras15 = await (await agente.GetAsync($"/api/polizas/{poliza.Id}")).LeerAsync<PolizaDetalleDto>();
            Assert.Equal(EstadoRecibo.Impagado, tras15.Recibos[0].Estado);
            Assert.Equal(EstadoPoliza.Activa, tras15.Estado);

            // 30 días: la póliza se suspende.
            api.Reloj.Advance(TimeSpan.FromDays(15));
            admin = await api.ComoAsync(Ayudas.Admin);
            (await admin.PostAsync("/api/tareas/proceso-nocturno", null)).EnsureSuccessStatusCode();
            var tras30 = await (await admin.GetAsync($"/api/polizas/{poliza.Id}")).LeerAsync<PolizaDetalleDto>();
            Assert.Equal(EstadoPoliza.Suspendida, tras30.Estado);

            // Se paga y vuelve a estar activa.
            agente = await api.ComoAsync(Ayudas.Agente);
            var pagado = await (await agente.PostAsync($"/api/recibos/{primerRecibo.Id}/pagar", null)).LeerAsync<ReciboDto>();
            Assert.Equal(EstadoRecibo.Pagado, pagado.Estado);
            var reactivada = await (await agente.GetAsync($"/api/polizas/{poliza.Id}")).LeerAsync<PolizaDetalleDto>();
            Assert.Equal(EstadoPoliza.Activa, reactivada.Estado);
            Assert.Equal(["Borrador", "Activa", "Suspendida", "Activa"], reactivada.Historial.Select(h => h.EstadoNuevo));
        }
        finally
        {
            api.Reloj.Reiniciar();
        }
    }

    [Fact]
    public async Task El_resumen_es_solo_para_administradores()
    {
        var agente = await api.ComoAsync(Ayudas.Agente);
        await (await agente.GetAsync("/api/informes/resumen")).ProblemaAsync(HttpStatusCode.Forbidden);

        var admin = await api.ComoAsync(Ayudas.Admin);
        (await admin.GetAsync("/api/informes/resumen")).EnsureSuccessStatusCode();
    }
}
