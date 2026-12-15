using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SegurNet.Api.Infraestructura;
using SegurNet.Application.Comun;
using SegurNet.Application.Polizas;
using SegurNet.Application.Recibos;

namespace SegurNet.Api.Controllers;

[ApiController]
[Route("api/recibos")]
public class RecibosController(ServicioRecibos servicio) : ControllerBase
{
    [HttpGet]
    public Task<Pagina<ReciboDto>> Listar([FromQuery] FiltroRecibos filtro, CancellationToken ct) =>
        servicio.ListarAsync(filtro, ct);

    /// <summary>Pago simulado. Si la póliza estaba suspendida y ya no debe nada, vuelve a Activa.</summary>
    [HttpPost("{id:int}/pagar")]
    [Authorize(Policy = Politicas.PagarRecibos)]
    public Task<ReciboDto> Pagar(int id, CancellationToken ct) => servicio.PagarAsync(id, ct);
}
