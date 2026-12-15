using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SegurNet.Application.Comun;
using SegurNet.Application.Polizas;
using SegurNet.Domain.Siniestros;

namespace SegurNet.Application.Siniestros;

public record AbrirSiniestroRequest(int PolizaId, DateOnly FechaSuceso, string Descripcion, decimal ImporteReclamado);
public record AsignarPeritoRequest(string PeritoId);
public record ValorarSiniestroRequest(decimal Importe);
public record RechazarSiniestroRequest(string Motivo);
public record FiltroSiniestros(EstadoSiniestro? Estado = null, bool? PendienteAprobacion = null, int? PolizaId = null, int Pagina = 1, int TamanoPagina = 20);

public record SiniestroResumenDto(int Id, string Numero, int PolizaId, string? NumeroPoliza, string Cliente, DateOnly FechaSuceso,
    DateOnly FechaApertura, decimal ImporteReclamado, decimal? ImporteValorado, string? Perito, EstadoSiniestro Estado, bool PendienteAprobacion);

public record SiniestroDetalleDto(int Id, string Numero, int PolizaId, string? NumeroPoliza, string Producto, string Cliente,
    decimal ValorAsegurado, DateOnly FechaSuceso, DateOnly FechaApertura, string Descripcion, decimal ImporteReclamado,
    decimal? ImporteValorado, string? PeritoId, string? Perito, EstadoSiniestro Estado, bool PendienteAprobacion,
    DateOnly? FechaPago, IReadOnlyList<CambioEstadoDto> Historial);

public class AbrirSiniestroRequestValidator : AbstractValidator<AbrirSiniestroRequest>
{
    public AbrirSiniestroRequestValidator()
    {
        RuleFor(x => x.PolizaId).GreaterThan(0).WithMessage("Elige la póliza.");
        RuleFor(x => x.Descripcion).NotEmpty().WithMessage("Cuenta qué ha pasado.").MaximumLength(2000);
        RuleFor(x => x.ImporteReclamado).GreaterThan(0).WithMessage("El importe reclamado tiene que ser mayor que cero.")
            .PrecisionScale(12, 2, true).WithMessage("El importe admite como mucho 2 decimales.");
    }
}

public class ValorarSiniestroRequestValidator : AbstractValidator<ValorarSiniestroRequest>
{
    public ValorarSiniestroRequestValidator()
    {
        RuleFor(x => x.Importe).GreaterThan(0).WithMessage("El importe valorado tiene que ser mayor que cero.")
            .PrecisionScale(12, 2, true).WithMessage("El importe admite como mucho 2 decimales.");
    }
}

public class RechazarSiniestroRequestValidator : AbstractValidator<RechazarSiniestroRequest>
{
    public RechazarSiniestroRequestValidator()
    {
        RuleFor(x => x.Motivo).NotEmpty().WithMessage("Indica por qué se rechaza.").MaximumLength(500);
    }
}

