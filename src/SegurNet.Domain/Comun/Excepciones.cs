namespace SegurNet.Domain.Comun;

/// <summary>Los datos no cumplen una regla del negocio (la API responde 400).</summary>
public class ReglaNegocioException(string mensaje) : Exception(mensaje);

/// <summary>Se pide un cambio de estado que no está permitido (la API responde 409).</summary>
public class TransicionNoPermitidaException(string mensaje) : Exception(mensaje);
