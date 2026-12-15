using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SegurNet.Api.Infraestructura;
using SegurNet.Application.Clientes;
using SegurNet.Application.Comun;

namespace SegurNet.Api.Controllers;

[ApiController]
[Route("api/clientes")]
public class ClientesController(ServicioClientes servicio) : ControllerBase
{
    /// <summary>Listado con paginación, filtros por nombre y DNI, y orden (nombre, -nombre, dni, reciente).</summary>
    [HttpGet]
    [Authorize(Policy = Politicas.Gestion)]
    public Task<Pagina<ClienteResumenDto>> Listar([FromQuery] FiltroClientes filtro, CancellationToken ct) =>
        servicio.ListarAsync(filtro, ct);

    /// <summary>Ficha de un cliente. Un cliente solo puede ver la suya (si pide otra, 403).</summary>
    [HttpGet("{id:int}")]
    public Task<ClienteDto> Obtener(int id, CancellationToken ct) => servicio.ObtenerAsync(id, ct);

    [HttpPost]
    [Authorize(Policy = Politicas.Gestion)]
    [ProducesResponseType<ClienteDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ClienteDto>> Crear(GuardarClienteRequest request, CancellationToken ct)
    {
        var cliente = await servicio.CrearAsync(request, ct);
        return CreatedAtAction(nameof(Obtener), new { id = cliente.Id }, cliente);
    }

    [HttpPut("{id:int}")]
    [Authorize(Policy = Politicas.Gestion)]
    public Task<ClienteDto> Actualizar(int id, GuardarClienteRequest request, CancellationToken ct) =>
        servicio.ActualizarAsync(id, request, ct);
}
