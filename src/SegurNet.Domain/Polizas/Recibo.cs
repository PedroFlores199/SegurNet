using SegurNet.Domain.Comun;

namespace SegurNet.Domain.Polizas;

public class Recibo
{
    public const int DiasHastaImpagado = 15;

    private Recibo() { }

    internal Recibo(string numero, DateOnly fechaEmision, DateOnly fechaVencimiento, decimal importe)
    {
        Numero = numero;
        FechaEmision = fechaEmision;
        FechaVencimiento = fechaVencimiento;
        Importe = importe;
        Estado = EstadoRecibo.Pendiente;
    }

    public int Id { get; private set; }
    public int PolizaId { get; private set; }
    public Poliza Poliza { get; private set; } = null!;
    public string Numero { get; private set; } = "";
    public DateOnly FechaEmision { get; private set; }
    public DateOnly FechaVencimiento { get; private set; }
    public decimal Importe { get; private set; }
    public EstadoRecibo Estado { get; private set; }
    public DateOnly? FechaPago { get; private set; }

    public bool LlevaVencido(DateOnly hoy, int dias) => hoy.DayNumber - FechaVencimiento.DayNumber >= dias;

    internal void Pagar(DateOnly hoy)
    {
        if (Estado is not (EstadoRecibo.Pendiente or EstadoRecibo.Impagado))
            throw new TransicionNoPermitidaException($"El recibo {Numero} está {Estado.ToString().ToLowerInvariant()} y no se puede pagar.");
        Estado = EstadoRecibo.Pagado;
        FechaPago = hoy;
    }

    internal void MarcarImpagado()
    {
        if (Estado == EstadoRecibo.Pendiente) Estado = EstadoRecibo.Impagado;
    }

    internal void Anular()
    {
        if (Estado == EstadoRecibo.Pendiente) Estado = EstadoRecibo.Anulado;
    }
}
