using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SegurNet.Web.Servicios;

/// <summary>Un error que devuelve la API (ProblemDetails), con el mensaje listo para enseñar.</summary>
public class ErrorApi(HttpStatusCode codigo, string mensaje, IReadOnlyDictionary<string, string[]> errores) : Exception(mensaje)
{
    public HttpStatusCode Codigo { get; } = codigo;
    public IReadOnlyDictionary<string, string[]> Errores { get; } = errores;
}

/// <summary>Cliente de la API de SegurNet. Pone el JWT del usuario en cada llamada.</summary>
public class ApiSegurNet(HttpClient http, ProveedorAutenticacion autenticacion)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public Task<T> GetAsync<T>(string url) => EnviarAsync<T>(new HttpRequestMessage(HttpMethod.Get, url));

    public Task<T> PostAsync<T>(string url, object? cuerpo = null) =>
        EnviarAsync<T>(new HttpRequestMessage(HttpMethod.Post, url) { Content = cuerpo is null ? null : JsonContent.Create(cuerpo, options: Json) });

    public Task<T> PutAsync<T>(string url, object cuerpo) =>
        EnviarAsync<T>(new HttpRequestMessage(HttpMethod.Put, url) { Content = JsonContent.Create(cuerpo, options: Json) });

    public async Task<byte[]> GetBytesAsync(string url)
    {
        using var respuesta = await http.SendAsync(ConToken(new HttpRequestMessage(HttpMethod.Get, url)));
        await ComprobarAsync(respuesta);
        return await respuesta.Content.ReadAsByteArrayAsync();
    }

    private async Task<T> EnviarAsync<T>(HttpRequestMessage peticion)
    {
        using var respuesta = await http.SendAsync(ConToken(peticion));
        await ComprobarAsync(respuesta);
        return (await respuesta.Content.ReadFromJsonAsync<T>(Json))!;
    }

    private HttpRequestMessage ConToken(HttpRequestMessage peticion)
    {
        if (autenticacion.Token is { } token)
            peticion.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return peticion;
    }

    private async Task ComprobarAsync(HttpResponseMessage respuesta)
    {
        if (respuesta.IsSuccessStatusCode) return;
        if (respuesta.StatusCode == HttpStatusCode.Unauthorized && autenticacion.Token is not null)
            await autenticacion.CerrarSesionAsync();

        var mensaje = respuesta.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "Tu sesión ha caducado. Vuelve a entrar.",
            HttpStatusCode.Forbidden => "No tienes permiso para esto.",
            HttpStatusCode.TooManyRequests => "Demasiados intentos. Espera un minuto.",
            _ => "Ha ocurrido un error. Inténtalo de nuevo."
        };
        var errores = new Dictionary<string, string[]>();
        try
        {
            var problema = await respuesta.Content.ReadFromJsonAsync<Problema>(Json);
            if (!string.IsNullOrWhiteSpace(problema?.Detail)) mensaje = problema.Detail;
            if (problema?.Errors is not null) errores = problema.Errors;
        }
        catch (JsonException) { }
        catch (NotSupportedException) { }

        throw new ErrorApi(respuesta.StatusCode, mensaje, errores);
    }

    private record Problema(string? Title, string? Detail, int? Status, Dictionary<string, string[]>? Errors);
}
