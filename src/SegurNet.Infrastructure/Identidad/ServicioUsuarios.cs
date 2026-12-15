using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SegurNet.Application.Comun;
using SegurNet.Application.Usuarios;
using SegurNet.Infrastructure.Persistencia;

namespace SegurNet.Infrastructure.Identidad;

public class ServicioUsuarios(
    UserManager<Usuario> usuarios,
    SegurNetDbContext db,
    GeneradorJwt generadorJwt,
    IValidator<CrearUsuarioRequest> validador) : IServicioUsuarios
{
    public async Task<RespuestaLogin?> IniciarSesionAsync(string email, string contrasena, CancellationToken ct = default)
    {
        var usuario = await usuarios.FindByEmailAsync(email.Trim());
        if (usuario is null || await usuarios.IsLockedOutAsync(usuario)) return null;

        if (!await usuarios.CheckPasswordAsync(usuario, contrasena))
        {
            await usuarios.AccessFailedAsync(usuario);
            return null;
        }
        await usuarios.ResetAccessFailedCountAsync(usuario);

        var roles = (await usuarios.GetRolesAsync(usuario)).ToList();
        var clienteId = await db.Clientes.Where(c => c.UsuarioId == usuario.Id).Select(c => (int?)c.Id).FirstOrDefaultAsync(ct);
        var (token, caduca) = generadorJwt.Generar(usuario, roles, clienteId);
        return new RespuestaLogin(token, caduca, usuario.Id, usuario.NombreCompleto, usuario.Email!, roles, clienteId);
    }

    public async Task<UsuarioDto> CrearAsync(CrearUsuarioRequest request, CancellationToken ct = default)
    {
        await validador.ValidateAndThrowAsync(request, ct);

        var cliente = request.ClienteId is null ? null
            : await db.Clientes.FirstOrDefaultAsync(c => c.Id == request.ClienteId, ct)
              ?? throw ErrorDeDatos.En(nameof(request.ClienteId), $"No existe el cliente {request.ClienteId}.");
        if (request.Rol == Roles.Cliente && cliente!.UsuarioId is not null)
            throw new ConflictoException("Ese cliente ya tiene un usuario para entrar en la web.");

        return await db.EnTransaccionAsync(async () =>
        {
            var usuario = new Usuario { UserName = request.Email.Trim(), Email = request.Email.Trim(), NombreCompleto = request.Nombre.Trim(), EmailConfirmed = true };
            Comprobar(await usuarios.CreateAsync(usuario, request.Contrasena));
            Comprobar(await usuarios.AddToRoleAsync(usuario, request.Rol));

            if (request.Rol == Roles.Cliente)
            {
                cliente!.VincularUsuario(usuario.Id);
                await db.SaveChangesAsync(ct);
            }
            return new UsuarioDto(usuario.Id, usuario.NombreCompleto, usuario.Email, [request.Rol]);
        }, ct);
    }

    public async Task<IReadOnlyList<UsuarioDto>> ListarAsync(string? rol, CancellationToken ct = default)
    {
        // Una sola consulta con los roles de todos los usuarios (sin N+1).
        var filas = await (
                from u in db.Users
                join ur in db.UserRoles on u.Id equals ur.UserId
                join r in db.Roles on ur.RoleId equals r.Id
                where rol == null || r.Name == rol
                orderby u.NombreCompleto
                select new { u.Id, u.NombreCompleto, u.Email, Rol = r.Name! })
            .AsNoTracking()
            .ToListAsync(ct);

        return filas.GroupBy(f => new { f.Id, f.NombreCompleto, f.Email })
            .Select(g => new UsuarioDto(g.Key.Id, g.Key.NombreCompleto, g.Key.Email!, g.Select(f => f.Rol).ToList()))
            .ToList();
    }

    public async Task<UsuarioDto?> ObtenerAsync(string id, CancellationToken ct = default)
    {
        var usuario = await usuarios.FindByIdAsync(id);
        if (usuario is null) return null;
        var roles = await usuarios.GetRolesAsync(usuario);
        return new UsuarioDto(usuario.Id, usuario.NombreCompleto, usuario.Email!, roles.ToList());
    }

    private static void Comprobar(IdentityResult resultado)
    {
        if (resultado.Succeeded) return;
        if (resultado.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName"))
            throw new ConflictoException(resultado.Errors.First(e => e.Code is "DuplicateEmail" or "DuplicateUserName").Description);
        throw new ValidationException(resultado.Errors.Select(e =>
            new FluentValidation.Results.ValidationFailure(e.Code.StartsWith("Password") ? "Contrasena" : "Email", e.Description)));
    }
}
