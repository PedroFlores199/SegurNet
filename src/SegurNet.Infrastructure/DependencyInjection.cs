using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using SegurNet.Application.Comun;
using SegurNet.Infrastructure.Correo;
using SegurNet.Infrastructure.Identidad;
using SegurNet.Infrastructure.Pdf;
using SegurNet.Infrastructure.Persistencia;
using SegurNet.Infrastructure.Tareas;

namespace SegurNet.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuracion)
    {
        services.TryAddSingleton(TimeProvider.System);

        // El DbContext es Scoped (AddDbContext lo registra así): uno por petición. No es seguro usarlo
        // desde varios hilos a la vez, y así cada petición tiene su propio seguimiento de cambios.
        services.AddDbContext<SegurNetDbContext>(o => o.UseSqlServer(
            configuracion.GetConnectionString("SegurNet"),
            sql => sql.MigrationsAssembly(typeof(SegurNetDbContext).Assembly.FullName)));
        services.AddScoped<IAppDbContext>(sp => sp.GetRequiredService<SegurNetDbContext>());
        services.AddScoped<INumerador, Numerador>();
        services.AddScoped<Semilla>();

        services.AddIdentityCore<Usuario>(o =>
            {
                o.User.RequireUniqueEmail = true;
                o.Password.RequiredLength = 8;
                o.Lockout.MaxFailedAccessAttempts = 5;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
            .AddRoles<IdentityRole>()
            .AddEntityFrameworkStores<SegurNetDbContext>()
            .AddErrorDescriber<ErroresIdentidadEnEspanol>();

        services.Configure<OpcionesJwt>(configuracion.GetSection("Jwt"));
        services.AddSingleton<GeneradorJwt>();
        services.AddScoped<IServicioUsuarios, ServicioUsuarios>();

        services.Configure<OpcionesCorreo>(configuracion.GetSection("Correo"));
        services.AddScoped<EnviadorCorreoSmtp>();
        services.AddScoped<EnviadorCorreoFichero>();
        services.AddScoped<IEnviadorCorreo>(sp =>
            string.IsNullOrWhiteSpace(sp.GetRequiredService<IOptions<OpcionesCorreo>>().Value.Host)
                ? sp.GetRequiredService<EnviadorCorreoFichero>()
                : sp.GetRequiredService<EnviadorCorreoSmtp>());

        QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
        services.AddSingleton<IGeneradorPdfPoliza, GeneradorPdfPoliza>();

        services.Configure<OpcionesTareas>(configuracion.GetSection("Tareas"));
        if (configuracion.GetValue("Tareas:Activa", true))
            services.AddHostedService<TareaNocturna>();

        return services;
    }
}
