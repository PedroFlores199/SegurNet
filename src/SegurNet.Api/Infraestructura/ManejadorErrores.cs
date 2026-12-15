using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SegurNet.Application.Comun;
using SegurNet.Domain.Comun;

namespace SegurNet.Api.Infraestructura;

/// <summary>
/// Convierte las excepciones en respuestas ProblemDetails con el código que toca.
/// Así los controladores no llevan try/catch: el dominio y los casos de uso lanzan y aquí se traduce.
/// </summary>
public class ManejadorErrores(IProblemDetailsService problemDetails, ILogger<ManejadorErrores> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception excepcion, CancellationToken ct)
    {
        ProblemDetails detalle = excepcion switch
        {
            ValidationException v => new ValidationProblemDetails(
                v.Errors.GroupBy(e => e.PropertyName).ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).Distinct().ToArray()))
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Hay datos que no son válidos.",
                Detail = string.Join(" ", v.Errors.Select(e => e.ErrorMessage).Distinct())
            },
            ReglaNegocioException => Problema(StatusCodes.Status400BadRequest, "No se cumple una regla del negocio.", excepcion.Message),
            NoEncontradoException => Problema(StatusCodes.Status404NotFound, "No encontrado.", excepcion.Message),
            ProhibidoException => Problema(StatusCodes.Status403Forbidden, "Sin permiso.", excepcion.Message),
            TransicionNoPermitidaException => Problema(StatusCodes.Status409Conflict, "Cambio de estado no permitido.", excepcion.Message),
            ConflictoException => Problema(StatusCodes.Status409Conflict, "Conflicto.", excepcion.Message),
            DbUpdateConcurrencyException => Problema(StatusCodes.Status409Conflict, "Otra persona ha modificado estos datos.",
                "Alguien ha guardado cambios mientras tanto. Vuelve a cargar y repite la operación."),
            DbUpdateException { InnerException: SqlException { Number: 2601 or 2627 } } =>
                Problema(StatusCodes.Status409Conflict, "Datos repetidos.", "Ya existe un registro con esos datos (DNI, matrícula o número)."),
            _ => Problema(StatusCodes.Status500InternalServerError, "Error interno.", "Ha ocurrido un error inesperado.")
        };

        if (detalle.Status >= 500)
            logger.LogError(excepcion, "Error no controlado en {Metodo} {Ruta}", http.Request.Method, http.Request.Path);
        else
            logger.LogInformation("Petición rechazada ({Codigo}): {Mensaje}", detalle.Status, excepcion.Message);

        http.Response.StatusCode = detalle.Status!.Value;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            ProblemDetails = detalle,
            Exception = excepcion
        });
    }

    private static ProblemDetails Problema(int codigo, string titulo, string detalle) =>
        new() { Status = codigo, Title = titulo, Detail = detalle };
}
