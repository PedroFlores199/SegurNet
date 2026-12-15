using FluentValidation;
using Microsoft.EntityFrameworkCore;
using SegurNet.Application.Comun;
using SegurNet.Domain.Clientes;
using SegurNet.Domain.Polizas;

namespace SegurNet.Application.Clientes;

public class ServicioClientes(
    IAppDbContext db,
    IUsuarioActual usuario,
    IServicioUsuarios usuarios,
    IValidator<GuardarClienteRequest> validador)
{
    public async Task<Pagina<ClienteResumenDto>> ListarAsync(FiltroClientes filtro, CancellationToken ct = default)
    {
        var tamano = Math.Clamp(filtro.TamanoPagina, 1, 100);
        var numero = Math.Max(filtro.Pagina, 1);

        var consulta = db.Clientes.AsNoTracking().Visibles(usuario);

        if (!string.IsNullOrWhiteSpace(filtro.Nombre))
        {
            var texto = filtro.Nombre.Trim();
            consulta = consulta.Where(c => (c.Nombre + " " + c.Apellidos).Contains(texto));
        }
        if (!string.IsNullOrWhiteSpace(filtro.Dni))
        {
            var dni = ValidadorDni.Normalizar(filtro.Dni);
            consulta = consulta.Where(c => c.Dni.StartsWith(dni));
        }

        consulta = filtro.Orden?.ToLowerInvariant() switch
        {
            "dni" => consulta.OrderBy(c => c.Dni),
            "-nombre" => consulta.OrderByDescending(c => c.Apellidos).ThenByDescending(c => c.Nombre),
            "reciente" => consulta.OrderByDescending(c => c.Id),
            _ => consulta.OrderBy(c => c.Apellidos).ThenBy(c => c.Nombre)
        };

        var total = await consulta.CountAsync(ct);

        // Proyección a DTO: SQL Server solo devuelve las columnas que hacen falta y el número de pólizas
        // sale en la misma consulta (subconsulta), sin el problema N+1.
        var elementos = await consulta
            .Skip((numero - 1) * tamano)
            .Take(tamano)
            .Select(c => new ClienteResumenDto(
                c.Id,
                c.Nombre + " " + c.Apellidos,
                c.Dni,
                c.Email,
                c.Telefono,
                db.Polizas.Count(p => p.ClienteId == c.Id && p.Estado == EstadoPoliza.Activa)))
            .ToListAsync(ct);

        return new Pagina<ClienteResumenDto>(elementos, numero, tamano, total);
    }

    public async Task<ClienteDto> ObtenerAsync(int id, CancellationToken ct = default)
    {
        var cliente = await db.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new NoEncontradoException($"No existe el cliente {id}.");
        Acceso.ComprobarCliente(cliente, usuario);
        return ClienteDto.Desde(cliente);
    }

    public async Task<ClienteDto> CrearAsync(GuardarClienteRequest request, CancellationToken ct = default)
    {
        await validador.ValidateAndThrowAsync(request, ct);
        await ComprobarDniLibreAsync(request.Dni, null, ct);
        var agenteId = await ElegirAgenteAsync(request.AgenteId, ct);

        var cliente = new Cliente(request.Nombre, request.Apellidos, request.Dni, request.FechaNacimiento, request.Email,
            request.Telefono, request.Direccion, request.CodigoPostal, agenteId);
        db.Clientes.Add(cliente);
        await db.SaveChangesAsync(ct);
        return ClienteDto.Desde(cliente);
    }

    public async Task<ClienteDto> ActualizarAsync(int id, GuardarClienteRequest request, CancellationToken ct = default)
    {
        await validador.ValidateAndThrowAsync(request, ct);
        var cliente = await db.Clientes.FirstOrDefaultAsync(c => c.Id == id, ct)
            ?? throw new NoEncontradoException($"No existe el cliente {id}.");
        Acceso.ComprobarCliente(cliente, usuario);
        await ComprobarDniLibreAsync(request.Dni, id, ct);

        cliente.Actualizar(request.Nombre, request.Apellidos, request.Dni, request.FechaNacimiento, request.Email,
            request.Telefono, request.Direccion, request.CodigoPostal);
        if (usuario.EnRol(Roles.Administrador) && request.AgenteId is not null && request.AgenteId != cliente.AgenteId)
            cliente.AsignarAgente(await ElegirAgenteAsync(request.AgenteId, ct));

        await db.SaveChangesAsync(ct);
        return ClienteDto.Desde(cliente);
    }

    private async Task ComprobarDniLibreAsync(string dni, int? idActual, CancellationToken ct)
    {
        var normalizado = ValidadorDni.Normalizar(dni);
        if (await db.Clientes.AnyAsync(c => c.Dni == normalizado && c.Id != idActual, ct))
            throw new ConflictoException($"Ya hay un cliente con el DNI {normalizado}.");
    }

    private async Task<string> ElegirAgenteAsync(string? agenteId, CancellationToken ct)
    {
        if (!usuario.EnRol(Roles.Administrador)) return usuario.Id;
        if (string.IsNullOrWhiteSpace(agenteId))
            throw ErrorDeDatos.En("AgenteId", "Indica qué agente llevará a este cliente.");

        var agente = await usuarios.ObtenerAsync(agenteId, ct);
        if (agente is null || !agente.Roles.Contains(Roles.Agente))
            throw ErrorDeDatos.En("AgenteId", "El agente indicado no existe.");
        return agente.Id;
    }
}
