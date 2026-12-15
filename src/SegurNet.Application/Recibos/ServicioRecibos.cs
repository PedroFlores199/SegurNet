using Microsoft.EntityFrameworkCore;
using SegurNet.Application.Comun;
using SegurNet.Application.Polizas;
using SegurNet.Domain.Polizas;

namespace SegurNet.Application.Recibos;

public record FiltroRecibos(int? PolizaId = null, EstadoRecibo? Estado = null, int? Anio = null, int? Mes = null, int Pagina = 1, int TamanoPagina = 20);

public class ServicioRecibos(IAppDbContext db, IUsuarioActual usuario, TimeProvider reloj)
{
    public async Task<Pagina<ReciboDto>> ListarAsync(FiltroRecibos filtro, CancellationToken ct = default)
    {
        var tamano = Math.Clamp(filtro.TamanoPagina, 1, 500);
        var numero = Math.Max(filtro.Pagina, 1);

        var consulta = db.Recibos.AsNoTracking().Visibles(usuario);
        if (filtro.PolizaId is { } polizaId) consulta = consulta.Where(r => r.PolizaId == polizaId);
        if (filtro.Estado is { } estado) consulta = consulta.Where(r => r.Estado == estado);
        if (filtro.Anio is { } anio) consulta = consulta.Where(r => r.FechaVencimiento.Year == anio);
        if (filtro.Mes is { } mes) consulta = consulta.Where(r => r.FechaVencimiento.Month == mes);

        var total = await consulta.CountAsync(ct);
        var elementos = await consulta
            .OrderByDescending(r => r.FechaVencimiento).ThenBy(r => r.Numero)
            .Skip((numero - 1) * tamano)
            .Take(tamano)
            .Select(r => new ReciboDto(r.Id, r.PolizaId, r.Poliza.Numero, r.Poliza.Cliente.Nombre + " " + r.Poliza.Cliente.Apellidos,
                r.Numero, r.FechaEmision, r.FechaVencimiento, r.Importe, r.Estado, r.FechaPago))
            .ToListAsync(ct);

        return new Pagina<ReciboDto>(elementos, numero, tamano, total);
    }

    /// <summary>Pago simulado. Si la póliza estaba suspendida y ya no debe nada, vuelve a estar activa.</summary>
    public async Task<ReciboDto> PagarAsync(int id, CancellationToken ct = default)
    {
        var polizaId = await db.Recibos.Where(r => r.Id == id).Select(r => (int?)r.PolizaId).FirstOrDefaultAsync(ct)
            ?? throw new NoEncontradoException($"No existe el recibo {id}.");

        var poliza = await db.Polizas
            .Include(p => p.Cliente)
            .Include(p => p.Recibos)
            .FirstAsync(p => p.Id == polizaId, ct);
        Acceso.ComprobarCliente(poliza.Cliente, usuario);

        var recibo = poliza.PagarRecibo(id, reloj.Hoy(), reloj.Ahora(), usuario.Nombre);
        await db.SaveChangesAsync(ct);

        return new ReciboDto(recibo.Id, poliza.Id, poliza.Numero, poliza.Cliente.NombreCompleto, recibo.Numero,
            recibo.FechaEmision, recibo.FechaVencimiento, recibo.Importe, recibo.Estado, recibo.FechaPago);
    }
}
