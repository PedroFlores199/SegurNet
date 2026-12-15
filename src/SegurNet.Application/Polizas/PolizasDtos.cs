using FluentValidation;
using SegurNet.Application.Comun;
using SegurNet.Domain.Comun;
using SegurNet.Domain.Polizas;
using SegurNet.Domain.Productos;

namespace SegurNet.Application.Polizas;

public record DatosVivienda(string Direccion, int MetrosCuadrados, int AnioConstruccion, decimal ValorContenido)
{
    public Vivienda ADominio() => new(Direccion, MetrosCuadrados, AnioConstruccion, ValorContenido);
    public static DatosVivienda? Desde(Vivienda? v) => v is null ? null : new(v.Direccion, v.MetrosCuadrados, v.AnioConstruccion, v.ValorContenido);
}

public record DatosVehiculo(string Matricula, string Marca, string Modelo, int Anio, decimal Valor, int EdadConductor)
{
    public Vehiculo ADominio() => new(Matricula, Marca, Modelo, Anio, Valor, EdadConductor);
    public static DatosVehiculo? Desde(Vehiculo? v) => v is null ? null : new(v.Matricula, v.Marca, v.Modelo, v.Anio, v.Valor, v.EdadConductor);
}

public record SimularPolizaRequest(int ProductoId, FormaPago FormaPago, DatosVivienda? Vivienda, DatosVehiculo? Vehiculo);

public record LineaDesgloseDto(string Concepto, decimal Importe);

public record SimulacionDto(int ProductoId, string Producto, TipoProducto Tipo, IReadOnlyList<LineaDesgloseDto> Desglose,
    decimal PrimaAnual, FormaPago FormaPago, IReadOnlyList<decimal> Recibos);

public record CrearPolizaRequest(int ClienteId, int ProductoId, DateOnly FechaInicio, FormaPago FormaPago,
    DatosVivienda? Vivienda, DatosVehiculo? Vehiculo);

/// <summary>Edición de un borrador. Version es la que devolvió la API al leerla: si otra persona la ha cambiado entretanto, 409.</summary>
public record ActualizarPolizaRequest(DateOnly FechaInicio, FormaPago FormaPago, DatosVivienda? Vivienda, DatosVehiculo? Vehiculo, string Version);

public record AnularPolizaRequest(string Motivo);

public record FiltroPolizas(int? ClienteId = null, EstadoPoliza? Estado = null, string? Numero = null, int Pagina = 1, int TamanoPagina = 20);

public record PolizaResumenDto(int Id, string? Numero, int ClienteId, string Cliente, string Producto, TipoProducto Tipo,
    DateOnly FechaInicio, DateOnly FechaFin, decimal PrimaAnual, FormaPago FormaPago, EstadoPoliza Estado, string BienAsegurado);

public record ReciboDto(int Id, int PolizaId, string? NumeroPoliza, string Cliente, string Numero, DateOnly FechaEmision,
    DateOnly FechaVencimiento, decimal Importe, EstadoRecibo Estado, DateOnly? FechaPago);

public record CambioEstadoDto(DateTime Fecha, string? EstadoAnterior, string EstadoNuevo, string Usuario, string? Motivo)
{
    public static CambioEstadoDto Desde(CambioEstado c) => new(c.Fecha, c.EstadoAnterior, c.EstadoNuevo, c.Usuario, c.Motivo);
}

public record PolizaDetalleDto(int Id, string? Numero, int ClienteId, string Cliente, string DniCliente, string EmailCliente,
    string DireccionCliente, int ProductoId, string Producto, TipoProducto Tipo, DateOnly FechaInicio, DateOnly FechaFin,
    DateOnly? FechaEmision, decimal PrimaAnual, FormaPago FormaPago, EstadoPoliza Estado, decimal ValorAsegurado,
    DatosVivienda? Vivienda, DatosVehiculo? Vehiculo, int? PolizaAnteriorId, bool Renovada, string Version,
    IReadOnlyList<ReciboDto> Recibos, IReadOnlyList<CambioEstadoDto> Historial)
{
    public static PolizaDetalleDto Desde(Poliza p) => new(
        p.Id, p.Numero, p.ClienteId, p.Cliente.NombreCompleto, p.Cliente.Dni, p.Cliente.Email,
        $"{p.Cliente.Direccion}, {p.Cliente.CodigoPostal}", p.ProductoId, p.Producto.Nombre, p.TipoProducto,
        p.FechaInicio, p.FechaFin, p.FechaEmision, p.PrimaAnual, p.FormaPago, p.Estado, p.ValorAsegurado,
        DatosVivienda.Desde(p.Vivienda), DatosVehiculo.Desde(p.Vehiculo), p.PolizaAnteriorId, p.Renovada,
        Convert.ToBase64String(p.Version),
        p.Recibos.OrderBy(r => r.FechaVencimiento)
            .Select(r => new ReciboDto(r.Id, p.Id, p.Numero, p.Cliente.NombreCompleto, r.Numero, r.FechaEmision,
                r.FechaVencimiento, r.Importe, r.Estado, r.FechaPago))
            .ToList(),
        p.Historial.OrderBy(h => h.Fecha).ThenBy(h => h.Id).Select(CambioEstadoDto.Desde).ToList());
}

