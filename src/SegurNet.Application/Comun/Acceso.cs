using SegurNet.Domain.Clientes;
using SegurNet.Domain.Polizas;
using SegurNet.Domain.Siniestros;

namespace SegurNet.Application.Comun;

/// <summary>
/// Qué filas puede ver cada rol. El administrador lo ve todo; el agente, lo de sus clientes;
/// el perito, sus siniestros asignados; el cliente, solo lo suyo.
/// Se aplica como filtro en las consultas, así la base de datos ni siquiera devuelve lo ajeno.
/// </summary>
public static class Acceso
{
    public static IQueryable<Cliente> Visibles(this IQueryable<Cliente> clientes, IUsuarioActual usuario)
    {
        var id = usuario.Id;
        if (usuario.EnRol(Roles.Administrador)) return clientes;
        if (usuario.EnRol(Roles.Agente)) return clientes.Where(c => c.AgenteId == id);
        if (usuario.EnRol(Roles.Cliente)) return clientes.Where(c => c.UsuarioId == id);
        return clientes.Where(c => false);
    }

    public static IQueryable<Poliza> Visibles(this IQueryable<Poliza> polizas, IUsuarioActual usuario)
    {
        var id = usuario.Id;
        if (usuario.EnRol(Roles.Administrador)) return polizas;
        if (usuario.EnRol(Roles.Agente)) return polizas.Where(p => p.Cliente.AgenteId == id);
        if (usuario.EnRol(Roles.Cliente)) return polizas.Where(p => p.Cliente.UsuarioId == id);
        return polizas.Where(p => false);
    }

    public static IQueryable<Recibo> Visibles(this IQueryable<Recibo> recibos, IUsuarioActual usuario)
    {
        var id = usuario.Id;
        if (usuario.EnRol(Roles.Administrador)) return recibos;
        if (usuario.EnRol(Roles.Agente)) return recibos.Where(r => r.Poliza.Cliente.AgenteId == id);
        if (usuario.EnRol(Roles.Cliente)) return recibos.Where(r => r.Poliza.Cliente.UsuarioId == id);
        return recibos.Where(r => false);
    }

    public static IQueryable<Siniestro> Visibles(this IQueryable<Siniestro> siniestros, IUsuarioActual usuario)
    {
        var id = usuario.Id;
        if (usuario.EnRol(Roles.Administrador)) return siniestros;
        if (usuario.EnRol(Roles.Agente)) return siniestros.Where(s => s.Poliza.Cliente.AgenteId == id);
        if (usuario.EnRol(Roles.Perito)) return siniestros.Where(s => s.PeritoId == id);
        if (usuario.EnRol(Roles.Cliente)) return siniestros.Where(s => s.Poliza.Cliente.UsuarioId == id);
        return siniestros.Where(s => false);
    }

    /// <summary>Para fichas sueltas: si existe pero no es tuya, 403 (no 404).</summary>
    public static void ComprobarCliente(Cliente cliente, IUsuarioActual usuario)
    {
        var puede = usuario.EnRol(Roles.Administrador)
            || (usuario.EnRol(Roles.Agente) && cliente.AgenteId == usuario.Id)
            || (usuario.EnRol(Roles.Cliente) && cliente.UsuarioId == usuario.Id);
        if (!puede) throw new ProhibidoException("No puedes ver ni modificar los datos de este cliente.");
    }

    public static void ComprobarSiniestro(Siniestro siniestro, Cliente cliente, IUsuarioActual usuario)
    {
        if (usuario.EnRol(Roles.Perito) && !usuario.EnRol(Roles.Administrador))
        {
            if (siniestro.PeritoId != usuario.Id)
                throw new ProhibidoException("Este siniestro no lo tienes asignado.");
            return;
        }
        ComprobarCliente(cliente, usuario);
    }
}
