using SegurNet.Domain.Clientes;
using SegurNet.Domain.Comun;
using SegurNet.Domain.Productos;

namespace SegurNet.Domain.Polizas;

/// <summary>
/// Una póliza y sus recibos. Todos los cambios de estado pasan por los métodos de esta clase,
/// que solo permiten las flechas del diagrama:
/// Borrador → Activa → Anulada; Activa → Suspendida → Activa; Activa → Vencida (→ renovación).
/// </summary>
public class Poliza
{
    public const int DiasHastaSuspension = 30;
    public const int DiasAvisoVencimiento = 30;

    private readonly List<Recibo> _recibos = [];
    private readonly List<CambioEstado> _historial = [];

    private Poliza() { }

    public Poliza(int clienteId, Producto producto, DateOnly fechaInicio, FormaPago formaPago,
        Vivienda? vivienda, Vehiculo? vehiculo, decimal primaAnual, DateTime ahora, string usuario,
        int? polizaAnteriorId = null)
    {
        ClienteId = clienteId;
        ProductoId = producto.Id;
        TipoProducto = producto.Tipo;
        PolizaAnteriorId = polizaAnteriorId;
        Estado = EstadoPoliza.Borrador;
        PonerDatos(fechaInicio, formaPago, vivienda, vehiculo, primaAnual);
        _historial.Add(new CambioEstado(null, Estado.ToString(), ahora, usuario, "Alta en borrador"));
    }

    public int Id { get; private set; }
    public string? Numero { get; private set; }
    public int ClienteId { get; private set; }
    public Cliente Cliente { get; private set; } = null!;
    public int ProductoId { get; private set; }
    public Producto Producto { get; private set; } = null!;
    public TipoProducto TipoProducto { get; private set; }
    public DateOnly FechaInicio { get; private set; }
    public DateOnly FechaFin { get; private set; }
    public decimal PrimaAnual { get; private set; }
    public FormaPago FormaPago { get; private set; }
    public EstadoPoliza Estado { get; private set; }
    public Vivienda? Vivienda { get; private set; }
    public Vehiculo? Vehiculo { get; private set; }
    public DateOnly? FechaEmision { get; private set; }
    public int? PolizaAnteriorId { get; private set; }
    public bool Renovada { get; private set; }
    public bool AvisoVencimientoEnviado { get; private set; }

    /// <summary>rowversion de SQL Server: si dos personas guardan a la vez, la segunda recibe 409.</summary>
    public byte[] Version { get; private set; } = [];

    public IReadOnlyList<Recibo> Recibos => _recibos;
    public IReadOnlyList<CambioEstado> Historial => _historial;

    public decimal ValorAsegurado => Vivienda?.ValorContenido ?? Vehiculo?.Valor ?? 0;

    public void ActualizarBorrador(DateOnly fechaInicio, FormaPago formaPago, Vivienda? vivienda, Vehiculo? vehiculo, decimal primaAnual)
    {
        if (Estado != EstadoPoliza.Borrador)
            throw new TransicionNoPermitidaException($"Solo se puede modificar una póliza en borrador, y esta está {Texto(Estado)}.");
        PonerDatos(fechaInicio, formaPago, vivienda, vehiculo, primaAnual);
    }

    /// <summary>Borrador → Activa. Le da número y crea sus recibos (uno anual o cuatro trimestrales).</summary>
    public void Emitir(string numero, IReadOnlyList<decimal> importesRecibos, DateOnly hoy, DateTime ahora, string usuario)
    {
        Cambiar(EstadoPoliza.Activa, "emitir", ahora, usuario, "Emisión", EstadoPoliza.Borrador);
        Numero = numero;
        FechaEmision = hoy;

        var meses = 12 / importesRecibos.Count;
        for (var i = 0; i < importesRecibos.Count; i++)
            _recibos.Add(new Recibo($"{numero}/{i + 1}", hoy, FechaInicio.AddMonths(i * meses), importesRecibos[i]));
    }

    /// <summary>Activa → Anulada. Los recibos pendientes pasan a anulados.</summary>
    public void Anular(string motivo, DateTime ahora, string usuario)
    {
        Cambiar(EstadoPoliza.Anulada, "anular", ahora, usuario, motivo, EstadoPoliza.Activa);
        foreach (var recibo in _recibos) recibo.Anular();
    }

    /// <summary>Paga un recibo. Si la póliza estaba suspendida y ya no debe nada, vuelve a Activa.</summary>
    public Recibo PagarRecibo(int reciboId, DateOnly hoy, DateTime ahora, string usuario)
    {
        var recibo = _recibos.SingleOrDefault(r => r.Id == reciboId)
            ?? throw new ReglaNegocioException("El recibo no pertenece a esta póliza.");
        recibo.Pagar(hoy);

        if (Estado == EstadoPoliza.Suspendida && _recibos.All(r => r.Estado != EstadoRecibo.Impagado))
            Cambiar(EstadoPoliza.Activa, "reactivar", ahora, usuario, $"Pago del recibo {recibo.Numero}", EstadoPoliza.Suspendida);

        return recibo;
    }

