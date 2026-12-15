namespace SegurNet.Domain.Clientes;

public class Cliente
{
    private Cliente() { }

    public Cliente(string nombre, string apellidos, string dni, DateOnly fechaNacimiento, string email,
        string telefono, string direccion, string codigoPostal, string agenteId)
    {
        Actualizar(nombre, apellidos, dni, fechaNacimiento, email, telefono, direccion, codigoPostal);
        AgenteId = agenteId;
    }

    public int Id { get; private set; }
    public string Nombre { get; private set; } = "";
    public string Apellidos { get; private set; } = "";
    public string Dni { get; private set; } = "";
    public DateOnly FechaNacimiento { get; private set; }
    public string Email { get; private set; } = "";
    public string Telefono { get; private set; } = "";
    public string Direccion { get; private set; } = "";
    public string CodigoPostal { get; private set; } = "";

    /// <summary>Usuario con rol Agente que lleva a este cliente.</summary>
    public string AgenteId { get; private set; } = "";

    /// <summary>Usuario con rol Cliente con el que esta persona entra en la web (si tiene).</summary>
    public string? UsuarioId { get; private set; }

    public string NombreCompleto => $"{Nombre} {Apellidos}";

    public void Actualizar(string nombre, string apellidos, string dni, DateOnly fechaNacimiento, string email,
        string telefono, string direccion, string codigoPostal)
    {
        Nombre = nombre.Trim();
        Apellidos = apellidos.Trim();
        Dni = ValidadorDni.Normalizar(dni);
        FechaNacimiento = fechaNacimiento;
        Email = email.Trim();
        Telefono = telefono.Trim();
        Direccion = direccion.Trim();
        CodigoPostal = codigoPostal.Trim();
    }

    public void AsignarAgente(string agenteId) => AgenteId = agenteId;

    public void VincularUsuario(string usuarioId) => UsuarioId = usuarioId;
}
