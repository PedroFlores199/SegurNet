namespace SegurNet.Domain.Polizas;

public enum FormaPago
{
    Anual,
    Trimestral
}

public enum EstadoPoliza
{
    Borrador,
    Activa,
    Suspendida,
    Vencida,
    Anulada
}

public enum EstadoRecibo
{
    Pendiente,
    Pagado,
    Impagado,
    Anulado
}
