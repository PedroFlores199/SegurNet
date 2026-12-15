using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SegurNet.Api.Infraestructura;
using SegurNet.Application.Comun;
using SegurNet.Application.Polizas;

namespace SegurNet.Api.Controllers;

[ApiController]
[Route("api/polizas")]
public class PolizasController(ServicioPolizas servicio) : ControllerBase
{
    /// <summary>Pólizas que puede ver quien llama: todas (administrador), las de sus clientes (agente) o las suyas (cliente).</summary>
    [HttpGet]
    public Task<Pagina<PolizaResumenDto>> Listar([FromQuery] FiltroPolizas filtro, CancellationToken ct) =>
        servicio.ListarAsync(filtro, ct);

    /// <summary>Detalle con sus recibos y el historial de estados. Version es la que hay que mandar al editar.</summary>
    [HttpGet("{id:int}")]
    public Task<PolizaDetalleDto> Obtener(int id, CancellationToken ct) => servicio.ObtenerAsync(id, ct);

    /// <summary>Precio y desglose, sin guardar nada.</summary>
    [HttpPost("simular")]
    [Authorize(Policy = Politicas.Gestion)]
    public Task<SimulacionDto> Simular(SimularPolizaRequest request, CancellationToken ct) => servicio.SimularAsync(request, ct);

    /// <summary>Crea la póliza en borrador.</summary>
    [HttpPost]
    [Authorize(Policy = Politicas.Gestion)]
    [ProducesResponseType<PolizaDetalleDto>(StatusCodes.Status201Created)]
    public async Task<ActionResult<PolizaDetalleDto>> Crear(CrearPolizaRequest request, CancellationToken ct)
    {
        var poliza = await servicio.CrearAsync(request, ct);
        return CreatedAtAction(nameof(Obtener), new { id = poliza.Id }, poliza);
    }

    /// <summary>Modifica un borrador. Si otra persona lo ha cambiado desde que lo leíste, 409.</summary>
    [HttpPut("{id:int}")]
    [Authorize(Policy = Politicas.Gestion)]
    public Task<PolizaDetalleDto> Actualizar(int id, ActualizarPolizaRequest request, CancellationToken ct) =>
        servicio.ActualizarAsync(id, request, ct);

    /// <summary>Borrador → Activa: le da número y crea los recibos.</summary>
    [HttpPost("{id:int}/emitir")]
    [Authorize(Policy = Politicas.Gestion)]
    public Task<PolizaDetalleDto> Emitir(int id, CancellationToken ct) => servicio.EmitirAsync(id, ct);

    /// <summary>Activa → Anulada. Los recibos pendientes pasan a anulados.</summary>
    [HttpPost("{id:int}/anular")]
    [Authorize(Policy = Politicas.Gestion)]
    public Task<PolizaDetalleDto> Anular(int id, AnularPolizaRequest request, CancellationToken ct) =>
        servicio.AnularAsync(id, request, ct);

    /// <summary>Vencida → crea una póliza nueva enlazada, con el precio recalculado. Devuelve la nueva.</summary>
    [HttpPost("{id:int}/renovar")]
    [Authorize(Policy = Politicas.Gestion)]
    public Task<PolizaDetalleDto> Renovar(int id, CancellationToken ct) => servicio.RenovarAsync(id, ct);

    [HttpGet("{id:int}/pdf")]
    [Produces("application/pdf")]
    public async Task<IActionResult> Pdf(int id, CancellationToken ct)
    {
        var (nombre, contenido) = await servicio.GenerarPdfAsync(id, ct);
        return File(contenido, "application/pdf", nombre);
    }
}
