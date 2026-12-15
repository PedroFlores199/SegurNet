using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using SegurNet.Application.Comun;

namespace SegurNet.Infrastructure.Persistencia;

/// <summary>
/// Numeración sin huecos ni repetidos con una tabla de contadores.
///
/// El MERGE suma 1 al contador de la serie (o lo crea a 1) y devuelve el número, todo en una sola
/// sentencia. UPDLOCK + HOLDLOCK hacen que la fila quede bloqueada hasta que termine la transacción:
/// si otro agente emite a la vez, espera a que la primera transacción acabe y coge el siguiente.
/// Como el contador se actualiza en la misma transacción que guarda la póliza, si la emisión falla
/// se deshace también el contador y el número no se pierde (por eso no sirve una SEQUENCE de SQL Server,
/// que no vuelve atrás y dejaría huecos).
/// </summary>
public class Numerador(SegurNetDbContext db) : INumerador
{
    private const string Sql = """
        MERGE Contadores WITH (UPDLOCK, HOLDLOCK) AS destino
        USING (SELECT @serie AS Serie) AS origen ON destino.Serie = origen.Serie
        WHEN MATCHED THEN UPDATE SET Ultimo = destino.Ultimo + 1
        WHEN NOT MATCHED THEN INSERT (Serie, Ultimo) VALUES (origen.Serie, 1)
        OUTPUT inserted.Ultimo;
        """;

    public async Task<int> SiguienteAsync(string serie, CancellationToken ct = default)
    {
        var transaccion = db.Database.CurrentTransaction
            ?? throw new InvalidOperationException("El número se tiene que pedir dentro de una transacción.");

        var conexion = db.Database.GetDbConnection();
        await using var comando = conexion.CreateCommand();
        comando.Transaction = transaccion.GetDbTransaction();
        comando.CommandText = Sql;

        var parametro = comando.CreateParameter();
        parametro.ParameterName = "@serie";
        parametro.Value = serie;
        comando.Parameters.Add(parametro);

        return Convert.ToInt32(await comando.ExecuteScalarAsync(ct));
    }
}
