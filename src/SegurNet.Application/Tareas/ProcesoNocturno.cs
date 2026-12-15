using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SegurNet.Application.Comun;
using SegurNet.Domain.Polizas;

namespace SegurNet.Application.Tareas;

public record ResultadoProcesoNocturno(DateOnly Fecha, int PolizasRevisadasPorImpagos, int RecibosImpagados, int PolizasSuspendidas,
    int PolizasVencidas, int AvisosEnviados);

/// <summary>
/// Lo que se hace cada noche. Está aquí (y no dentro del BackgroundService) para poder probarlo
/// con una fecha cualquiera, sin esperar a que sea de noche.
/// Cada paso guarda por su cuenta: si uno falla, lo ya hecho se queda hecho y la noche siguiente
/// se vuelve a intentar lo que falte (todos los pasos se pueden repetir sin hacer nada dos veces).
/// </summary>
public class ProcesoNocturno(IAppDbContext db, IEnviadorCorreo correo, TimeProvider reloj, ILogger<ProcesoNocturno> logger)
{
    public async Task<ResultadoProcesoNocturno> EjecutarAsync(CancellationToken ct = default)
    {
        var hoy = reloj.Hoy();
        var ahora = reloj.Ahora();

        // 1. Recibos con 15 días vencidos → Impagado; con 30 → la póliza se suspende.
        var limiteImpagado = hoy.AddDays(-Recibo.DiasHastaImpagado);
        var limiteSuspension = hoy.AddDays(-Poliza.DiasHastaSuspension);
        var conImpagos = await db.Polizas
            .Include(p => p.Recibos)
            .Where(p => p.Estado == EstadoPoliza.Activa || p.Estado == EstadoPoliza.Suspendida)
            .Where(p => p.Recibos.Any(r =>
                (r.Estado == EstadoRecibo.Pendiente && r.FechaVencimiento <= limiteImpagado) ||
                (r.Estado == EstadoRecibo.Impagado && r.FechaVencimiento <= limiteSuspension)))
            .ToListAsync(ct);

        var impagadosAntes = conImpagos.Sum(p => p.Recibos.Count(r => r.Estado == EstadoRecibo.Impagado));
        var suspendidasAntes = conImpagos.Count(p => p.Estado == EstadoPoliza.Suspendida);
        foreach (var poliza in conImpagos) poliza.ProcesarImpagos(hoy, ahora);
        await db.SaveChangesAsync(ct);
        var recibosImpagados = conImpagos.Sum(p => p.Recibos.Count(r => r.Estado == EstadoRecibo.Impagado)) - impagadosAntes;
        var suspendidas = conImpagos.Count(p => p.Estado == EstadoPoliza.Suspendida) - suspendidasAntes;

        // 2. Pólizas activas cuya fecha de fin ya pasó → Vencida.
        var caducadas = await db.Polizas
            .Where(p => p.Estado == EstadoPoliza.Activa && p.FechaFin < hoy)
            .ToListAsync(ct);
        foreach (var poliza in caducadas) poliza.Vencer(hoy, ahora);
        await db.SaveChangesAsync(ct);

        // 3. Aviso por correo a 30 días del vencimiento (una sola vez por póliza).
        var limiteAviso = hoy.AddDays(Poliza.DiasAvisoVencimiento);
        var porVencer = await db.Polizas
            .Include(p => p.Cliente)
            .Where(p => p.Estado == EstadoPoliza.Activa && !p.AvisoVencimientoEnviado && p.FechaFin <= limiteAviso)
            .ToListAsync(ct);

        var avisos = 0;
        foreach (var poliza in porVencer)
        {
            try
            {
                await correo.EnviarAsync(poliza.Cliente.Email,
                    $"Tu póliza {poliza.Numero} vence el {poliza.FechaFin:dd/MM/yyyy}",
                    $"Hola, {poliza.Cliente.Nombre}:\n\nTu póliza {poliza.Numero} vence el {poliza.FechaFin:dd/MM/yyyy}. " +
                    "Tu agente se pondrá en contacto contigo para renovarla.\n\nUn saludo,\nSegurNet", ct);
                poliza.MarcarAvisoVencimientoEnviado();
                await db.SaveChangesAsync(ct);
                avisos++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Un correo que no sale no debe parar los demás; se reintenta la noche siguiente.
                logger.LogWarning(ex, "No se pudo enviar el aviso de vencimiento de la póliza {Numero}", poliza.Numero);
            }
        }

        var resultado = new ResultadoProcesoNocturno(hoy, conImpagos.Count, recibosImpagados, suspendidas, caducadas.Count, avisos);
        logger.LogInformation("Proceso nocturno del {Fecha}: {@Resultado}", hoy, resultado);
        return resultado;
    }
}
