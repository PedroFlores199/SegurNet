using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SegurNet.Application.Comun;
using SegurNet.Application.Polizas;
using SegurNet.Domain.Polizas;

namespace SegurNet.Infrastructure.Pdf;

/// <summary>El certificado de la póliza en PDF, con QuestPDF (licencia Community).</summary>
public class GeneradorPdfPoliza : IGeneradorPdfPoliza
{
    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");
    private const string Morado = "#4F2BD9";

    public byte[] Generar(PolizaDetalleDto p) =>
        Document.Create(doc => doc.Page(pagina =>
        {
            pagina.Size(PageSizes.A4);
            pagina.Margin(40);
            pagina.DefaultTextStyle(t => t.FontSize(10).FontColor(Colors.Grey.Darken4));

            pagina.Header().Column(c =>
            {
                c.Item().Row(r =>
                {
                    r.RelativeItem().Text("SegurNet").FontSize(22).Bold().FontColor(Morado);
                    r.RelativeItem().AlignRight().Column(d =>
                    {
                        d.Item().AlignRight().Text($"Póliza {p.Numero}").FontSize(14).Bold();
                        d.Item().AlignRight().Text($"{p.Producto} · {p.Estado}");
                    });
                });
                c.Item().PaddingTop(6).LineHorizontal(2).LineColor(Morado);
            });

            pagina.Content().PaddingTop(16).Column(c =>
            {
                c.Spacing(14);

                c.Item().Element(e => Seccion(e, "Tomador", t =>
                {
                    Fila(t, "Nombre", p.Cliente);
                    Fila(t, "DNI", p.DniCliente);
                    Fila(t, "Dirección", p.DireccionCliente);
                    Fila(t, "Correo", p.EmailCliente);
                }));

                c.Item().Element(e => Seccion(e, "Condiciones", t =>
                {
                    Fila(t, "Periodo", $"del {p.FechaInicio:dd/MM/yyyy} al {p.FechaFin:dd/MM/yyyy}");
                    Fila(t, "Fecha de emisión", p.FechaEmision?.ToString("dd/MM/yyyy") ?? "—");
                    Fila(t, "Forma de pago", p.FormaPago == FormaPago.Trimestral ? "Trimestral (4 recibos)" : "Anual (1 recibo)");
                    Fila(t, "Prima anual", Euros(p.PrimaAnual));
                    Fila(t, "Valor asegurado", Euros(p.ValorAsegurado));
                }));

                if (p.Vivienda is { } v)
                    c.Item().Element(e => Seccion(e, "Vivienda asegurada", t =>
                    {
                        Fila(t, "Dirección", v.Direccion);
                        Fila(t, "Superficie", $"{v.MetrosCuadrados} m²");
                        Fila(t, "Año de construcción", v.AnioConstruccion.ToString());
                        Fila(t, "Valor del contenido", Euros(v.ValorContenido));
                    }));

                if (p.Vehiculo is { } h)
                    c.Item().Element(e => Seccion(e, "Vehículo asegurado", t =>
                    {
                        Fila(t, "Matrícula", h.Matricula);
                        Fila(t, "Vehículo", $"{h.Marca} {h.Modelo} ({h.Anio})");
                        Fila(t, "Valor", Euros(h.Valor));
                        Fila(t, "Edad del conductor principal", $"{h.EdadConductor} años");
                    }));

                c.Item().Text("Recibos").FontSize(12).Bold().FontColor(Morado);
                c.Item().Table(t =>
                {
                    t.ColumnsDefinition(col =>
                    {
                        col.RelativeColumn(3);
                        col.RelativeColumn(2);
                        col.RelativeColumn(2);
                        col.RelativeColumn(2);
                    });
                    t.Header(h =>
                    {
                        foreach (var titulo in new[] { "Recibo", "Vencimiento", "Estado" })
                            h.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten1).PaddingBottom(4).Text(titulo).Bold();
                        h.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten1).PaddingBottom(4).AlignRight().Text("Importe").Bold();
                    });
                    foreach (var r in p.Recibos)
                    {
                        t.Cell().PaddingVertical(3).Text(r.Numero);
                        t.Cell().PaddingVertical(3).Text(r.FechaVencimiento.ToString("dd/MM/yyyy"));
                        t.Cell().PaddingVertical(3).Text(r.Estado.ToString());
                        t.Cell().PaddingVertical(3).AlignRight().Text(Euros(r.Importe));
                    }
                    t.Cell().ColumnSpan(3).BorderTop(1).BorderColor(Colors.Grey.Lighten1).PaddingTop(4).Text("Total").Bold();
                    t.Cell().BorderTop(1).BorderColor(Colors.Grey.Lighten1).PaddingTop(4).AlignRight().Text(Euros(p.Recibos.Sum(r => r.Importe))).Bold();
                });
            });

            pagina.Footer().AlignCenter().Text(t =>
            {
                t.DefaultTextStyle(s => s.FontSize(8).FontColor(Colors.Grey.Medium));
                t.Span("SegurNet · proyecto de demostración, sin validez contractual · página ");
                t.CurrentPageNumber();
            });
        })).GeneratePdf();

    private static void Seccion(IContainer contenedor, string titulo, Action<TableDescriptor> filas) =>
        contenedor.Column(c =>
        {
            c.Item().PaddingBottom(4).Text(titulo).FontSize(12).Bold().FontColor(Morado);
            c.Item().Table(t =>
            {
                t.ColumnsDefinition(col =>
                {
                    col.ConstantColumn(170);
                    col.RelativeColumn();
                });
                filas(t);
            });
        });

    private static void Fila(TableDescriptor t, string etiqueta, string valor)
    {
        t.Cell().PaddingVertical(2).Text(etiqueta).FontColor(Colors.Grey.Darken1);
        t.Cell().PaddingVertical(2).Text(valor);
    }

    private static string Euros(decimal importe) => importe.ToString("N2", Es) + " €";
}