public class DatosViviendaValidator : AbstractValidator<DatosVivienda>
{
    public DatosViviendaValidator(TimeProvider reloj)
    {
        RuleFor(x => x.Direccion).NotEmpty().WithMessage("Falta la dirección de la vivienda.").MaximumLength(200);
        RuleFor(x => x.MetrosCuadrados).InclusiveBetween(10, 2000).WithMessage("Los metros cuadrados tienen que estar entre 10 y 2.000.");
        RuleFor(x => x.AnioConstruccion).InclusiveBetween(1800, reloj.Hoy().Year)
            .WithMessage("El año de construcción no es válido.");
        RuleFor(x => x.ValorContenido).InclusiveBetween(1000, 1_000_000)
            .WithMessage("El valor del contenido tiene que estar entre 1.000 y 1.000.000 €.");
    }
}

public class DatosVehiculoValidator : AbstractValidator<DatosVehiculo>
{
    public DatosVehiculoValidator(TimeProvider reloj)
    {
        RuleFor(x => x.Matricula).NotEmpty()
            .Must(m => System.Text.RegularExpressions.Regex.IsMatch(
                m.Replace(" ", "").Replace("-", "").ToUpperInvariant(), @"^(\d{4}[BCDFGHJKLMNPRSTVWXYZ]{3}|[A-Z]{1,2}\d{4}[A-Z]{1,2})$"))
            .WithMessage("La matrícula no es válida (por ejemplo, 1234BCD).");
        RuleFor(x => x.Marca).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Modelo).NotEmpty().MaximumLength(50);
        RuleFor(x => x.Anio).InclusiveBetween(1950, reloj.Hoy().Year + 1).WithMessage("El año del vehículo no es válido.");
        RuleFor(x => x.Valor).InclusiveBetween(500, 500_000).WithMessage("El valor del vehículo tiene que estar entre 500 y 500.000 €.");
        RuleFor(x => x.EdadConductor).InclusiveBetween(18, 99).WithMessage("La edad del conductor tiene que estar entre 18 y 99 años.");
    }
}

public class SimularPolizaRequestValidator : AbstractValidator<SimularPolizaRequest>
{
    public SimularPolizaRequestValidator(TimeProvider reloj)
    {
        RuleFor(x => x.ProductoId).GreaterThan(0).WithMessage("Elige un producto.");
        RuleFor(x => x.FormaPago).IsInEnum();
        RuleFor(x => x.Vivienda!).SetValidator(new DatosViviendaValidator(reloj)).When(x => x.Vivienda is not null);
        RuleFor(x => x.Vehiculo!).SetValidator(new DatosVehiculoValidator(reloj)).When(x => x.Vehiculo is not null);
        RuleFor(x => x).Must(x => x.Vivienda is not null ^ x.Vehiculo is not null)
            .WithName("Bien asegurado").WithMessage("Indica los datos de la vivienda o los del vehículo (uno de los dos).");
    }
}

public class CrearPolizaRequestValidator : AbstractValidator<CrearPolizaRequest>
{
    public CrearPolizaRequestValidator(TimeProvider reloj)
    {
        RuleFor(x => x.ClienteId).GreaterThan(0).WithMessage("Elige un cliente.");
        RuleFor(x => x.ProductoId).GreaterThan(0).WithMessage("Elige un producto.");
        RuleFor(x => x.FormaPago).IsInEnum();
        RuleFor(x => x.Vivienda!).SetValidator(new DatosViviendaValidator(reloj)).When(x => x.Vivienda is not null);
        RuleFor(x => x.Vehiculo!).SetValidator(new DatosVehiculoValidator(reloj)).When(x => x.Vehiculo is not null);
        RuleFor(x => x).Must(x => x.Vivienda is not null ^ x.Vehiculo is not null)
            .WithName("Bien asegurado").WithMessage("Indica los datos de la vivienda o los del vehículo (uno de los dos).");
        RuleFor(x => x.FechaInicio).Must(f => f >= reloj.Hoy() && f <= reloj.Hoy().AddDays(90))
            .WithMessage("La fecha de inicio tiene que estar entre hoy y dentro de 90 días.");
    }
}

public class ActualizarPolizaRequestValidator : AbstractValidator<ActualizarPolizaRequest>
{
    public ActualizarPolizaRequestValidator(TimeProvider reloj)
    {
        RuleFor(x => x.FormaPago).IsInEnum();
        RuleFor(x => x.Vivienda!).SetValidator(new DatosViviendaValidator(reloj)).When(x => x.Vivienda is not null);
        RuleFor(x => x.Vehiculo!).SetValidator(new DatosVehiculoValidator(reloj)).When(x => x.Vehiculo is not null);
        RuleFor(x => x).Must(x => x.Vivienda is not null ^ x.Vehiculo is not null)
            .WithName("Bien asegurado").WithMessage("Indica los datos de la vivienda o los del vehículo (uno de los dos).");
        RuleFor(x => x.FechaInicio).Must(f => f >= reloj.Hoy() && f <= reloj.Hoy().AddDays(90))
            .WithMessage("La fecha de inicio tiene que estar entre hoy y dentro de 90 días.");
        RuleFor(x => x.Version).NotEmpty().WithMessage("Falta la versión de la póliza que leíste (campo Version).");
    }
}

public class AnularPolizaRequestValidator : AbstractValidator<AnularPolizaRequest>
{
    public AnularPolizaRequestValidator()
    {
        RuleFor(x => x.Motivo).NotEmpty().WithMessage("Indica el motivo de la anulación.").MaximumLength(300);
    }
}
