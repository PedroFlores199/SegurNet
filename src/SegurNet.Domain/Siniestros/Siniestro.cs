using SegurNet.Domain.Comun;
using SegurNet.Domain.Polizas;

namespace SegurNet.Domain.Siniestros;

public enum EstadoSiniestro
{
    Abierto,
    EnPeritaje,
    Aprobado,
    Rechazado,
    Pagado
}

/// <summary>
/// Un parte de siniestro. Ciclo: Abierto → EnPeritaje → Aprobado → Pagado, o EnPeritaje → Rechazado.
/// Si el perito lo valora en más de 3.000 €, sigue en peritaje hasta que lo apruebe un administrador.
/// </summary>
public class Siniestro
{
    public const int DiasMaximosParaAbrir = 30;
    public const decimal ImporteMaximoSinAprobacion = 3000m;

    private readonly List<CambioEstado> _historial = [];

    private Siniestro() { }

    private Siniestro(Poliza poliza, string numero, DateOnly fechaSuceso, DateOnly hoy, string descripcion,
        decimal importeReclamado, DateTime ahora, string usuario)
    {
        PolizaId = poliza.Id;
        Numero = numero;
        FechaSuceso = fechaSuceso;
        FechaApertura = hoy;
        Descripcion = descripcion.Trim();
        ImporteReclamado = importeReclamado;
        Estado = EstadoSiniestro.Abierto;
        _historial.Add(new CambioEstado(null, Estado.ToString(), ahora, usuario, "Apertura del parte"));
    }

    public int Id { get; private set; }
    public string Numero { get; private set; } = "";
    public int PolizaId { get; private set; }
    public Poliza Poliza { get; private set; } = null!;
    public DateOnly FechaSuceso { get; private set; }
    public DateOnly FechaApertura { get; private set; }
    public string Descripcion { get; private set; } = "";
    public decimal ImporteReclamado { get; private set; }
    public decimal? ImporteValorado { get; private set; }
    public string? PeritoId { get; private set; }
    public string? PeritoNombre { get; private set; }
    public bool PendienteAprobacion { get; private set; }
    public DateOnly? FechaPago { get; private set; }
    public EstadoSiniestro Estado { get; private set; }
    public byte[] Version { get; private set; } = [];

    public IReadOnlyList<CambioEstado> Historial => _historial;

    /// <summary>
    /// Comprueba que se puede abrir un parte: la póliza estaba activa el día del suceso
    /// y no han pasado más de 30 días. Se llama antes de pedir número, para no gastar ninguno.
    /// </summary>
    public static void ComprobarApertura(Poliza poliza, DateOnly fechaSuceso, DateOnly hoy)
    {
        if (fechaSuceso > hoy)
            throw new ReglaNegocioException("La fecha del suceso no puede ser posterior a hoy.");
        if (hoy.DayNumber - fechaSuceso.DayNumber > DiasMaximosParaAbrir)
            throw new ReglaNegocioException($"Han pasado más de {DiasMaximosParaAbrir} días desde el suceso; ya no se puede abrir el parte.");
        if (!poliza.EstabaActivaEn(fechaSuceso))
            throw new ReglaNegocioException($"La póliza {poliza.Numero ?? "en borrador"} no estaba activa el {fechaSuceso:dd/MM/yyyy}.");
    }

    public static Siniestro Abrir(Poliza poliza, string numero, DateOnly fechaSuceso, DateOnly hoy, string descripcion,
        decimal importeReclamado, DateTime ahora, string usuario)
    {
        ComprobarApertura(poliza, fechaSuceso, hoy);
        if (importeReclamado <= 0)
            throw new ReglaNegocioException("El importe reclamado tiene que ser mayor que cero.");
        return new Siniestro(poliza, numero, fechaSuceso, hoy, descripcion, importeReclamado, ahora, usuario);
    }

    /// <summary>Abierto → EnPeritaje. Si ya estaba en peritaje, cambia de perito.</summary>
    public void AsignarPerito(string peritoId, string peritoNombre, DateTime ahora, string usuario)
    {
        var motivo = $"Perito: {peritoNombre}";
        Cambiar(EstadoSiniestro.EnPeritaje, "asignar perito a", ahora, usuario, motivo, EstadoSiniestro.Abierto, EstadoSiniestro.EnPeritaje);
        PeritoId = peritoId;
        PeritoNombre = peritoNombre;
    }

    /// <summary>
    /// El perito pone el importe. No puede pasar del valor asegurado. Por encima de 3.000 € queda
    /// pendiente de que lo apruebe un administrador (si lo valora un administrador, se aprueba directamente).
    /// </summary>
    public void Valorar(decimal importe, decimal valorAsegurado, bool esAdministrador, DateTime ahora, string usuario)
    {
        if (Estado != EstadoSiniestro.EnPeritaje)
            throw new TransicionNoPermitidaException($"Solo se puede valorar un siniestro en peritaje, y este está {Texto(Estado)}.");
        if (importe <= 0)
            throw new ReglaNegocioException("El importe valorado tiene que ser mayor que cero.");
        if (importe > valorAsegurado)
            throw new ReglaNegocioException($"El importe valorado ({importe:N2} €) no puede pasar del valor asegurado ({valorAsegurado:N2} €).");

        ImporteValorado = importe;
        if (importe > ImporteMaximoSinAprobacion && !esAdministrador)
        {
            PendienteAprobacion = true;
            _historial.Add(new CambioEstado(Estado.ToString(), Estado.ToString(), ahora, usuario,
                $"Valorado en {importe:N2} €; pendiente de aprobación de un administrador"));
            return;
        }

        PendienteAprobacion = false;
        Cambiar(EstadoSiniestro.Aprobado, "aprobar", ahora, usuario, $"Valorado en {importe:N2} €", EstadoSiniestro.EnPeritaje);
    }

    /// <summary>Un administrador aprueba una valoración de más de 3.000 €.</summary>
    public void AprobarValoracion(DateTime ahora, string usuario)
    {
        if (Estado != EstadoSiniestro.EnPeritaje || !PendienteAprobacion)
            throw new TransicionNoPermitidaException("Este siniestro no tiene ninguna valoración pendiente de aprobar.");
        PendienteAprobacion = false;
        Cambiar(EstadoSiniestro.Aprobado, "aprobar", ahora, usuario, $"Aprobado por administración ({ImporteValorado:N2} €)", EstadoSiniestro.EnPeritaje);
    }

    public void Rechazar(string motivo, DateTime ahora, string usuario)
    {
        Cambiar(EstadoSiniestro.Rechazado, "rechazar", ahora, usuario, motivo, EstadoSiniestro.EnPeritaje);
        PendienteAprobacion = false;
    }

    public void Pagar(DateOnly hoy, DateTime ahora, string usuario)
    {
        Cambiar(EstadoSiniestro.Pagado, "pagar", ahora, usuario, $"Pago de {ImporteValorado:N2} €", EstadoSiniestro.Aprobado);
        FechaPago = hoy;
    }

    private void Cambiar(EstadoSiniestro nuevo, string accion, DateTime ahora, string usuario, string? motivo, params EstadoSiniestro[] desde)
    {
        if (!desde.Contains(Estado))
            throw new TransicionNoPermitidaException($"No se puede {accion} un siniestro que está {Texto(Estado)}.");
        _historial.Add(new CambioEstado(Estado.ToString(), nuevo.ToString(), ahora, usuario, motivo));
        Estado = nuevo;
    }

    private static string Texto(EstadoSiniestro estado) => estado switch
    {
        EstadoSiniestro.EnPeritaje => "en peritaje",
        _ => estado.ToString().ToLowerInvariant()
    };
}
