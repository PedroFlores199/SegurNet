using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SegurNet.Application.Comun;
using SegurNet.Domain.Clientes;
using SegurNet.Domain.Comun;
using SegurNet.Domain.Polizas;
using SegurNet.Domain.Productos;
using SegurNet.Domain.Siniestros;
using SegurNet.Infrastructure.Identidad;

namespace SegurNet.Infrastructure.Persistencia;

/// <summary>
/// Datos de arranque: los cuatro roles, un usuario de ejemplo de cada uno y los productos.
/// Con datosDemo, además, clientes, pólizas, recibos y siniestros de los últimos 12 meses
/// para que la web y el panel de resumen tengan algo que enseñar.
/// Todo se crea con los métodos del dominio, así que cumple las mismas reglas que lo que se da de alta a mano.
/// </summary>
public class Semilla(
    SegurNetDbContext db,
    UserManager<Usuario> usuarios,
    RoleManager<IdentityRole> roles,
    INumerador numerador,
    TimeProvider reloj,
    ILogger<Semilla> logger)
{
    public const string ContrasenaDemo = "Demo1234!";

    public static readonly (string Email, string Nombre, string Rol)[] UsuariosDemo =
    [
        ("admin@segurnet.dev", "Ana Administradora", Roles.Administrador),
        ("agente@segurnet.dev", "Alberto Agente", Roles.Agente),
        ("agente2@segurnet.dev", "Beatriz Agente", Roles.Agente),
        ("perito@segurnet.dev", "Pablo Perito", Roles.Perito),
        ("perito2@segurnet.dev", "Rosa Perito", Roles.Perito),
        ("cliente@segurnet.dev", "Carmen López García", Roles.Cliente)
    ];

    public async Task InicializarAsync(bool datosDemo, CancellationToken ct = default)
    {
        foreach (var rol in Roles.Todos)
            if (!await roles.RoleExistsAsync(rol))
                await roles.CreateAsync(new IdentityRole(rol));

        foreach (var (email, nombre, rol) in UsuariosDemo)
        {
            if (await usuarios.FindByEmailAsync(email) is not null) continue;
            var usuario = new Usuario { UserName = email, Email = email, NombreCompleto = nombre, EmailConfirmed = true };
            await usuarios.CreateAsync(usuario, ContrasenaDemo);
            await usuarios.AddToRoleAsync(usuario, rol);
        }

        if (!await db.Productos.AnyAsync(ct))
        {
            db.Productos.AddRange(
                new Producto(TipoProducto.Hogar, "Hogar Esencial", 120m),
                new Producto(TipoProducto.Hogar, "Hogar Plus", 180m),
                new Producto(TipoProducto.Auto, "Auto Terceros", 150m),
                new Producto(TipoProducto.Auto, "Auto Todo Riesgo", 250m));
            await db.SaveChangesAsync(ct);
        }

        if (datosDemo && !await db.Clientes.AnyAsync(ct))
        {
            await db.EnTransaccionAsync(async () => { await CrearDatosDemoAsync(ct); return 0; }, ct);
            logger.LogInformation("Datos de ejemplo creados");
        }
    }

    private async Task CrearDatosDemoAsync(CancellationToken ct)
    {
        var hoy = reloj.Hoy();
        string Id(string email) => db.Users.Single(u => u.Email == email).Id;
        var agente1 = Id("agente@segurnet.dev");
        var agente2 = Id("agente2@segurnet.dev");
        var perito1 = (Id: Id("perito@segurnet.dev"), Nombre: "Pablo Perito");
        var perito2 = (Id: Id("perito2@segurnet.dev"), Nombre: "Rosa Perito");
        const string nombreAgente1 = "Alberto Agente", nombreAgente2 = "Beatriz Agente", admin = "Ana Administradora";

        var productos = await db.Productos.ToListAsync(ct);
        var hogar = productos.First(p => p.Nombre == "Hogar Esencial");
        var hogarPlus = productos.First(p => p.Nombre == "Hogar Plus");
        var terceros = productos.First(p => p.Nombre == "Auto Terceros");
        var todoRiesgo = productos.First(p => p.Nombre == "Auto Todo Riesgo");

        Cliente NuevoCliente(string nombre, string apellidos, int numeroDni, int anioNacimiento, string email, string telefono,
            string direccion, string cp, string agente) =>
            new(nombre, apellidos, Dni(numeroDni), new DateOnly(anioNacimiento, 3 + numeroDni % 9, 1 + numeroDni % 27), email,
                telefono, direccion, cp, agente);

        var carmen = NuevoCliente("Carmen", "López García", 12345678, 1988, "cliente@segurnet.dev", "612345678", "Calle Mayor 12, 3º B, Madrid", "28013", agente1);
        var javier = NuevoCliente("Javier", "Martín Ruiz", 50837261, 2002, "javier.martin@ejemplo.es", "623456789", "Avenida de América 40, Madrid", "28028", agente1);
        var lucia = NuevoCliente("Lucía", "Fernández Torres", 71234560, 1979, "lucia.fernandez@ejemplo.es", "634567890", "Calle Alcalá 210, Madrid", "28028", agente1);
        var daniel = NuevoCliente("Daniel", "Sánchez Moreno", 33445566, 1971, "daniel.sanchez@ejemplo.es", "645678901", "Calle Toledo 8, Getafe", "28901", agente1);
        var marta = NuevoCliente("Marta", "Gómez Navarro", 44556677, 1990, "marta.gomez@ejemplo.es", "656789012", "Calle Colón 15, Valencia", "46004", agente2);
        var sergio = NuevoCliente("Sergio", "Díaz Romero", 55667788, 1996, "sergio.diaz@ejemplo.es", "667890123", "Calle Larios 3, Málaga", "29005", agente2);
        var elena = NuevoCliente("Elena", "Álvarez Gil", 66778899, 1983, "elena.alvarez@ejemplo.es", "678901234", "Gran Vía 22, Bilbao", "48001", agente2);
        var raul = NuevoCliente("Raúl", "Jiménez Ortega", 77889900, 1973, "raul.jimenez@ejemplo.es", "689012345", "Paseo de Gracia 50, Barcelona", "08007", agente2);

        db.Clientes.AddRange(carmen, javier, lucia, daniel, marta, sergio, elena, raul);
        await db.SaveChangesAsync(ct);
        carmen.VincularUsuario(Id("cliente@segurnet.dev"));

        // Pólizas, de la más antigua a la más reciente para que la numeración siga el orden de emisión.
        var planes = new List<(Cliente Cliente, Producto Producto, DateOnly Inicio, FormaPago Pago, Vivienda? Vivienda, Vehiculo? Vehiculo, string Agente)>
        {
            (carmen, todoRiesgo, hoy.AddMonths(-12), FormaPago.Anual, null, new Vehiculo("4821LKM", "Seat", "León", 2016, 14000m, 37), nombreAgente1),
            (marta, hogar, hoy.AddMonths(-11), FormaPago.Trimestral, new Vivienda("Calle Colón 15, 2º, Valencia", 60, 1980, 15000m), null, nombreAgente2),
            (marta, terceros, hoy.AddMonths(-11), FormaPago.Anual, null, new Vehiculo("3412HFD", "Ford", "Fiesta", 2013, 6500m, 35), nombreAgente2),
            (javier, todoRiesgo, hoy.AddMonths(-10), FormaPago.Trimestral, null, new Vehiculo("7345JHG", "Toyota", "Corolla", 2019, 18000m, 23), nombreAgente1),
            (lucia, hogarPlus, hoy.AddMonths(-8), FormaPago.Anual, new Vivienda("Calle Alcalá 210, 5º A, Madrid", 120, 1998, 45000m), null, nombreAgente1),
            (daniel, hogar, hoy.AddMonths(-7), FormaPago.Anual, new Vivienda("Calle Toledo 8, Getafe", 95, 1972, 22000m), null, nombreAgente1),
            (sergio, todoRiesgo, hoy.AddMonths(-6), FormaPago.Trimestral, null, new Vehiculo("9087KLP", "Renault", "Clio", 2021, 15000m, 29), nombreAgente2),
            (carmen, hogar, hoy.AddMonths(-5), FormaPago.Trimestral, new Vivienda("Calle Mayor 12, 3º B, Madrid", 85, 1975, 30000m), null, nombreAgente1),
            (sergio, hogar, hoy.AddMonths(-4), FormaPago.Anual, new Vivienda("Calle Larios 3, Málaga", 70, 2005, 18000m), null, nombreAgente2),
            (daniel, terceros, hoy.AddMonths(-3), FormaPago.Anual, null, new Vehiculo("2210MNB", "Volkswagen", "Golf", 2012, 9000m, 54), nombreAgente1),
            (elena, hogarPlus, hoy.AddMonths(-2), FormaPago.Anual, new Vivienda("Gran Vía 22, 4º, Bilbao", 95, 1965, 25000m), null, nombreAgente2),
            (raul, todoRiesgo, hoy.AddDays(-35), FormaPago.Trimestral, null, new Vehiculo("5643LRT", "Peugeot", "308", 2022, 22000m, 52), nombreAgente2)
        };

        var polizas = new List<Poliza>();
        foreach (var plan in planes)
        {
            var inicio = plan.Inicio;
            var calculo = CalculadoraPrima.Calcular(plan.Producto, plan.Vivienda, plan.Vehiculo, plan.Pago, inicio.Year);
            var poliza = new Poliza(plan.Cliente.Id, plan.Producto, inicio, plan.Pago, plan.Vivienda, plan.Vehiculo,
                calculo.PrimaAnual, Momento(inicio.AddDays(-2)), plan.Agente);

            var serie = $"{plan.Producto.Prefijo}-{inicio.Year}";
            var numero = await numerador.SiguienteAsync(serie, ct);
            poliza.Emitir($"{serie}-{numero:D6}", calculo.Recibos, inicio, Momento(inicio), plan.Agente);
            db.Polizas.Add(poliza);
            polizas.Add(poliza);
        }
        await db.SaveChangesAsync(ct);

        // Se pagan los recibos ya vencidos, menos el primero de Raúl (para que se vea una póliza suspendida).
        var raulAuto = polizas[^1];
        foreach (var poliza in polizas)
            foreach (var recibo in poliza.Recibos.Where(r => r.FechaVencimiento <= hoy).ToList())
            {
                if (poliza == raulAuto) continue;
                var dia = recibo.FechaVencimiento.AddDays(recibo.Id % 4);
                if (dia > hoy) dia = hoy;
                poliza.PagarRecibo(recibo.Id, dia, Momento(dia), "Pago domiciliado");
            }

        var sergioHogar = polizas[8];
        sergioHogar.Anular("El cliente ha vendido la vivienda", Momento(hoy.AddMonths(-1)), nombreAgente2);

        // Lucía tiene además una póliza en borrador, pendiente de emitir.
        var borrador = new Poliza(lucia.Id, terceros, hoy.AddDays(7), FormaPago.Anual, null,
            new Vehiculo("6789KZX", "Kia", "Ceed", 2020, 16000m, 46),
            CalculadoraPrima.Calcular(terceros, null, new Vehiculo("6789KZX", "Kia", "Ceed", 2020, 16000m, 46), FormaPago.Anual, hoy.Year).PrimaAnual,
            Momento(hoy), nombreAgente1);
        db.Polizas.Add(borrador);
        await db.SaveChangesAsync(ct);

        // Siniestros, por orden de apertura.
        var carmenHogar = polizas[7];
        var martaHogar = polizas[1];
        var martaAuto = polizas[2];
        var javierAuto = polizas[3];
        var luciaHogar = polizas[4];
        var danielHogar = polizas[5];
        var sergioAuto = polizas[6];
        var danielAuto = polizas[9];

        var siniestros = new List<(Poliza Poliza, DateOnly Suceso, string Descripcion, decimal Reclamado, Action<Siniestro, DateOnly> Despues)>
        {
            (martaHogar, hoy.AddMonths(-6), "Rotura de una tubería en la cocina; daños en muebles y suelo.", 1100m, (s, d) =>
            {
                s.AsignarPerito(perito2.Id, perito2.Nombre, Momento(d.AddDays(1)), admin);
                s.Valorar(900m, martaHogar.ValorAsegurado, false, Momento(d.AddDays(6)), perito2.Nombre);
                s.Pagar(d.AddDays(12), Momento(d.AddDays(12)), admin);
            }),
            (martaAuto, hoy.AddMonths(-5), "Golpe por alcance en un semáforo; parachoques trasero.", 800m, (s, d) =>
            {
                s.AsignarPerito(perito1.Id, perito1.Nombre, Momento(d.AddDays(1)), nombreAgente2);
                s.Valorar(650m, martaAuto.ValorAsegurado, false, Momento(d.AddDays(5)), perito1.Nombre);
                s.Pagar(d.AddDays(9), Momento(d.AddDays(9)), admin);
            }),
            (luciaHogar, hoy.AddMonths(-4), "Robo en la vivienda durante las vacaciones.", 6000m, (s, d) =>
            {
                s.AsignarPerito(perito2.Id, perito2.Nombre, Momento(d.AddDays(1)), nombreAgente1);
                s.Rechazar("No hay señales de entrada forzada ni denuncia presentada.", Momento(d.AddDays(8)), perito2.Nombre);
            }),
            (carmenHogar, hoy.AddMonths(-4), "Filtración de agua desde el piso de arriba; techo del baño dañado.", 500m, (s, d) =>
            {
                s.AsignarPerito(perito1.Id, perito1.Nombre, Momento(d.AddDays(1)), nombreAgente1);
                s.Valorar(420m, carmenHogar.ValorAsegurado, false, Momento(d.AddDays(4)), perito1.Nombre);
                s.Pagar(d.AddDays(10), Momento(d.AddDays(10)), admin);
            }),
            (danielHogar, hoy.AddMonths(-3), "Cortocircuito que estropeó la nevera y el horno.", 700m, (s, d) =>
            {
                s.AsignarPerito(perito2.Id, perito2.Nombre, Momento(d.AddDays(1)), nombreAgente1);
                s.Valorar(600m, danielHogar.ValorAsegurado, false, Momento(d.AddDays(3)), perito2.Nombre);
            }),
            (javierAuto, hoy.AddMonths(-2).AddDays(10), "Accidente en una rotonda; daños en el lateral y la suspensión.", 4800m, (s, d) =>
            {
                s.AsignarPerito(perito1.Id, perito1.Nombre, Momento(d.AddDays(1)), nombreAgente1);
                s.Valorar(4200m, javierAuto.ValorAsegurado, false, Momento(d.AddDays(7)), perito1.Nombre);
            }),
            (sergioAuto, hoy.AddDays(-10), "Rotura de la luna delantera por una piedra en la autovía.", 480m, (s, d) =>
                s.AsignarPerito(perito1.Id, perito1.Nombre, Momento(d.AddDays(1)), nombreAgente2)),
            (danielAuto, hoy.AddDays(-3), "Rayada intencionada en la puerta del conductor.", 350m, (_, _) => { })
        };

        foreach (var (poliza, suceso, descripcion, reclamado, despues) in siniestros)
        {
            var apertura = suceso.AddDays(1) > hoy ? hoy : suceso.AddDays(1);
            var serie = $"SIN-{apertura.Year}";
            var numero = await numerador.SiguienteAsync(serie, ct);
            var siniestro = Siniestro.Abrir(poliza, $"{serie}-{numero:D6}", suceso, apertura, descripcion, reclamado,
                Momento(apertura), poliza.Cliente?.NombreCompleto ?? "Cliente");
            despues(siniestro, apertura);
            db.Siniestros.Add(siniestro);
        }

        // Lo que haría la tarea de cada noche hoy: impagos, suspensiones y vencimientos.
        foreach (var poliza in polizas)
        {
            poliza.ProcesarImpagos(hoy, Momento(hoy));
            if (poliza.Estado == EstadoPoliza.Activa && poliza.FechaFin < hoy) poliza.Vencer(hoy, Momento(hoy));
        }
        await db.SaveChangesAsync(ct);
    }

    private static DateTime Momento(DateOnly fecha) => fecha.ToDateTime(new TimeOnly(9, 30), DateTimeKind.Utc);

    /// <summary>Un DNI válido a partir de su número (le pone la letra que toca).</summary>
    public static string Dni(int numero) => $"{numero:D8}{"TRWAGMYFPDXBNJZSQVHLCKE"[numero % 23]}";
}
