using FluentValidation;
using SegurNet.Application.Comun;

namespace SegurNet.Application.Usuarios;

public record LoginRequest(string Email, string Contrasena);

public record RespuestaLogin(string Token, DateTime Caduca, string Id, string Nombre, string Email, IReadOnlyList<string> Roles, int? ClienteId);

public record UsuarioDto(string Id, string Nombre, string Email, IReadOnlyList<string> Roles);

/// <summary>Alta de un usuario. Si el rol es Cliente, se indica a qué ficha de cliente corresponde.</summary>
public record CrearUsuarioRequest(string Nombre, string Email, string Contrasena, string Rol, int? ClienteId);

public class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().WithMessage("Escribe el correo.");
        RuleFor(x => x.Contrasena).NotEmpty().WithMessage("Escribe la contraseña.");
    }
}

public class CrearUsuarioRequestValidator : AbstractValidator<CrearUsuarioRequest>
{
    public CrearUsuarioRequestValidator()
    {
        RuleFor(x => x.Nombre).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().WithMessage("El correo no es válido.");
        RuleFor(x => x.Contrasena).NotEmpty().MinimumLength(8).WithMessage("La contraseña tiene que tener al menos 8 caracteres.");
        RuleFor(x => x.Rol).Must(r => Roles.Todos.Contains(r))
            .WithMessage($"El rol tiene que ser uno de estos: {string.Join(", ", Roles.Todos)}.");
        RuleFor(x => x.ClienteId).NotNull().When(x => x.Rol == Roles.Cliente)
            .WithMessage("Un usuario con rol Cliente tiene que ir unido a una ficha de cliente.");
    }
}
