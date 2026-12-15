using System.Globalization;
using Microsoft.AspNetCore.Components.Authorization;
using SegurNet.Web.Components;
using SegurNet.Web.Servicios;

// Fechas y euros al estilo español (15/12/2026, 1.234,56 €).
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.GetCultureInfo("es-ES");

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// La web no toca la base de datos: todo lo pide a la API con el JWT del usuario.
builder.Services.AddScoped<ProveedorAutenticacion>();
builder.Services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<ProveedorAutenticacion>());
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddAuthorizationCore();
builder.Services.AddHttpClient<ApiSegurNet>(http =>
    http.BaseAddress = new Uri(builder.Configuration["Api:Url"] ?? "http://localhost:5080"));

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
