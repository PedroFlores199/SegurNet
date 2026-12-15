namespace SegurNet.Domain.Comun;

/// <summary>Una línea del historial: quién cambió el estado de una póliza o de un siniestro, cuándo y por qué.</summary>
public class CambioEstado
{
    private CambioEstado() { }

    public CambioEstado(string? estadoAnterior, string estadoNuevo, DateTime fecha, string usuario, string? motivo)
    {
        EstadoAnterior = estadoAnterior;
        EstadoNuevo = estadoNuevo;
        Fecha = fecha;
        Usuario = usuario;
        Motivo = motivo;
    }

    public int Id { get; private set; }
    public int? PolizaId { get; private set; }
    public int? SiniestroId { get; private set; }
    public string? EstadoAnterior { get; private set; }
    public string EstadoNuevo { get; private set; } = "";
    public DateTime Fecha { get; private set; }
    public string Usuario { get; private set; } = "";
    public string? Motivo { get; private set; }
}
