using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace SegurNet.Infrastructure.Identidad;

public class Usuario : IdentityUser
{
    public string NombreCompleto { get; set; } = "";
}

public class OpcionesJwt
{
    public string Clave { get; set; } = "";
    public string Emisor { get; set; } = "SegurNet";
    public string Audiencia { get; set; } = "SegurNet";
    public int MinutosValidez { get; set; } = 480;
}

public static class ClaimsSegurNet
{
    public const string Id = JwtRegisteredClaimNames.Sub;
    public const string Nombre = "name";
    public const string Email = JwtRegisteredClaimNames.Email;
    public const string Rol = "role";
    public const string ClienteId = "cliente_id";
}

/// <summary>
/// Crea el JWT. Dentro van el id del usuario, su nombre, su correo y sus roles, firmados con HMAC-SHA256.
/// La API no guarda sesiones: en cada petición comprueba la firma y la caducidad y lee los roles de aquí.
/// La caducidad va con la hora real del sistema (no con el reloj del negocio, que en las pruebas se adelanta),
/// porque es la que usa JwtBearer para comprobarla.
/// </summary>
public class GeneradorJwt(IOptions<OpcionesJwt> opciones)
{
    public (string Token, DateTime Caduca) Generar(Usuario usuario, IEnumerable<string> roles, int? clienteId)
    {
        var o = opciones.Value;
        var ahora = DateTime.UtcNow;
        var caduca = ahora.AddMinutes(o.MinutosValidez);

        var claims = new List<Claim>
        {
            new(ClaimsSegurNet.Id, usuario.Id),
            new(ClaimsSegurNet.Nombre, usuario.NombreCompleto),
            new(ClaimsSegurNet.Email, usuario.Email ?? ""),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };
        claims.AddRange(roles.Select(r => new Claim(ClaimsSegurNet.Rol, r)));
        if (clienteId is not null) claims.Add(new Claim(ClaimsSegurNet.ClienteId, clienteId.Value.ToString()));

        var descriptor = new SecurityTokenDescriptor
        {
            Subject = new ClaimsIdentity(claims),
            Issuer = o.Emisor,
            Audience = o.Audiencia,
            IssuedAt = ahora,
            NotBefore = ahora,
            Expires = caduca,
            SigningCredentials = new SigningCredentials(ClaveDeFirma(o.Clave), SecurityAlgorithms.HmacSha256)
        };
        return (new JsonWebTokenHandler().CreateToken(descriptor), caduca);
    }

    public static SymmetricSecurityKey ClaveDeFirma(string clave) => new(Encoding.UTF8.GetBytes(clave));
}

/// <summary>Los mensajes de Identity en español.</summary>
public class ErroresIdentidadEnEspanol : IdentityErrorDescriber
{
    public override IdentityError DuplicateEmail(string email) => new() { Code = nameof(DuplicateEmail), Description = $"Ya hay un usuario con el correo {email}." };
    public override IdentityError DuplicateUserName(string userName) => new() { Code = nameof(DuplicateUserName), Description = $"Ya hay un usuario con el correo {userName}." };
    public override IdentityError InvalidEmail(string? email) => new() { Code = nameof(InvalidEmail), Description = "El correo no es válido." };
    public override IdentityError PasswordTooShort(int length) => new() { Code = nameof(PasswordTooShort), Description = $"La contraseña tiene que tener al menos {length} caracteres." };
    public override IdentityError PasswordRequiresDigit() => new() { Code = nameof(PasswordRequiresDigit), Description = "La contraseña tiene que llevar al menos un número." };
    public override IdentityError PasswordRequiresUpper() => new() { Code = nameof(PasswordRequiresUpper), Description = "La contraseña tiene que llevar al menos una mayúscula." };
    public override IdentityError PasswordRequiresLower() => new() { Code = nameof(PasswordRequiresLower), Description = "La contraseña tiene que llevar al menos una minúscula." };
    public override IdentityError PasswordRequiresNonAlphanumeric() => new() { Code = nameof(PasswordRequiresNonAlphanumeric), Description = "La contraseña tiene que llevar al menos un símbolo (por ejemplo, ! o #)." };
}
