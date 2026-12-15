using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SegurNet.Api.Infraestructura;
using SegurNet.Application.Productos;

namespace SegurNet.Api.Controllers;

[ApiController]
[Route("api/productos")]
public class ProductosController(ServicioProductos servicio) : ControllerBase
{
    [HttpGet]
    public Task<IReadOnlyList<ProductoDto>> Listar(CancellationToken ct) => servicio.ListarAsync(ct);

    [HttpPost]
    [Authorize(Policy = Politicas.SoloAdministrador)]
    public async Task<ActionResult<ProductoDto>> Crear(GuardarProductoRequest request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, await servicio.CrearAsync(request, ct));

    /// <summary>Cambiar nombre, prima base (la tarifa) o darlo de baja.</summary>
    [HttpPut("{id:int}")]
    [Authorize(Policy = Politicas.SoloAdministrador)]
    public Task<ProductoDto> Actualizar(int id, GuardarProductoRequest request, CancellationToken ct) =>
        servicio.ActualizarAsync(id, request, ct);
}
