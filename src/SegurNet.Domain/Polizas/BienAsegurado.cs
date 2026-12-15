namespace SegurNet.Domain.Polizas;

public record Vivienda(string Direccion, int MetrosCuadrados, int AnioConstruccion, decimal ValorContenido);

public record Vehiculo(string Matricula, string Marca, string Modelo, int Anio, decimal Valor, int EdadConductor);
