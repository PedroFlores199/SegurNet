using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SegurNet.Application.Tareas;

namespace SegurNet.Infrastructure.Tareas;

public class OpcionesTareas
{
    public bool Activa { get; set; } = true;
    /// <summary>Hora de España a la que se ejecuta cada noche.</summary>
    public TimeOnly Hora { get; set; } = new(2, 0);
    /// <summary>Ejecutarla también al arrancar (útil en desarrollo y en la demo).</summary>
    public bool EjecutarAlArrancar { get; set; } = true;
}

/// <summary>
/// BackgroundService propio: espera hasta la hora configurada, ejecuta el proceso nocturno y vuelve a esperar.
/// Es Singleton y vive lo que vive la aplicación, así que para cada ejecución crea su propio scope
/// (con su DbContext nuevo). Si una ejecución falla, se registra el error y se sigue: la noche
/// siguiente se reintenta, y como cada paso del proceso se puede repetir, no se hace nada dos veces.
/// </summary>
public class TareaNocturna(
    IServiceScopeFactory scopes,
    TimeProvider reloj,
    IOptions<OpcionesTareas> opciones,
    ILogger<TareaNocturna> logger) : BackgroundService
{
    private static readonly TimeZoneInfo ZonaEspana = TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid");

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        if (opciones.Value.EjecutarAlArrancar) await EjecutarAsync(ct);

        while (!ct.IsCancellationRequested)
        {
            var espera = TiempoHastaLaSiguiente();
            logger.LogInformation("Siguiente proceso nocturno dentro de {Espera:hh\\:mm}", espera);
            try
            {
                await Task.Delay(espera, reloj, ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            await EjecutarAsync(ct);
        }
    }

    private async Task EjecutarAsync(CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<ProcesoNocturno>().EjecutarAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Ha fallado el proceso nocturno; se reintentará en la siguiente ejecución");
        }
    }

    private TimeSpan TiempoHastaLaSiguiente()
    {
        var ahora = TimeZoneInfo.ConvertTime(reloj.GetUtcNow(), ZonaEspana);
        var hoyALaHora = new DateTimeOffset(ahora.Date + opciones.Value.Hora.ToTimeSpan(), ahora.Offset);
        var siguiente = hoyALaHora > ahora ? hoyALaHora : hoyALaHora.AddDays(1);
        return siguiente - ahora;
    }
}
