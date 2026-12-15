using FluentValidation;
using SegurNet.Domain.Clientes;

namespace SegurNet.Application.Clientes;

public record ClienteDto(int Id, string Nombre, string Apellidos, string Dni, DateOnly FechaNacimiento, string Email,
    string Telefono, string Direccion, string CodigoPostal, string AgenteId, bool TieneUsuario)
{
    public static ClienteDto Desde(Cliente c) => new(c.Id, c.Nombre, c.Apellidos, c.Dni, c.FechaNacimiento, c.Email,
        c.Telefono, c.Direccion, c.CodigoPostal, c.AgenteId, c.UsuarioId is not null);
}

public record ClienteResumenDto(int Id, string NombreCompleto, string Dni, string Email, string Telefono, int PolizasActivas);

/// <summary>Alta y edición. AgenteId solo lo puede poner un administrador; si lo da de alta un agente, es suyo.</summary>
public record GuardarClienteRequest(string Nombre, string Apellidos, string Dni, DateOnly FechaNacimiento, string Email,
    string Telefono, string Direccion, string CodigoPostal, string? AgenteId = null);

public record FiltroClientes(string? Nombre = null, string? Dni = null, string? Orden = null, int Pagina = 1, int TamanoPagina = 20);

public class GuardarClienteRequestValidator : AbstractValidator<GuardarClienteRequest>
{
    public GuardarClienteRequestValidator(TimeProvider reloj)
    {
        RuleFor(x => x.Nombre).NotEmpty().WithMessage("Falta el nombre.").MaximumLength(100);
        RuleFor(x => x.Apellidos).NotEmpty().WithMessage("Faltan los apellidos.").MaximumLength(150);
        RuleFor(x => x.Dni).Must(ValidadorDni.EsValido)
            .WithMessage("El DNI no es válido: tienen que ser 8 cifras y la letra que les corresponde (o un NIE).");
        RuleFor(x => x.FechaNacimiento)
            .Must(f => f <= DateOnly.FromDateTime(reloj.GetUtcNow().DateTime).AddYears(-18))
            .WithMessage("El cliente tiene que ser mayor de edad.")
            .Must(f => f.Year >= 1900).WithMessage("La fecha de nacimiento no es válida.");
        RuleFor(x => x.Email).NotEmpty().EmailAddress().WithMessage("El correo no es válido.").MaximumLength(150);
        RuleFor(x => x.Telefono).Matches(@"^[6789]\d{8}$").WithMessage("El teléfono tiene que tener 9 cifras y empezar por 6, 7, 8 o 9.");
        RuleFor(x => x.Direccion).NotEmpty().WithMessage("Falta la dirección.").MaximumLength(200);
        RuleFor(x => x.CodigoPostal).Matches(@"^(0[1-9]|[1-4]\d|5[0-2])\d{3}$").WithMessage("El código postal no es válido.");
    }
}
