using Microsoft.EntityFrameworkCore;
using SegurNet.Application.Comun;
using SegurNet.Domain.Polizas;
using SegurNet.Domain.Productos;
using SegurNet.Domain.Siniestros;

namespace SegurNet.Application.Informes;

public record SiniestrosPorEstadoDto(EstadoSiniestro Estado, int Cantidad);

public record ResumenProductoDto(TipoProducto Producto, decimal Primas, decimal Pagado, decimal? Siniestralidad);

public record ResumenMesDto(int Mes, TipoProducto Producto, decimal Primas, decimal Pagado, decimal? Siniestralidad);

/// <summary>Siniestralidad = lo pagado en siniestros ÷ las primas cobradas (0,25 = 25 %).</summary>
public record ResumenDto(int Anio, decimal PrimasCobradas, decimal SiniestrosPagados, decimal? Siniestralidad, int PolizasActivas,
    int RecibosImpagados, int SiniestrosPendientesAprobacion, IReadOnlyList<SiniestrosPorEstadoDto> SiniestrosPorEstado,
    IReadOnlyList<ResumenProductoDto> PorProducto, IReadOnlyList<ResumenMesDto> PorMes);

public class ServicioInformes(IAppDbContext db, TimeProvider reloj)
{
    public async Task<ResumenDto> ResumenAsync(int? anio, CancellationToken ct = default)
    {
        var año = anio ?? reloj.Hoy().Year;

        // Las agrupaciones se hacen en SQL Server (GROUP BY); aquí solo llegan las sumas.
        var primas = await db.Recibos.AsNoTracking()
            .Where(r => r.Estado == EstadoRecibo.Pagado && r.FechaPago!.Value.Year == año)
            .GroupBy(r => new { r.Poliza.TipoProducto, r.FechaPago!.Value.Month })
            .Select(g => new { g.Key.TipoProducto, Mes = g.Key.Month, Total = g.Sum(r => r.Importe) })
            .ToListAsync(ct);

        var pagos = await db.Siniestros.AsNoTracking()
            .Where(s => s.Estado == EstadoSiniestro.Pagado && s.FechaPago!.Value.Year == año)
            .GroupBy(s => new { s.Poliza.TipoProducto, s.FechaPago!.Value.Month })
            .Select(g => new { g.Key.TipoProducto, Mes = g.Key.Month, Total = g.Sum(s => s.ImporteValorado ?? 0) })
            .ToListAsync(ct);

        var porEstado = await db.Siniestros.AsNoTracking()
            .Where(s => s.FechaApertura.Year == año)
            .GroupBy(s => s.Estado)
            .Select(g => new SiniestrosPorEstadoDto(g.Key, g.Count()))
            .ToListAsync(ct);

        var polizasActivas = await db.Polizas.CountAsync(p => p.Estado == EstadoPoliza.Activa, ct);
        var recibosImpagados = await db.Recibos.CountAsync(r => r.Estado == EstadoRecibo.Impagado, ct);
        var pendientesAprobacion = await db.Siniestros.CountAsync(s => s.PendienteAprobacion, ct);

        var meses = primas.Select(p => (p.TipoProducto, p.Mes))
            .Union(pagos.Select(p => (p.TipoProducto, p.Mes)))
            .OrderBy(k => k.Mes).ThenBy(k => k.TipoProducto)
            .Select(k =>
            {
                var cobrado = primas.Where(p => p.TipoProducto == k.TipoProducto && p.Mes == k.Mes).Sum(p => p.Total);
                var pagado = pagos.Where(p => p.TipoProducto == k.TipoProducto && p.Mes == k.Mes).Sum(p => p.Total);
                return new ResumenMesDto(k.Mes, k.TipoProducto, cobrado, pagado, Ratio(pagado, cobrado));
            })
            .ToList();

        var porProducto = Enum.GetValues<TipoProducto>()
            .Select(t =>
            {
                var cobrado = primas.Where(p => p.TipoProducto == t).Sum(p => p.Total);
                var pagado = pagos.Where(p => p.TipoProducto == t).Sum(p => p.Total);
                return new ResumenProductoDto(t, cobrado, pagado, Ratio(pagado, cobrado));
            })
            .ToList();

        var totalPrimas = primas.Sum(p => p.Total);
        var totalPagado = pagos.Sum(p => p.Total);

        var estados = Enum.GetValues<EstadoSiniestro>()
            .Select(e => new SiniestrosPorEstadoDto(e, porEstado.FirstOrDefault(x => x.Estado == e)?.Cantidad ?? 0))
            .ToList();

        return new ResumenDto(año, totalPrimas, totalPagado, Ratio(totalPagado, totalPrimas), polizasActivas, recibosImpagados,
            pendientesAprobacion, estados, porProducto, meses);
    }

    private static decimal? Ratio(decimal pagado, decimal primas) =>
        primas == 0 ? null : Math.Round(pagado / primas, 4, MidpointRounding.AwayFromZero);
}
