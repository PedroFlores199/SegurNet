using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SegurNet.Api.Infraestructura;
using SegurNet.Application.Comun;
using SegurNet.Application.Siniestros;

namespace SegurNet.Api.Controllers;

[ApiController]
[Route("api/siniestros")]
public class SiniestrosController(ServicioSiniestros servicio) : ControllerBase
{
    /// <summary>Un perito solo ve los que tiene asignados; un cliente, los suyos.</summary>
    [HttpGet]
    public Task<Pagina<SiniestroResumenDto>> Listar([FromQuery] FiltroSiniestros filtro, CancellationToken ct) =>
        servicio.ListarAsync(filtro, ct);

    [HttpGet("{id:int}")]
    public Task<SiniestroDetalleDto> Obtener(int id, CancellationToken ct) => servicio.ObtenerAsync(id, ct);

    /// <summary>Abre un parte: la póliza tiene que haber estado activa el día del suceso y no pueden haber pasado más de 30 días.</summary>
    [HttpPost]
    [Authorize(Policy = Politicas.AbrirSiniestros)]
    [ProducesResponseType<SiniestroDetalleDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<SiniestroDetalleDto>> Abrir(AbrirSiniestroRequest request, CancellationToken ct)
    {
        var siniestro = await servicio.AbrirAsync(request, ct);
        return CreatedAtAction(nameof(Obtener), new { id = siniestro.Id }, siniestro);
    }

    [HttpPost("{id:int}/asignar")]
    [Authorize(Policy = Politicas.Gestion)]
    public Task<SiniestroDetalleDto> Asignar(int id, AsignarPeritoRequest request, CancellationToken ct) =>
        servicio.AsignarPeritoAsync(id, request, ct);

    /// <summary>El perito pone el importe. Si pasa de 3.000 €, queda pendiente de que lo apruebe un administrador.</summary>
    [HttpPost("{id:int}/valorar")]
    [Authorize(Policy = Politicas.Peritaje)]
    public Task<SiniestroDetalleDto> Valorar(int id, ValorarSiniestroRequest request, CancellationToken ct) =>
        servicio.ValorarAsync(id, request, ct);

    [HttpPost("{id:int}/aprobar")]
    [Authorize(Policy = Politicas.SoloAdministrador)]
    public Task<SiniestroDetalleDto> Aprobar(int id, CancellationToken ct) => servicio.AprobarAsync(id, ct);

    [HttpPost("{id:int}/rechazar")]
    [Authorize(Policy = Politicas.Peritaje)]
    public Task<SiniestroDetalleDto> Rechazar(int id, RechazarSiniestroRequest request, CancellationToken ct) =>
        servicio.RechazarAsync(id, request, ct);

    [HttpPost("{id:int}/pagar")]
    [Authorize(Policy = Politicas.Gestion)]
    public Task<SiniestroDetalleDto> Pagar(int id, CancellationToken ct) => servicio.PagarAsync(id, ct);
}
