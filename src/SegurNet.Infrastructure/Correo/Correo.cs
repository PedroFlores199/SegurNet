using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MimeKit;
using SegurNet.Application.Comun;

namespace SegurNet.Infrastructure.Correo;

public class OpcionesCorreo
{
    /// <summary>Servidor SMTP. En desarrollo, Mailpit (localhost:1025). Si está vacío, los correos se guardan en ficheros.</summary>
    public string? Host { get; set; }
    public int Puerto { get; set; } = 1025;
    public string Remitente { get; set; } = "avisos@segurnet.dev";
    public string CarpetaFicheros { get; set; } = "correos";
}

public class EnviadorCorreoSmtp(IOptions<OpcionesCorreo> opciones, ILogger<EnviadorCorreoSmtp> logger) : IEnviadorCorreo
{
    public async Task EnviarAsync(string para, string asunto, string cuerpo, CancellationToken ct = default)
    {
        var o = opciones.Value;
        var mensaje = new MimeMessage();
        mensaje.From.Add(new MailboxAddress("SegurNet", o.Remitente));
        mensaje.To.Add(MailboxAddress.Parse(para));
        mensaje.Subject = asunto;
        mensaje.Body = new TextPart("plain") { Text = cuerpo };

        using var cliente = new SmtpClient();
        await cliente.ConnectAsync(o.Host!, o.Puerto, SecureSocketOptions.None, ct);
        await cliente.SendAsync(new SendRequest(mensaje), ct);
        await cliente.DisconnectAsync(true, ct);
        logger.LogInformation("Correo enviado a {Para}: {Asunto}", para, asunto);
    }
}

public class EnviadorCorreoFichero(IOptions<OpcionesCorreo> opciones, TimeProvider reloj, ILogger<EnviadorCorreoFichero> logger) : IEnviadorCorreo
{
    public async Task EnviarAsync(string para, string asunto, string cuerpo, CancellationToken ct = default)
    {
        var carpeta = opciones.Value.CarpetaFicheros;
        Directory.CreateDirectory(carpeta);
        var fichero = Path.Combine(carpeta, $"{reloj.GetUtcNow():yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(fichero, $"Para: {para}\nAsunto: {asunto}\n\n{cuerpo}\n", ct);
        logger.LogInformation("Correo para {Para} guardado en {Fichero}", para, fichero);
    }
}
