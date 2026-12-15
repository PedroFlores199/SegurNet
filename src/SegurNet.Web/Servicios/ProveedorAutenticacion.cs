using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Server.ProtectedBrowserStorage;
using SegurNet.Application.Comun;
using SegurNet.Application.Usuarios;

namespace SegurNet.Web.Servicios;

/// <summary>
/// Guarda la sesión del usuario (el JWT que devuelve la API y sus datos) mientras dura la conexión de Blazor,
/// y una copia cifrada en el sessionStorage del navegador para no perderla al recargar la página.
/// A partir de ella le dice a Blazor quién es el usuario y qué roles tiene (para AuthorizeView y el menú).
/// </summary>
public class ProveedorAutenticacion(ProtectedSessionStorage almacen) : AuthenticationStateProvider
{
    private const string Clave = "sesion";
    private static readonly AuthenticationState Anonimo = new(new ClaimsPrincipal(new ClaimsIdentity()));

    private RespuestaLogin? _sesion;
    private Task<AuthenticationState>? _estado;

    public RespuestaLogin? Sesion => _sesion is not null && _sesion.Caduca > DateTime.UtcNow ? _sesion : null;
    public string? Token => Sesion?.Token;
    public bool EnRol(string rol) => Sesion?.Roles.Contains(rol) == true;
    public bool EsGestion => EnRol(Roles.Administrador) || EnRol(Roles.Agente);

    /// <summary>La primera vez lee la sesión guardada en el navegador; las demás devuelve la que ya tiene.</summary>
    public override Task<AuthenticationState> GetAuthenticationStateAsync() => _estado ??= CargarAsync();

    /// <summary>Espera a que la sesión esté leída (al recargar la página tarda un momento).</summary>
    public async Task<bool> TieneAlgunRolAsync(params string[] roles)
    {
        await GetAuthenticationStateAsync();
        return roles.Length == 0 ? Sesion is not null : roles.Any(EnRol);
    }

    private async Task<AuthenticationState> CargarAsync()
    {
        try
        {
            var guardada = await almacen.GetAsync<RespuestaLogin>(Clave);
            if (guardada.Success) _sesion = guardada.Value;
        }
        catch (Exception)
        {
            // La copia no se puede leer (por ejemplo, porque cambió la clave de cifrado): se empieza sin sesión.
        }
        return Construir();
    }

    public async Task IniciarSesionAsync(RespuestaLogin sesion)
    {
        _sesion = sesion;
        await almacen.SetAsync(Clave, sesion);
        _estado = Task.FromResult(Construir());
        NotifyAuthenticationStateChanged(_estado);
    }

    public async Task CerrarSesionAsync()
    {
        _sesion = null;
        try { await almacen.DeleteAsync(Clave); } catch (Exception) { }
        _estado = Task.FromResult(Anonimo);
        NotifyAuthenticationStateChanged(_estado);
    }

    private AuthenticationState Construir()
    {
        if (Sesion is not { } s) return Anonimo;
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, s.Id), new(ClaimTypes.Name, s.Nombre), new(ClaimTypes.Email, s.Email) };
        claims.AddRange(s.Roles.Select(r => new Claim(ClaimTypes.Role, r)));
        return new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(claims, "jwt")));
    }
}
