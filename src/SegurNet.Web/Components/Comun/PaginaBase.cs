using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using SegurNet.Web.Servicios;

namespace SegurNet.Web.Components.Comun;

/// <summary>Lo que comparten todas las páginas: la API, la sesión y cómo enseñar errores y avisos.</summary>
public abstract class PaginaBase : ComponentBase
{
    [Inject] protected ApiSegurNet Api { get; set; } = null!;
    [Inject] protected ProveedorAutenticacion Sesion { get; set; } = null!;
    [Inject] protected NavigationManager Nav { get; set; } = null!;
    [Inject] protected IJSRuntime JS { get; set; } = null!;

    protected string? Error { get; set; }
    protected IReadOnlyDictionary<string, string[]> ErroresCampos { get; set; } = new Dictionary<string, string[]>();
    protected string? Aviso { get; set; }
    protected bool Ocupado { get; set; }

    /// <summary>Ejecuta una llamada a la API y, si falla, deja el mensaje en Error para enseñarlo.</summary>
    protected async Task<bool> IntentarAsync(Func<Task> accion, string? avisoSiSaleBien = null)
    {
        Error = null;
        Aviso = null;
        ErroresCampos = new Dictionary<string, string[]>();
        Ocupado = true;
        try
        {
            await accion();
            Aviso = avisoSiSaleBien;
            return true;
        }
        catch (ErrorApi ex)
        {
            Error = ex.Message;
            ErroresCampos = ex.Errores;
            if (ex.Codigo == System.Net.HttpStatusCode.Unauthorized) Nav.NavigateTo("/login");
            return false;
        }
        catch (HttpRequestException)
        {
            Error = "No se puede conectar con la API. ¿Está arrancada?";
            return false;
        }
        finally
        {
            Ocupado = false;
        }
    }

    protected string? ErrorDe(string campo) =>
        ErroresCampos.FirstOrDefault(e => e.Key.EndsWith(campo, StringComparison.OrdinalIgnoreCase)).Value?.FirstOrDefault();

    protected async Task DescargarAsync(string nombre, byte[] contenido, string tipo) =>
        await JS.InvokeVoidAsync("descargarFichero", nombre, Convert.ToBase64String(contenido), tipo);
}