public class ServicioSiniestros(
    IAppDbContext db,
    IUsuarioActual usuario,
    INumerador numerador,
    IServicioUsuarios usuarios,
    TimeProvider reloj,
    IValidator<AbrirSiniestroRequest> validadorAbrir,
    IValidator<ValorarSiniestroRequest> validadorValorar,
    IValidator<RechazarSiniestroRequest> validadorRechazar)
{
    public async Task<Pagina<SiniestroResumenDto>> ListarAsync(FiltroSiniestros filtro, CancellationToken ct = default)
    {
        var tamano = Math.Clamp(filtro.TamanoPagina, 1, 100);
        var numero = Math.Max(filtro.Pagina, 1);

        var consulta = db.Siniestros.AsNoTracking().Visibles(usuario);
        if (filtro.Estado is { } estado) consulta = consulta.Where(s => s.Estado == estado);
        if (filtro.PendienteAprobacion is { } pendiente) consulta = consulta.Where(s => s.PendienteAprobacion == pendiente);
        if (filtro.PolizaId is { } polizaId) consulta = consulta.Where(s => s.PolizaId == polizaId);

        var total = await consulta.CountAsync(ct);
        var elementos = await consulta
            .OrderByDescending(s => s.Id)
            .Skip((numero - 1) * tamano)
            .Take(tamano)
            .Select(s => new SiniestroResumenDto(s.Id, s.Numero, s.PolizaId, s.Poliza.Numero,
                s.Poliza.Cliente.Nombre + " " + s.Poliza.Cliente.Apellidos, s.FechaSuceso, s.FechaApertura,
                s.ImporteReclamado, s.ImporteValorado, s.PeritoNombre, s.Estado, s.PendienteAprobacion))
            .ToListAsync(ct);

        return new Pagina<SiniestroResumenDto>(elementos, numero, tamano, total);
    }

    public async Task<SiniestroDetalleDto> ObtenerAsync(int id, CancellationToken ct = default)
    {
        var siniestro = await db.Siniestros.AsNoTracking()
            .Include(s => s.Poliza).ThenInclude(p => p.Cliente)
            .Include(s => s.Poliza).ThenInclude(p => p.Producto)
            .Include(s => s.Historial)
            .AsSplitQuery()
            .FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new NoEncontradoException($"No existe el siniestro {id}.");
        Acceso.ComprobarSiniestro(siniestro, siniestro.Poliza.Cliente, usuario);

        var p = siniestro.Poliza;
        return new SiniestroDetalleDto(siniestro.Id, siniestro.Numero, p.Id, p.Numero, p.Producto.Nombre, p.Cliente.NombreCompleto,
            p.ValorAsegurado, siniestro.FechaSuceso, siniestro.FechaApertura, siniestro.Descripcion, siniestro.ImporteReclamado,
            siniestro.ImporteValorado, siniestro.PeritoId, siniestro.PeritoNombre, siniestro.Estado, siniestro.PendienteAprobacion,
            siniestro.FechaPago, siniestro.Historial.OrderBy(h => h.Fecha).ThenBy(h => h.Id).Select(CambioEstadoDto.Desde).ToList());
    }

    /// <summary>
    /// Abre un parte. Primero se comprueban las reglas (póliza activa ese día, 30 días como mucho)
    /// y solo después se pide el número SIN-año-nnnnnn, dentro de la transacción.
    /// </summary>
    public async Task<SiniestroDetalleDto> AbrirAsync(AbrirSiniestroRequest request, CancellationToken ct = default)
    {
        await validadorAbrir.ValidateAndThrowAsync(request, ct);

        var poliza = await db.Polizas
            .Include(p => p.Cliente)
            .Include(p => p.Historial)
            .FirstOrDefaultAsync(p => p.Id == request.PolizaId, ct)
            ?? throw ErrorDeDatos.En(nameof(request.PolizaId), $"No existe la póliza {request.PolizaId}.");
        Acceso.ComprobarCliente(poliza.Cliente, usuario);

        var hoy = reloj.Hoy();
        Siniestro.ComprobarApertura(poliza, request.FechaSuceso, hoy);

        var siniestro = await db.EnTransaccionAsync(async () =>
        {
            var serie = $"SIN-{hoy.Year}";
            var siguiente = await numerador.SiguienteAsync(serie, ct);
            var nuevo = Siniestro.Abrir(poliza, $"{serie}-{siguiente:D6}", request.FechaSuceso, hoy, request.Descripcion,
                request.ImporteReclamado, reloj.Ahora(), usuario.Nombre);
            db.Siniestros.Add(nuevo);
            await db.SaveChangesAsync(ct);
            return nuevo;
        }, ct);

        return await ObtenerAsync(siniestro.Id, ct);
    }

    public async Task<SiniestroDetalleDto> AsignarPeritoAsync(int id, AsignarPeritoRequest request, CancellationToken ct = default)
    {
        var perito = await usuarios.ObtenerAsync(request.PeritoId, ct);
        if (perito is null || !perito.Roles.Contains(Roles.Perito))
            throw ErrorDeDatos.En(nameof(request.PeritoId), "El perito indicado no existe.");

        var siniestro = await CargarAsync(id, ct);
        siniestro.AsignarPerito(perito.Id, perito.Nombre, reloj.Ahora(), usuario.Nombre);
        await db.SaveChangesAsync(ct);
        return await ObtenerAsync(id, ct);
    }

    public async Task<SiniestroDetalleDto> ValorarAsync(int id, ValorarSiniestroRequest request, CancellationToken ct = default)
    {
        await validadorValorar.ValidateAndThrowAsync(request, ct);
        var siniestro = await CargarAsync(id, ct);
        siniestro.Valorar(request.Importe, siniestro.Poliza.ValorAsegurado, usuario.EnRol(Roles.Administrador),
            reloj.Ahora(), usuario.Nombre);
        await db.SaveChangesAsync(ct);
        return await ObtenerAsync(id, ct);
    }

    public async Task<SiniestroDetalleDto> AprobarAsync(int id, CancellationToken ct = default)
    {
        var siniestro = await CargarAsync(id, ct);
        siniestro.AprobarValoracion(reloj.Ahora(), usuario.Nombre);
        await db.SaveChangesAsync(ct);
        return await ObtenerAsync(id, ct);
    }

    public async Task<SiniestroDetalleDto> RechazarAsync(int id, RechazarSiniestroRequest request, CancellationToken ct = default)
    {
        await validadorRechazar.ValidateAndThrowAsync(request, ct);
        var siniestro = await CargarAsync(id, ct);
        siniestro.Rechazar(request.Motivo.Trim(), reloj.Ahora(), usuario.Nombre);
        await db.SaveChangesAsync(ct);
        return await ObtenerAsync(id, ct);
    }

    public async Task<SiniestroDetalleDto> PagarAsync(int id, CancellationToken ct = default)
    {
        var siniestro = await CargarAsync(id, ct);
        siniestro.Pagar(reloj.Hoy(), reloj.Ahora(), usuario.Nombre);
        await db.SaveChangesAsync(ct);
        return await ObtenerAsync(id, ct);
    }

    private async Task<Siniestro> CargarAsync(int id, CancellationToken ct)
    {
        var siniestro = await db.Siniestros
            .Include(s => s.Poliza).ThenInclude(p => p.Cliente)
            .FirstOrDefaultAsync(s => s.Id == id, ct)
            ?? throw new NoEncontradoException($"No existe el siniestro {id}.");
        Acceso.ComprobarSiniestro(siniestro, siniestro.Poliza.Cliente, usuario);
        return siniestro;
    }
}
