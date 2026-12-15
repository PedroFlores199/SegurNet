using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SegurNet.Api.Infraestructura;
using SegurNet.Application.Comun;
using SegurNet.Application.Informes;
using SegurNet.Application.Tareas;
using SegurNet.Application.Usuarios;

namespace SegurNet.Api.Controllers;

[ApiController]
[Route("api/informes")]
[Authorize(Policy = Politicas.SoloAdministrador)]
public class InformesController(ServicioInformes servicio) : ControllerBase
{
    /// <summary>Primas cobradas, siniestros por estado y siniestralidad (pagado ÷ primas) por producto y mes.</summary>
    [HttpGet("resumen")]
    public Task<ResumenDto> Resumen([FromQuery] int? anio, CancellationToken ct) => servicio.ResumenAsync(anio, ct);
}

[ApiController]
[Route("api/usuarios")]
public class UsuariosController(IServicioUsuarios servicio) : ControllerBase
{
    /// <summary>Usuarios, filtrando por rol si se indica (los agentes lo usan para elegir perito).</summary>
    [HttpGet]
    [Authorize(Policy = Politicas.Gestion)]
    public Task<IReadOnlyList<UsuarioDto>> Listar([FromQuery] string? rol, CancellationToken ct) => servicio.ListarAsync(rol, ct);

    /// <summary>Alta de un usuario con su rol. Si es Cliente, se une a su ficha con ClienteId.</summary>
    [HttpPost]
    [Authorize(Policy = Politicas.SoloAdministrador)]
    public async Task<ActionResult<UsuarioDto>> Crear(CrearUsuarioRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await servicio.CrearAsync(request, ct));
}

[ApiController]
[Route("api/tareas")]
[Authorize(Policy = Politicas.SoloAdministrador)]
public class TareasController(ProcesoNocturno proceso) : ControllerBase
{
    /// <summary>Lanza ahora el proceso de cada noche (impagos, suspensiones, vencimientos y avisos).</summary>
    [HttpPost("proceso-nocturno")]
    public Task<ResultadoProcesoNocturno> EjecutarProcesoNocturno(CancellationToken ct) => proceso.EjecutarAsync(ct);
}
