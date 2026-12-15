using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SegurNet.Application.Comun;
using SegurNet.Application.Usuarios;

namespace SegurNet.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController(IServicioUsuarios usuarios, IValidator<LoginRequest> validador, IUsuarioActual usuarioActual) : ControllerBase
{
    /// <summary>Devuelve el JWT para usar en el resto de llamadas (cabecera Authorization: Bearer …).</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    [ProducesResponseType<RespuestaLogin>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<RespuestaLogin>> Login(LoginRequest request, CancellationToken ct)
    {
        await validador.ValidateAndThrowAsync(request, ct);
        var respuesta = await usuarios.IniciarSesionAsync(request.Email, request.Contrasena, ct);
        if (respuesta is null)
            return Problem(statusCode: StatusCodes.Status401Unauthorized, title: "No se ha podido iniciar sesión.",
                detail: "El correo o la contraseña no son correctos.");
        return respuesta;
    }

    /// <summary>Quién soy según el token.</summary>
    [HttpGet("yo")]
    public async Task<ActionResult<UsuarioDto>> Yo(CancellationToken ct) =>
        await usuarios.ObtenerAsync(usuarioActual.Id, ct) is { } usuario ? usuario : Unauthorized();
}