    /// <summary>
    /// Lo llama la tarea de cada noche: los recibos con 15 días vencidos pasan a Impagado
    /// y, si alguno lleva 30, la póliza se suspende.
    /// </summary>
    public void ProcesarImpagos(DateOnly hoy, DateTime ahora)
    {
        if (Estado is not (EstadoPoliza.Activa or EstadoPoliza.Suspendida)) return;

        foreach (var recibo in _recibos.Where(r => r.Estado == EstadoRecibo.Pendiente && r.LlevaVencido(hoy, Recibo.DiasHastaImpagado)))
            recibo.MarcarImpagado();

        var reciboSuspension = _recibos.FirstOrDefault(r => r.Estado == EstadoRecibo.Impagado && r.LlevaVencido(hoy, DiasHastaSuspension));
        if (Estado == EstadoPoliza.Activa && reciboSuspension is not null)
            Cambiar(EstadoPoliza.Suspendida, "suspender", ahora, Sistema, $"Recibo {reciboSuspension.Numero} impagado {DiasHastaSuspension} días", EstadoPoliza.Activa);
    }

    /// <summary>Activa → Vencida cuando ya ha pasado la fecha de fin.</summary>
    public void Vencer(DateOnly hoy, DateTime ahora)
    {
        if (hoy <= FechaFin)
            throw new ReglaNegocioException("La póliza todavía no ha llegado a su fecha de fin.");
        Cambiar(EstadoPoliza.Vencida, "dar por vencida", ahora, Sistema, "Fin del periodo", EstadoPoliza.Activa);
    }

    /// <summary>Solo se puede renovar una póliza vencida y una sola vez.</summary>
    public void MarcarRenovada()
    {
        if (Estado != EstadoPoliza.Vencida)
            throw new TransicionNoPermitidaException($"Solo se puede renovar una póliza vencida, y esta está {Texto(Estado)}.");
        if (Renovada)
            throw new TransicionNoPermitidaException("Esta póliza ya se renovó.");
        Renovada = true;
    }

    public void MarcarAvisoVencimientoEnviado() => AvisoVencimientoEnviado = true;

    /// <summary>Mira en el historial si la póliza estaba Activa al final de ese día.</summary>
    public bool EstabaActivaEn(DateOnly fecha)
    {
        if (fecha < FechaInicio || fecha > FechaFin) return false;

        string? estado = null;
        foreach (var cambio in _historial.OrderBy(c => c.Fecha).ThenBy(c => c.Id))
        {
            if (DateOnly.FromDateTime(cambio.Fecha) > fecha) break;
            estado = cambio.EstadoNuevo;
        }
        return estado == nameof(EstadoPoliza.Activa);
    }

    public const string Sistema = "Sistema";

    private void PonerDatos(DateOnly fechaInicio, FormaPago formaPago, Vivienda? vivienda, Vehiculo? vehiculo, decimal primaAnual)
    {
        if (TipoProducto == TipoProducto.Hogar && (vivienda is null || vehiculo is not null))
            throw new ReglaNegocioException("Una póliza de hogar necesita los datos de la vivienda (y no los de un vehículo).");
        if (TipoProducto == TipoProducto.Auto && (vehiculo is null || vivienda is not null))
            throw new ReglaNegocioException("Una póliza de auto necesita los datos del vehículo (y no los de una vivienda).");

        FechaInicio = fechaInicio;
        FechaFin = fechaInicio.AddYears(1).AddDays(-1);
        FormaPago = formaPago;
        Vivienda = vivienda;
        Vehiculo = vehiculo is null ? null : vehiculo with { Matricula = vehiculo.Matricula.Replace(" ", "").Replace("-", "").ToUpperInvariant() };
        PrimaAnual = primaAnual;
    }

    private void Cambiar(EstadoPoliza nuevo, string accion, DateTime ahora, string usuario, string? motivo, params EstadoPoliza[] desde)
    {
        if (!desde.Contains(Estado))
            throw new TransicionNoPermitidaException($"No se puede {accion} una póliza que está {Texto(Estado)}.");
        _historial.Add(new CambioEstado(Estado.ToString(), nuevo.ToString(), ahora, usuario, motivo));
        Estado = nuevo;
    }

    private static string Texto(EstadoPoliza estado) => estado switch
    {
        EstadoPoliza.Borrador => "en borrador",
        _ => estado.ToString().ToLowerInvariant()
    };
}
