using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SegurNet.Domain.Clientes;
using SegurNet.Domain.Comun;
using SegurNet.Domain.Polizas;
using SegurNet.Domain.Productos;
using SegurNet.Domain.Siniestros;

namespace SegurNet.Infrastructure.Persistencia;

internal class ClienteConfiguracion : IEntityTypeConfiguration<Cliente>
{
    public void Configure(EntityTypeBuilder<Cliente> b)
    {
        b.ToTable("Clientes");
        b.Property(c => c.Nombre).HasMaxLength(100);
        b.Property(c => c.Apellidos).HasMaxLength(150);
        b.Property(c => c.Dni).HasMaxLength(9).IsFixedLength();
        b.Property(c => c.Email).HasMaxLength(150);
        b.Property(c => c.Telefono).HasMaxLength(9);
        b.Property(c => c.Direccion).HasMaxLength(200);
        b.Property(c => c.CodigoPostal).HasMaxLength(5).IsFixedLength();
        b.Property(c => c.AgenteId).HasMaxLength(450);
        b.Property(c => c.UsuarioId).HasMaxLength(450);
        b.Ignore(c => c.NombreCompleto);

        b.HasIndex(c => c.Dni).IsUnique();
        b.HasIndex(c => c.AgenteId);
        b.HasIndex(c => c.UsuarioId).IsUnique().HasFilter("[UsuarioId] IS NOT NULL");
        b.HasIndex(c => new { c.Apellidos, c.Nombre });
    }
}

internal class ProductoConfiguracion : IEntityTypeConfiguration<Producto>
{
    public void Configure(EntityTypeBuilder<Producto> b)
    {
        b.ToTable("Productos");
        b.Property(p => p.Nombre).HasMaxLength(100);
        b.Ignore(p => p.Prefijo);
    }
}

internal class PolizaConfiguracion : IEntityTypeConfiguration<Poliza>
{
    public void Configure(EntityTypeBuilder<Poliza> b)
    {
        b.ToTable("Polizas");
        b.Property(p => p.Numero).HasMaxLength(20);
        b.HasIndex(p => p.Numero).IsUnique().HasFilter("[Numero] IS NOT NULL");
        b.HasIndex(p => new { p.Estado, p.FechaFin });
        b.Property(p => p.Version).IsRowVersion();
        b.Ignore(p => p.ValorAsegurado);

        b.HasOne(p => p.Cliente).WithMany().HasForeignKey(p => p.ClienteId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(p => p.Producto).WithMany().HasForeignKey(p => p.ProductoId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<Poliza>().WithMany().HasForeignKey(p => p.PolizaAnteriorId).OnDelete(DeleteBehavior.Restrict);

        b.OwnsOne(p => p.Vivienda, v =>
        {
            v.Property(x => x.Direccion).HasMaxLength(200);
        });
        b.OwnsOne(p => p.Vehiculo, v =>
        {
            v.Property(x => x.Matricula).HasMaxLength(10);
            v.Property(x => x.Marca).HasMaxLength(50);
            v.Property(x => x.Modelo).HasMaxLength(50);
            // Matrícula única entre las pólizas en vigor (una renovación puede repetirla con la vencida).
            v.HasIndex(x => x.Matricula).IsUnique()
                .HasFilter("[Vehiculo_Matricula] IS NOT NULL AND [Estado] IN ('Borrador','Activa','Suspendida')");
        });

        b.HasMany(p => p.Recibos).WithOne(r => r.Poliza).HasForeignKey(r => r.PolizaId).OnDelete(DeleteBehavior.Cascade);
        b.HasMany(p => p.Historial).WithOne().HasForeignKey(h => h.PolizaId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class ReciboConfiguracion : IEntityTypeConfiguration<Recibo>
{
    public void Configure(EntityTypeBuilder<Recibo> b)
    {
        b.ToTable("Recibos");
        b.Property(r => r.Numero).HasMaxLength(30);
        b.HasIndex(r => r.Numero).IsUnique();
        b.HasIndex(r => new { r.Estado, r.FechaVencimiento });
    }
}

internal class SiniestroConfiguracion : IEntityTypeConfiguration<Siniestro>
{
    public void Configure(EntityTypeBuilder<Siniestro> b)
    {
        b.ToTable("Siniestros");
        b.Property(s => s.Numero).HasMaxLength(20);
        b.HasIndex(s => s.Numero).IsUnique();
        b.Property(s => s.Descripcion).HasMaxLength(2000);
        b.Property(s => s.PeritoId).HasMaxLength(450);
        b.Property(s => s.PeritoNombre).HasMaxLength(100);
        b.HasIndex(s => s.PeritoId);
        b.Property(s => s.Version).IsRowVersion();

        b.HasOne(s => s.Poliza).WithMany().HasForeignKey(s => s.PolizaId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(s => s.Historial).WithOne().HasForeignKey(h => h.SiniestroId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal class CambioEstadoConfiguracion : IEntityTypeConfiguration<CambioEstado>
{
    public void Configure(EntityTypeBuilder<CambioEstado> b)
    {
        b.ToTable("Historial", t => t.HasCheckConstraint("CK_Historial_PolizaOSiniestro",
            "([PolizaId] IS NULL AND [SiniestroId] IS NOT NULL) OR ([PolizaId] IS NOT NULL AND [SiniestroId] IS NULL)"));
        b.Property(h => h.EstadoAnterior).HasMaxLength(12);
        b.Property(h => h.EstadoNuevo).HasMaxLength(12);
        b.Property(h => h.Usuario).HasMaxLength(100);
        b.Property(h => h.Motivo).HasMaxLength(500);
    }
}

internal class ContadorConfiguracion : IEntityTypeConfiguration<Contador>
{
    public void Configure(EntityTypeBuilder<Contador> b)
    {
        b.ToTable("Contadores");
        b.HasKey(c => c.Serie);
        b.Property(c => c.Serie).HasMaxLength(20);
    }
}
