using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using SegurNet.Application.Comun;
using SegurNet.Domain.Productos;

namespace SegurNet.Application.Productos;

public record ProductoDto(int Id, TipoProducto Tipo, string Nombre, decimal PrimaBase, bool Activo)
{
    public static ProductoDto Desde(Producto p) => new(p.Id, p.Tipo, p.Nombre, p.PrimaBase, p.Activo);
}

public record GuardarProductoRequest(TipoProducto Tipo, string Nombre, decimal PrimaBase, bool Activo = true);

public class GuardarProductoRequestValidator : AbstractValidator<GuardarProductoRequest>
{
    public GuardarProductoRequestValidator()
    {
        RuleFor(x => x.Tipo).IsInEnum();
        RuleFor(x => x.Nombre).NotEmpty().MaximumLength(100);
        RuleFor(x => x.PrimaBase).GreaterThan(0).WithMessage("La prima base tiene que ser mayor que cero.")
            .PrecisionScale(10, 2, true).WithMessage("La prima base admite como mucho 2 decimales.");
    }
}

/// <summary>
/// Productos y tarifas. Casi nunca cambian y se leen en cada simulación, así que se guardan en
/// memoria (IMemoryCache) y se borran de la caché cuando el administrador los modifica.
/// </summary>
public class ServicioProductos(IAppDbContext db, IMemoryCache cache, IValidator<GuardarProductoRequest> validador)
{
    private const string ClaveCache = "productos";

    public async Task<IReadOnlyList<ProductoDto>> ListarAsync(CancellationToken ct = default) =>
        (await cache.GetOrCreateAsync(ClaveCache, async entrada =>
        {
            entrada.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(30);
            return await db.Productos.AsNoTracking()
                .OrderBy(p => p.Tipo).ThenBy(p => p.Nombre)
                .Select(p => new ProductoDto(p.Id, p.Tipo, p.Nombre, p.PrimaBase, p.Activo))
                .ToListAsync(ct);
        }))!;

    public async Task<ProductoDto> CrearAsync(GuardarProductoRequest request, CancellationToken ct = default)
    {
        await validador.ValidateAndThrowAsync(request, ct);
        var producto = new Producto(request.Tipo, request.Nombre, request.PrimaBase);
        if (!request.Activo) producto.Actualizar(request.Nombre, request.PrimaBase, false);
        db.Productos.Add(producto);
        await db.SaveChangesAsync(ct);
        cache.Remove(ClaveCache);
        return ProductoDto.Desde(producto);
    }

    public async Task<ProductoDto> ActualizarAsync(int id, GuardarProductoRequest request, CancellationToken ct = default)
    {
        await validador.ValidateAndThrowAsync(request, ct);
        var producto = await db.Productos.FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new NoEncontradoException($"No existe el producto {id}.");
        if (producto.Tipo != request.Tipo)
            throw ErrorDeDatos.En("Tipo", "No se puede cambiar el tipo de un producto que ya existe.");

        producto.Actualizar(request.Nombre, request.PrimaBase, request.Activo);
        await db.SaveChangesAsync(ct);
        cache.Remove(ClaveCache);
        return ProductoDto.Desde(producto);
    }
}
