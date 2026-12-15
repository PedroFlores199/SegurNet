using SegurNet.Domain.Polizas;
using SegurNet.Domain.Siniestros;

namespace SegurNet.Web.Servicios;

public static class Formato
{
    public static string Euros(decimal importe) => importe.ToString("N2") + " €";
    public static string Euros(decimal? importe) => importe is { } i ? Euros(i) : "—";
    public static string Fecha(DateOnly fecha) => fecha.ToString("dd/MM/yyyy");
    public static string Fecha(DateOnly? fecha) => fecha is { } f ? Fecha(f) : "—";
    public static string FechaHora(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid")).ToString("dd/MM/yyyy HH:mm");
    public static string Porcentaje(decimal? ratio) => ratio is { } r ? (r * 100).ToString("N1") + " %" : "—";

    public static string Texto(string? estado) => estado switch
    {
        null => "—",
        "EnPeritaje" => "En peritaje",
        _ => estado
    };

    /// <summary>Color de la etiqueta de cada estado.</summary>
    public static string Clase(string estado) => estado switch
    {
        nameof(EstadoPoliza.Activa) or nameof(EstadoRecibo.Pagado) or nameof(EstadoSiniestro.Aprobado) => "verde",
        nameof(EstadoPoliza.Borrador) or nameof(EstadoRecibo.Pendiente) or nameof(EstadoSiniestro.Abierto) or nameof(EstadoSiniestro.EnPeritaje) => "ambar",
        nameof(EstadoPoliza.Suspendida) or nameof(EstadoRecibo.Impagado) or nameof(EstadoSiniestro.Rechazado) => "rojo",
        _ => "gris"
    };
}
