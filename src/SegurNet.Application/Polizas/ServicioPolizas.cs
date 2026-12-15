using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SegurNet.Application.Comun;
using SegurNet.Domain.Comun;
using SegurNet.Domain.Polizas;
using SegurNet.Domain.Productos;
using SegurNet.Domain.Siniestros;

namespace SegurNet.Application.Polizas;

public class ServicioPolizas(
    IAppDbContext db,
    IUsuarioActual usuario,
    INumerador numerador,
    IGeneradorPdfPoliza generadorPdf,
    TimeProvider reloj,
    IValidator<SimularPolizaRequest> validadorSimular,
    IValidator<CrearPolizaRequest> validadorCrear,
    IValidator<ActualizarPolizaRequest> validadorActualizar,
    IValidator<AnularPolizaRequest> validadorAnular)
{
    /// <summary>Calcula el precio y su desglose sin guardar nada.</summary>
    public async Task<SimulacionDto> SimularAsync(SimularPolizaRequest request, CancellationToken ct = default)
    {
        await validadorSimular.ValidateAndThrowAsync(request, ct);
        var producto = await ObtenerProductoActivoAsync(request.ProductoId, ct);
        return Simular(producto, request.FormaPago, request.Vivienda?.ADominio(), request.Vehiculo?.ADominio(), reloj.Hoy().Year);
    }

    public async Task<Pagina<PolizaResumenDto>> ListarAsync(FiltroPolizas filtro, CancellationToken ct = default)
    {
        var tamano = Math.Clamp(filtro.TamanoPagina, 1, 100);
        var numero = Math.Max(filtro.Pagina, 1);

        var consulta = db.Polizas.AsNoTracking().Visibles(usuario);
        if (filtro.ClienteId is { } clienteId) consulta = consulta.Where(p => p.ClienteId == clienteId);
        if (filtro.Estado is { } estado) consulta = consulta.Where(p => p.Estado == estado);
        if (!string.IsNullOrWhiteSpace(filtro.Numero)) consulta = consulta.Where(p => p.Numero!.Contains(filtro.Numero.Trim()));

        var total = await consulta.CountAsync(ct);
        var elementos = await consulta
            .OrderByDescending(p => p.Id)
            .Skip((numero - 1) * tamano)
            .Take(tamano)
            .Select(p => new PolizaResumenDto(
                p.Id, p.Numero, p.ClienteId, p.Cliente.Nombre + " " + p.Cliente.Apellidos, p.Producto.Nombre, p.TipoProducto,
                p.FechaInicio, p.FechaFin, p.PrimaAnual, p.FormaPago, p.Estado,
                p.Vivienda != null
                    ? p.Vivienda.Direccion
                    : p.Vehiculo!.Marca + " " + p.Vehiculo.Modelo + " · " + p.Vehiculo.Matricula))
            .ToListAsync(ct);

        return new Pagina<PolizaResumenDto>(elementos, numero, tamano, total);
    }

    public async Task<PolizaDetalleDto> ObtenerAsync(int id, CancellationToken ct = default)
    {
        var poliza = await db.Polizas.AsNoTracking()
            .Include(p => p.Cliente)
            .Include(p => p.Producto)
            .Include(p => p.Recibos)
            .Include(p => p.Historial)
            .AsSplitQuery()
            .FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new NoEncontradoException($"No existe la póliza {id}.");
        Acceso.ComprobarCliente(poliza.Cliente, usuario);
        return PolizaDetalleDto.Desde(poliza);
    }

    /// <summary>Crea la póliza en borrador, con el precio ya calculado. Todavía no tiene número ni recibos.</summary>
    public async Task<PolizaDetalleDto> CrearAsync(CrearPolizaRequest request, CancellationToken ct = default)
    {
        await validadorCrear.ValidateAndThrowAsync(request, ct);

        var cliente = await db.Clientes.FirstOrDefaultAsync(c => c.Id == request.ClienteId, ct)
            ?? throw ErrorDeDatos.En(nameof(request.ClienteId), $"No existe el cliente {request.ClienteId}.");
        Acceso.ComprobarCliente(cliente, usuario);
        var producto = await ObtenerProductoActivoAsync(request.ProductoId, ct);

        var vivienda = request.Vivienda?.ADominio();
        var vehiculo = request.Vehiculo?.ADominio();
        if (vehiculo is not null) await ComprobarMatriculaLibreAsync(vehiculo.Matricula, null, ct);

        var calculo = CalculadoraPrima.Calcular(producto, vivienda, vehiculo, request.FormaPago, request.FechaInicio.Year);
        var poliza = new Poliza(cliente.Id, producto, request.FechaInicio, request.FormaPago, vivienda, vehiculo,
            calculo.PrimaAnual, reloj.Ahora(), usuario.Nombre);
        db.Polizas.Add(poliza);
        await db.SaveChangesAsync(ct);

        return await ObtenerAsync(poliza.Id, ct);
    }

    /// <summary>
    /// Modifica un borrador. Usa la versión que el usuario leyó: si otra persona la ha guardado
    /// entretanto, SQL Server ve que el rowversion ya no coincide y la API responde 409.
    /// </summary>
    public async Task<PolizaDetalleDto> ActualizarAsync(int id, ActualizarPolizaRequest request, CancellationToken ct = default)
    {
        await validadorActualizar.ValidateAndThrowAsync(request, ct);
        var poliza = await CargarAsync(id, ct);

        byte[] version;
        try { version = Convert.FromBase64String(request.Version); }
        catch (FormatException) { throw ErrorDeDatos.En(nameof(request.Version), "La versión no tiene un formato válido."); }

        // Si ya se ve que la versión no coincide, 409 sin más. Si coincide, se le pasa a EF: en el UPDATE
        // va «WHERE Version = @leida», y si otra petición guarda justo entre medias, no actualiza ninguna fila y salta el 409.
        if (!poliza.Version.AsSpan().SequenceEqual(version))
            throw new ConflictoException("Otra persona ha modificado esta póliza desde que la abriste. Vuelve a cargarla y repite los cambios.");
        db.FijarVersionLeida(poliza, version);

        var vivienda = request.Vivienda?.ADominio();
        var vehiculo = request.Vehiculo?.ADominio();
        if (vehiculo is not null) await ComprobarMatriculaLibreAsync(vehiculo.Matricula, id, ct);

        var calculo = CalculadoraPrima.Calcular(poliza.Producto, vivienda, vehiculo, request.FormaPago, request.FechaInicio.Year);
        poliza.ActualizarBorrador(request.FechaInicio, request.FormaPago, vivienda, vehiculo, calculo.PrimaAnual);
        await db.SaveChangesAsync(ct);

        return await ObtenerAsync(id, ct);
    }

    /// <summary>
    /// Borrador → Activa. El número se pide dentro de la misma transacción que guarda la póliza:
    /// si algo falla, se deshace todo y el número no se pierde (no quedan huecos).
    /// </summary>
    public async Task<PolizaDetalleDto> EmitirAsync(int id, CancellationToken ct = default)
    {
        var poliza = await CargarAsync(id, ct);
        if (poliza.Estado != EstadoPoliza.Borrador)
            throw new TransicionNoPermitidaException($"La póliza ya está emitida (estado: {poliza.Estado}).");
        if (!poliza.Producto.Activo)
            throw new ReglaNegocioException($"El producto «{poliza.Producto.Nombre}» ya no se comercializa.");

        await db.EnTransaccionAsync(async () =>
        {
            await EmitirConNumeroAsync(poliza, ct);
            return await db.SaveChangesAsync(ct);
        }, ct);

        return await ObtenerAsync(id, ct);
    }

    public async Task<PolizaDetalleDto> AnularAsync(int id, AnularPolizaRequest request, CancellationToken ct = default)
    {
        await validadorAnular.ValidateAndThrowAsync(request, ct);
        var poliza = await CargarAsync(id, ct);
        poliza.Anular(request.Motivo.Trim(), reloj.Ahora(), usuario.Nombre);
        await db.SaveChangesAsync(ct);
        return await ObtenerAsync(id, ct);
    }

    /// <summary>
    /// Vencida → nueva póliza Activa enlazada a la anterior. El precio se recalcula con la tarifa de hoy
    /// (y con el conductor un año mayor) y lleva un 5 % de descuento si no hubo siniestros pagados.
    /// </summary>
    public async Task<PolizaDetalleDto> RenovarAsync(int id, CancellationToken ct = default)
    {
        var anterior = await CargarAsync(id, ct);
        anterior.MarcarRenovada();
        if (!anterior.Producto.Activo)
            throw new ReglaNegocioException($"El producto «{anterior.Producto.Nombre}» ya no se comercializa; no se puede renovar.");

        var huboSiniestrosPagados = await db.Siniestros
            .AnyAsync(s => s.PolizaId == anterior.Id && s.Estado == EstadoSiniestro.Pagado, ct);

        // Copias nuevas del bien asegurado: EF guarda la vivienda o el vehículo dentro de la fila de cada póliza,
        // y no se puede compartir el mismo objeto entre dos pólizas.
        var vivienda = anterior.Vivienda is null ? null : anterior.Vivienda with { };
        var vehiculo = anterior.Vehiculo is null ? null : anterior.Vehiculo with { EdadConductor = anterior.Vehiculo.EdadConductor + 1 };
        var inicio = anterior.FechaFin.AddDays(1);
        var calculo = CalculadoraPrima.Calcular(anterior.Producto, vivienda, vehiculo, anterior.FormaPago, inicio.Year,
            descuentoRenovacion: !huboSiniestrosPagados);

        var nueva = new Poliza(anterior.ClienteId, anterior.Producto, inicio, anterior.FormaPago, vivienda, vehiculo,
            calculo.PrimaAnual, reloj.Ahora(), usuario.Nombre, polizaAnteriorId: anterior.Id);
        db.Polizas.Add(nueva);

        await db.EnTransaccionAsync(async () =>
        {
            await EmitirConNumeroAsync(nueva, ct);
            return await db.SaveChangesAsync(ct);
        }, ct);

        return await ObtenerAsync(nueva.Id, ct);
    }

    public async Task<(string NombreFichero, byte[] Contenido)> GenerarPdfAsync(int id, CancellationToken ct = default)
    {
        var poliza = await ObtenerAsync(id, ct);
        if (poliza.Numero is null)
            throw new TransicionNoPermitidaException("La póliza está en borrador; el PDF se genera al emitirla.");
        return ($"{poliza.Numero}.pdf", generadorPdf.Generar(poliza));
    }

    private async Task EmitirConNumeroAsync(Poliza poliza, CancellationToken ct)
    {
        var hoy = reloj.Hoy();
        var prefijo = poliza.TipoProducto == TipoProducto.Hogar ? "HOG" : "AUT";
        var serie = $"{prefijo}-{hoy.Year}";
        var siguiente = await numerador.SiguienteAsync(serie, ct);
        var recibos = Dinero.Repartir(poliza.PrimaAnual, poliza.FormaPago == FormaPago.Trimestral ? 4 : 1);
        poliza.Emitir($"{serie}-{siguiente:D6}", recibos, hoy, reloj.Ahora(), usuario.Nombre);
    }

    private async Task<Poliza> CargarAsync(int id, CancellationToken ct)
    {
        var poliza = await db.Polizas
            .Include(p => p.Cliente)
            .Include(p => p.Producto)
            .Include(p => p.Recibos)
            .FirstOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new NoEncontradoException($"No existe la póliza {id}.");
        Acceso.ComprobarCliente(poliza.Cliente, usuario);
        return poliza;
    }

    private async Task<Producto> ObtenerProductoActivoAsync(int productoId, CancellationToken ct)
    {
        var producto = await db.Productos.AsNoTracking().FirstOrDefaultAsync(p => p.Id == productoId, ct)
            ?? throw ErrorDeDatos.En("ProductoId", $"No existe el producto {productoId}.");
        if (!producto.Activo)
            throw ErrorDeDatos.En("ProductoId", $"El producto «{producto.Nombre}» ya no se comercializa.");
        return producto;
    }

    private async Task ComprobarMatriculaLibreAsync(string matricula, int? idActual, CancellationToken ct)
    {
        var normalizada = matricula.Replace(" ", "").Replace("-", "").ToUpperInvariant();
        var enVigor = await db.Polizas.AnyAsync(p => p.Id != idActual
            && p.Vehiculo!.Matricula == normalizada
            && (p.Estado == EstadoPoliza.Borrador || p.Estado == EstadoPoliza.Activa || p.Estado == EstadoPoliza.Suspendida), ct);
        if (enVigor)
            throw new ConflictoException($"Ya hay una póliza en vigor (o en borrador) para la matrícula {normalizada}.");
    }

    private static SimulacionDto Simular(Producto producto, FormaPago formaPago, Vivienda? vivienda, Vehiculo? vehiculo, int anio)
    {
        var calculo = CalculadoraPrima.Calcular(producto, vivienda, vehiculo, formaPago, anio);
        return new SimulacionDto(producto.Id, producto.Nombre, producto.Tipo,
            calculo.Desglose.Select(l => new LineaDesgloseDto(l.Concepto, l.Importe)).ToList(),
            calculo.PrimaAnual, formaPago, calculo.Recibos);
    }
}
