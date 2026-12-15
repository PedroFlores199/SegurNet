using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SegurNet.Application.Clientes;
using SegurNet.Application.Polizas;
using SegurNet.Application.Usuarios;
using SegurNet.Domain.Polizas;

namespace SegurNet.Api.Tests;

public static class Ayudas
{
    public const string Admin = "admin@segurnet.dev";
    public const string Agente = "agente@segurnet.dev";
    public const string Agente2 = "agente2@segurnet.dev";
    public const string Perito = "perito@segurnet.dev";
    public const string Perito2 = "perito2@segurnet.dev";

    private static int _contador = 10_000_000;

    /// <summary>Un DNI válido y distinto en cada llamada.</summary>
    public static string DniNuevo()
    {
        var numero = Interlocked.Increment(ref _contador);
        return $"{numero:D8}{"TRWAGMYFPDXBNJZSQVHLCKE"[numero % 23]}";
    }

    public static string MatriculaNueva()
    {
        const string letras = "BCDFGHJKLMNPRSTVWXYZ";
        var n = Interlocked.Increment(ref _contador);
        return $"{n % 10000:D4}{letras[n / 7 % 20]}{letras[n / 13 % 20]}{letras[n % 20]}";
    }

    public static GuardarClienteRequest Cliente(string? dni = null) => new("Ana", "Prueba Pérez", dni ?? DniNuevo(),
        new DateOnly(1985, 5, 20), $"ana{Guid.NewGuid():N}@ejemplo.es", "612345678", "Calle Mayor 1, Madrid", "28013");

    public static async Task<T> LeerAsync<T>(this HttpResponseMessage respuesta, HttpStatusCode esperado = HttpStatusCode.OK)
    {
        var cuerpo = await respuesta.Content.ReadAsStringAsync();
        Assert.True(respuesta.StatusCode == esperado, $"Se esperaba {(int)esperado} y llegó {(int)respuesta.StatusCode}: {cuerpo}");
        return JsonSerializer.Deserialize<T>(cuerpo, FabricaApi.Json)!;
    }

    public static async Task<JsonElement> ProblemaAsync(this HttpResponseMessage respuesta, HttpStatusCode esperado)
    {
        var cuerpo = await respuesta.Content.ReadAsStringAsync();
        Assert.True(respuesta.StatusCode == esperado, $"Se esperaba {(int)esperado} y llegó {(int)respuesta.StatusCode}: {cuerpo}");
        Assert.StartsWith("application/problem+json", respuesta.Content.Headers.ContentType?.ToString());
        return JsonDocument.Parse(cuerpo).RootElement;
    }

    public static async Task<ClienteDto> CrearClienteAsync(this HttpClient http) =>
        await (await http.PostAsJsonAsync("/api/clientes", Cliente(), FabricaApi.Json)).LeerAsync<ClienteDto>(HttpStatusCode.Created);

    /// <summary>Póliza de hogar (producto 1) en borrador para un cliente nuevo.</summary>
    public static async Task<PolizaDetalleDto> CrearBorradorAsync(this HttpClient http, DateOnly inicio, int? clienteId = null,
        FormaPago pago = FormaPago.Trimestral)
    {
        var id = clienteId ?? (await http.CrearClienteAsync()).Id;
        var request = new CrearPolizaRequest(id, 1, inicio, pago, new DatosVivienda("Calle Mayor 1", 90, 1995, 20000m), null);
        return await (await http.PostAsJsonAsync("/api/polizas", request, FabricaApi.Json)).LeerAsync<PolizaDetalleDto>(HttpStatusCode.Created);
    }

    public static async Task<PolizaDetalleDto> CrearPolizaActivaAsync(this HttpClient http, DateOnly inicio, int? clienteId = null,
        FormaPago pago = FormaPago.Trimestral)
    {
        var borrador = await http.CrearBorradorAsync(inicio, clienteId, pago);
        return await (await http.PostAsync($"/api/polizas/{borrador.Id}/emitir", null)).LeerAsync<PolizaDetalleDto>();
    }

    public static async Task<UsuarioDto> CrearUsuarioClienteAsync(this HttpClient admin, int clienteId, string email) =>
        await (await admin.PostAsJsonAsync("/api/usuarios", new CrearUsuarioRequest("Cliente de prueba", email, FabricaApi.Contrasena, "Cliente", clienteId), FabricaApi.Json))
            .LeerAsync<UsuarioDto>(HttpStatusCode.Created);
}
