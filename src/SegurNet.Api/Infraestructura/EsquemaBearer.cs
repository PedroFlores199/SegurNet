using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace SegurNet.Api.Infraestructura;

/// <summary>Añade al documento OpenAPI el inicio de sesión con JWT, para poder probar la API desde Scalar.</summary>
public class EsquemaBearer : IOpenApiDocumentTransformer
{
    public Task TransformAsync(OpenApiDocument documento, OpenApiDocumentTransformerContext contexto, CancellationToken ct)
    {
        documento.Info.Title = "SegurNet API";
        documento.Info.Description = "Gestión de seguros: clientes, pólizas de hogar y auto, recibos y siniestros. " +
            "Primero POST /api/auth/login (por ejemplo, agente@segurnet.dev / Demo1234!) y pega el token en «Authentication».";

        documento.Components ??= new OpenApiComponents();
        documento.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        documento.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "El token que devuelve POST /api/auth/login"
        };

        documento.Security ??= [];
        documento.Security.Add(new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference("Bearer", documento)] = []
        });
        return Task.CompletedTask;
    }
}
