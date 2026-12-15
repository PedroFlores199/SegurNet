namespace SegurNet.Application.Comun;

public static class Roles
{
    public const string Administrador = "Administrador";
    public const string Agente = "Agente";
    public const string Perito = "Perito";
    public const string Cliente = "Cliente";

    public static readonly string[] Todos = [Administrador, Agente, Perito, Cliente];
}

/// <summary>No existe lo que se pide (404).</summary>
public class NoEncontradoException(string mensaje) : Exception(mensaje);

/// <summary>El usuario ha iniciado sesión, pero no puede ver o tocar esto (403).</summary>
public class ProhibidoException(string mensaje = "No tienes permiso para ver o modificar esto.") : Exception(mensaje);

/// <summary>Choca con algo que ya existe, como un DNI repetido (409).</summary>
public class ConflictoException(string mensaje) : Exception(mensaje);

public static class ErrorDeDatos
{
    /// <summary>Un 400 con el campo que está mal, en el mismo formato que los de FluentValidation.</summary>
    public static FluentValidation.ValidationException En(string campo, string mensaje) =>
        new([new FluentValidation.Results.ValidationFailure(campo, mensaje)]);
}

public record Pagina<T>(IReadOnlyList<T> Elementos, int NumeroPagina, int TamanoPagina, int Total)
{
    public int TotalPaginas => (int)Math.Ceiling(Total / (double)TamanoPagina);
}

public static class TimeProviderExtensions
{
    /// <summary>Fecha de hoy en España, que es la que cuenta para vencimientos y plazos.</summary>
    public static DateOnly Hoy(this TimeProvider reloj) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(reloj.GetUtcNow(), ZonaEspana).DateTime);

    public static DateTime Ahora(this TimeProvider reloj) => reloj.GetUtcNow().UtcDateTime;

    private static readonly TimeZoneInfo ZonaEspana = TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid");
}
