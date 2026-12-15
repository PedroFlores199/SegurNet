using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;
using SegurNet.Api.Infraestructura;
using SegurNet.Application;
using SegurNet.Application.Comun;
using SegurNet.Infrastructure;
using SegurNet.Infrastructure.Identidad;
using SegurNet.Infrastructure.Persistencia;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

// Registros: consola y un fichero por día en logs/.
builder.Services.AddSerilog((servicios, log) => log
    .ReadFrom.Configuration(builder.Configuration)
    .ReadFrom.Services(servicios)
    .Enrich.FromLogContext()
    .WriteTo.Console()
    .WriteTo.File("logs/segurnet-.log", rollingInterval: RollingInterval.Day, retainedFileCountLimit: 14));

builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IUsuarioActual, UsuarioActual>();

builder.Services.AddRouting(o => o.LowercaseUrls = true);
builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ManejadorErrores>();
builder.Services.AddOpenApi(o => o.AddDocumentTransformer<EsquemaBearer>());

// Autenticación (¿quién eres?) con JWT y autorización (¿qué puedes hacer?) con roles y políticas.
var jwt = builder.Configuration.GetSection("Jwt").Get<OpcionesJwt>() ?? new OpcionesJwt();
if (jwt.Clave.Length < 32)
    throw new InvalidOperationException("Falta Jwt:Clave en la configuración (mínimo 32 caracteres).");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.MapInboundClaims = false;
        o.TokenValidationParameters = new()
        {
            ValidIssuer = jwt.Emisor,
            ValidAudience = jwt.Audiencia,
            IssuerSigningKey = GeneradorJwt.ClaveDeFirma(jwt.Clave),
            NameClaimType = ClaimsSegurNet.Nombre,
            RoleClaimType = ClaimsSegurNet.Rol,
            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });

builder.Services.AddAuthorizationBuilder()
    // Todo pide haber iniciado sesión salvo lo marcado con [AllowAnonymous].
    .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
    .AddPolicy(Politicas.Gestion, p => p.RequireRole(Roles.Administrador, Roles.Agente))
    .AddPolicy(Politicas.Peritaje, p => p.RequireRole(Roles.Administrador, Roles.Perito))
    .AddPolicy(Politicas.SoloAdministrador, p => p.RequireRole(Roles.Administrador))
    .AddPolicy(Politicas.AbrirSiniestros, p => p.RequireRole(Roles.Administrador, Roles.Agente, Roles.Cliente))
    .AddPolicy(Politicas.PagarRecibos, p => p.RequireRole(Roles.Administrador, Roles.Agente, Roles.Cliente));

// Como mucho 10 intentos de inicio de sesión por minuto y dirección IP.
var intentosLogin = builder.Configuration.GetValue("Seguridad:IntentosLoginPorMinuto", 10);
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("login", http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "desconocida",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = intentosLogin, Window = TimeSpan.FromMinutes(1) }));
});

builder.Services.AddHealthChecks().AddDbContextCheck<SegurNetDbContext>("sqlserver");

var app = builder.Build();

app.UseSerilogRequestLogging();
app.UseExceptionHandler();
app.UseStatusCodePages();

app.MapOpenApi().AllowAnonymous();
app.MapScalarApiReference("/docs", o => o
        .WithTitle("SegurNet API")
        .AddPreferredSecuritySchemes("Bearer"))
    .AllowAnonymous();
app.MapGet("/", () => Results.Redirect("/docs")).AllowAnonymous().ExcludeFromDescription();

app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health").AllowAnonymous();

if (!EF.IsDesignTime && app.Configuration.GetValue("BaseDeDatos:PrepararAlArrancar", true))
    await PrepararBaseDeDatosAsync(app);

app.Run();

// Aplica las migraciones y crea los datos de arranque. SQL Server en Docker tarda unos segundos
// en aceptar conexiones, así que se reintenta durante un minuto.
static async Task PrepararBaseDeDatosAsync(WebApplication app)
{
    for (var intento = 1; ; intento++)
    {
        try
        {
            await using var scope = app.Services.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<SegurNetDbContext>().Database.MigrateAsync();
            await scope.ServiceProvider.GetRequiredService<Semilla>()
                .InicializarAsync(app.Configuration.GetValue("BaseDeDatos:DatosDemo", true));
            return;
        }
        catch (SqlException ex) when (intento < 30)
        {
            app.Logger.LogWarning("SQL Server todavía no responde ({Mensaje}); reintento {Intento}/30", ex.Message, intento);
            await Task.Delay(TimeSpan.FromSeconds(2));
        }
    }
}

public partial class Program;
