using Microsoft.EntityFrameworkCore;
using SegurNet.Application.Usuarios;
using SegurNet.Domain.Clientes;
using SegurNet.Domain.Comun;
using SegurNet.Domain.Polizas;
using SegurNet.Domain.Productos;
using SegurNet.Domain.Siniestros;

namespace SegurNet.Application.Comun;

/// <summary>
/// La base de datos vista desde los casos de uso. La implementa el DbContext de Infrastructure;
/// así los casos de uso pueden usar LINQ (AsNoTracking, proyecciones) sin saber que detrás hay SQL Server.
/// </summary>
public interface IAppDbContext
{
    DbSet<Cliente> Clientes { get; }
    DbSet<Producto> Productos { get; }
    DbSet<Poliza> Polizas { get; }
    DbSet<Recibo> Recibos { get; }
    DbSet<Siniestro> Siniestros { get; }
    DbSet<CambioEstado> Historial { get; }

    Task<int> SaveChangesAsync(CancellationToken ct = default);

    /// <summary>
    /// Indica la versión (rowversion) que tenía la fila cuando el usuario la leyó. Al guardar, si en la base
    /// de datos ya hay otra versión, es que alguien la cambió entretanto y se lanza un error de concurrencia (409).
    /// </summary>
    void FijarVersionLeida<T>(T entidad, byte[] version) where T : class;

    /// <summary>Ejecuta todo dentro de una transacción: o se guarda todo o nada.</summary>
    Task<T> EnTransaccionAsync<T>(Func<Task<T>> accion, CancellationToken ct = default);
}

/// <summary>Da el siguiente número de una serie (HOG-2026, SIN-2026…) sin huecos ni repetidos.</summary>
public interface INumerador
{
    /// <summary>Hay que llamarlo dentro de <see cref="IAppDbContext.EnTransaccionAsync{T}"/>: si la operación falla, el número no se gasta.</summary>
    Task<int> SiguienteAsync(string serie, CancellationToken ct = default);
}

/// <summary>Quién está haciendo la petición (sale del JWT).</summary>
public interface IUsuarioActual
{
    string Id { get; }
    string Nombre { get; }
    bool EnRol(string rol);
}

public interface IEnviadorCorreo
{
    Task EnviarAsync(string para, string asunto, string cuerpo, CancellationToken ct = default);
}

public interface IGeneradorPdfPoliza
{
    byte[] Generar(Polizas.PolizaDetalleDto poliza);
}

/// <summary>Usuarios y contraseñas (ASP.NET Core Identity vive en Infrastructure).</summary>
public interface IServicioUsuarios
{
    Task<RespuestaLogin?> IniciarSesionAsync(string email, string contrasena, CancellationToken ct = default);
    Task<UsuarioDto> CrearAsync(CrearUsuarioRequest request, CancellationToken ct = default);
    Task<IReadOnlyList<UsuarioDto>> ListarAsync(string? rol, CancellationToken ct = default);
    Task<UsuarioDto?> ObtenerAsync(string id, CancellationToken ct = default);
}
