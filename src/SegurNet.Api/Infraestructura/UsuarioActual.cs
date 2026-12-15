using SegurNet.Application.Comun;
using SegurNet.Infrastructure.Identidad;

namespace SegurNet.Api.Infraestructura;

/// <summary>Lee del JWT ya validado quién hace la petición.</summary>
public class UsuarioActual(IHttpContextAccessor accesor) : IUsuarioActual
{
    private System.Security.Claims.ClaimsPrincipal Usuario =>
        accesor.HttpContext?.User ?? throw new InvalidOperationException("No hay una petición en curso.");

    public string Id => Usuario.FindFirst(ClaimsSegurNet.Id)?.Value ?? "";
    public string Nombre => Usuario.FindFirst(ClaimsSegurNet.Nombre)?.Value ?? "";
    public bool EnRol(string rol) => Usuario.IsInRole(rol);
}

public static class Politicas
{
    public const string Gestion = nameof(Gestion);
    public const string Peritaje = nameof(Peritaje);
    public const string SoloAdministrador = nameof(SoloAdministrador);
    public const string AbrirSiniestros = nameof(AbrirSiniestros);
    public const string PagarRecibos = nameof(PagarRecibos);
}
