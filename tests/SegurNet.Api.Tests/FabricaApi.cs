using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SegurNet.Application.Usuarios;
using Testcontainers.MsSql;

namespace SegurNet.Api.Tests;

/// <summary>
/// Arranca un SQL Server de verdad en Docker (Testcontainers) y la API entera en memoria contra él.
/// Una base de datos en memoria no serviría: no tiene transacciones ni bloqueos como SQL Server,
/// ni rowversion, ni índices únicos filtrados, que es justo lo que hay que probar.
/// El reloj es falso (RelojDePruebas) para poder adelantar días y probar la tarea nocturna.
/// </summary>
public class FabricaApi : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string Contrasena = "Demo1234!";

    private readonly MsSqlContainer _sqlServer = new MsSqlBuilder("mcr.microsoft.com/mssql/server:2022-latest").Build();

    public RelojDePruebas Reloj { get; } = new();

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    public async Task InitializeAsync()
    {
        await _sqlServer.StartAsync();
        _ = Server; // arranca la API: aplica las migraciones y crea usuarios y productos
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _sqlServer.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:SegurNet", _sqlServer.GetConnectionString().Replace("Database=master", "Database=SegurNetPruebas"));
        builder.UseSetting("Jwt:Clave", "clave-de-las-pruebas-de-integracion-0123456789");
        builder.UseSetting("Tareas:Activa", "false");
        builder.UseSetting("Seguridad:IntentosLoginPorMinuto", "100000");
        builder.UseSetting("BaseDeDatos:DatosDemo", "false");
        builder.UseSetting("Correo:Host", "");
        builder.UseSetting("Correo:CarpetaFicheros", Path.Combine(Path.GetTempPath(), "segurnet-pruebas-correos"));

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Reloj);
        });
    }

    public DateOnly Hoy => DateOnly.FromDateTime(Reloj.GetUtcNow().UtcDateTime);

    /// <summary>Cliente HTTP con la sesión iniciada como ese usuario.</summary>
    public async Task<HttpClient> ComoAsync(string email)
    {
        var http = CreateClient();
        var respuesta = await http.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, Contrasena));
        respuesta.EnsureSuccessStatusCode();
        var login = (await respuesta.Content.ReadFromJsonAsync<RespuestaLogin>(Json))!;
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        return http;
    }
}

[CollectionDefinition(nameof(ColeccionApi))]
public class ColeccionApi : ICollectionFixture<FabricaApi>;

/// <summary>Reloj que se puede adelantar y volver a poner en su sitio. Empieza el 1 de junio de 2026.</summary>
public class RelojDePruebas : TimeProvider
{
    public static readonly DateTimeOffset Inicio = new(2026, 6, 1, 8, 0, 0, TimeSpan.Zero);
    private DateTimeOffset _ahora = Inicio;

    public override DateTimeOffset GetUtcNow() => _ahora;
    public void Advance(TimeSpan tiempo) => _ahora += tiempo;
    public void Reiniciar() => _ahora = Inicio;
}
