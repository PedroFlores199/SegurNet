using System.Net;
using System.Net.Http.Json;
using SegurNet.Application.Clientes;
using SegurNet.Application.Comun;
using SegurNet.Application.Usuarios;

namespace SegurNet.Api.Tests;

[Collection(nameof(ColeccionApi))]
public class ClientesYPermisosTests(FabricaApi api)
{
    [Fact]
    public async Task Sin_token_responde_401_con_ProblemDetails()
    {
        var respuesta = await api.CreateClient().GetAsync("/api/polizas");
        await respuesta.ProblemaAsync(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Contrasena_mal_responde_401()
    {
        var respuesta = await api.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(Ayudas.Agente, "otra"));
        var problema = await respuesta.ProblemaAsync(HttpStatusCode.Unauthorized);
        Assert.Contains("contraseña", problema.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Alta_de_cliente_con_dni_mal_responde_400_con_el_motivo()
    {
        var agente = await api.ComoAsync(Ayudas.Agente);

        var respuesta = await agente.PostAsJsonAsync("/api/clientes", Ayudas.Cliente(dni: "12345678A"), FabricaApi.Json);

        var problema = await respuesta.ProblemaAsync(HttpStatusCode.BadRequest);
        Assert.Contains("DNI", problema.GetProperty("errors").GetProperty("Dni")[0].GetString());
    }

    [Fact]
    public async Task Dni_repetido_responde_409()
    {
        var agente = await api.ComoAsync(Ayudas.Agente);
        var dni = Ayudas.DniNuevo();
        (await agente.PostAsJsonAsync("/api/clientes", Ayudas.Cliente(dni), FabricaApi.Json)).EnsureSuccessStatusCode();

        var respuesta = await agente.PostAsJsonAsync("/api/clientes", Ayudas.Cliente(dni), FabricaApi.Json);
        await respuesta.ProblemaAsync(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Un_cliente_ve_su_ficha_pero_no_la_de_otro_cliente()
    {
        var agente = await api.ComoAsync(Ayudas.Agente);
        var admin = await api.ComoAsync(Ayudas.Admin);
        var suyo = await agente.CrearClienteAsync();
        var otro = await agente.CrearClienteAsync();
        var email = $"cliente{Guid.NewGuid():N}@ejemplo.es";
        await admin.CrearUsuarioClienteAsync(suyo.Id, email);

        var cliente = await api.ComoAsync(email);

        (await cliente.GetAsync($"/api/clientes/{suyo.Id}")).EnsureSuccessStatusCode();
        await (await cliente.GetAsync($"/api/clientes/{otro.Id}")).ProblemaAsync(HttpStatusCode.Forbidden);
        // Y tampoco puede usar el listado ni dar de alta clientes (eso es de agentes y administradores).
        await (await cliente.GetAsync("/api/clientes")).ProblemaAsync(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Un_agente_solo_ve_sus_clientes()
    {
        var agente = await api.ComoAsync(Ayudas.Agente);
        var agente2 = await api.ComoAsync(Ayudas.Agente2);
        var deAgente2 = await agente2.CrearClienteAsync();

        await (await agente.GetAsync($"/api/clientes/{deAgente2.Id}")).ProblemaAsync(HttpStatusCode.Forbidden);

        var pagina = await (await agente.GetAsync($"/api/clientes?dni={deAgente2.Dni}")).LeerAsync<Pagina<ClienteResumenDto>>();
        Assert.Empty(pagina.Elementos);
    }

    [Fact]
    public async Task Listado_con_paginacion_y_filtro()
    {
        var agente = await api.ComoAsync(Ayudas.Agente);
        for (var i = 0; i < 3; i++) await agente.CrearClienteAsync();

        var pagina = await (await agente.GetAsync("/api/clientes?nombre=Prueba&tamanoPagina=2&pagina=1&orden=dni"))
            .LeerAsync<Pagina<ClienteResumenDto>>();

        Assert.Equal(2, pagina.Elementos.Count);
        Assert.True(pagina.Total >= 3);
        Assert.True(string.CompareOrdinal(pagina.Elementos[0].Dni, pagina.Elementos[1].Dni) < 0);
    }

    [Fact]
    public async Task Un_perito_no_puede_emitir_polizas()
    {
        var perito = await api.ComoAsync(Ayudas.Perito);
        await (await perito.PostAsync("/api/polizas/1/emitir", null)).ProblemaAsync(HttpStatusCode.Forbidden);
    }
}
