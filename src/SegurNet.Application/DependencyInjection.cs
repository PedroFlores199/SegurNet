using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using SegurNet.Application.Clientes;
using SegurNet.Application.Informes;
using SegurNet.Application.Polizas;
using SegurNet.Application.Productos;
using SegurNet.Application.Recibos;
using SegurNet.Application.Siniestros;
using SegurNet.Application.Tareas;

namespace SegurNet.Application;

public static class DependencyInjection
{
    /// <summary>
    /// Los casos de uso son Scoped: uno por petición HTTP, igual que el DbContext que usan.
    /// </summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly, ServiceLifetime.Scoped);
        services.AddMemoryCache();

        services.AddScoped<ServicioClientes>();
        services.AddScoped<ServicioProductos>();
        services.AddScoped<ServicioPolizas>();
        services.AddScoped<ServicioRecibos>();
        services.AddScoped<ServicioSiniestros>();
        services.AddScoped<ServicioInformes>();
        services.AddScoped<ProcesoNocturno>();
        return services;
    }
}
