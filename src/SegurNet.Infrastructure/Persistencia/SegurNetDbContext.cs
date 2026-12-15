using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SegurNet.Application.Comun;
using SegurNet.Domain.Clientes;
using SegurNet.Domain.Comun;
using SegurNet.Domain.Polizas;
using SegurNet.Domain.Productos;
using SegurNet.Domain.Siniestros;
using SegurNet.Infrastructure.Identidad;

namespace SegurNet.Infrastructure.Persistencia;

public class SegurNetDbContext(DbContextOptions<SegurNetDbContext> options)
    : IdentityDbContext<Usuario>(options), IAppDbContext
{
    public DbSet<Cliente> Clientes => Set<Cliente>();
    public DbSet<Producto> Productos => Set<Producto>();
    public DbSet<Poliza> Polizas => Set<Poliza>();
    public DbSet<Recibo> Recibos => Set<Recibo>();
    public DbSet<Siniestro> Siniestros => Set<Siniestro>();
    public DbSet<CambioEstado> Historial => Set<CambioEstado>();
    public DbSet<Contador> Contadores => Set<Contador>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(SegurNetDbContext).Assembly);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configuracion)
    {
        // Dinero siempre en decimal(12,2). Los estados se guardan como texto para que la tabla se entienda sola.
        configuracion.Properties<decimal>().HavePrecision(12, 2);
        configuracion.Properties<TipoProducto>().HaveConversion<string>().HaveMaxLength(10);
        configuracion.Properties<FormaPago>().HaveConversion<string>().HaveMaxLength(12);
        configuracion.Properties<EstadoPoliza>().HaveConversion<string>().HaveMaxLength(12);
        configuracion.Properties<EstadoRecibo>().HaveConversion<string>().HaveMaxLength(12);
        configuracion.Properties<EstadoSiniestro>().HaveConversion<string>().HaveMaxLength(12);
    }

    public void FijarVersionLeida<T>(T entidad, byte[] version) where T : class =>
        Entry(entidad).Property("Version").OriginalValue = version;

    public async Task<T> EnTransaccionAsync<T>(Func<Task<T>> accion, CancellationToken ct = default)
    {
        if (Database.CurrentTransaction is not null) return await accion();

        await using var transaccion = await Database.BeginTransactionAsync(ct);
        var resultado = await accion();
        await transaccion.CommitAsync(ct);
        return resultado;
    }
}

/// <summary>Último número usado de cada serie (HOG-2026, AUT-2026, SIN-2026…).</summary>
public class Contador
{
    public string Serie { get; set; } = "";
    public int Ultimo { get; set; }
}
