namespace SegurNet.Domain.Productos;

public enum TipoProducto
{
    Hogar,
    Auto
}

public class Producto
{
    private Producto() { }

    public Producto(TipoProducto tipo, string nombre, decimal primaBase)
    {
        Tipo = tipo;
        Actualizar(nombre, primaBase, activo: true);
    }

    public int Id { get; private set; }
    public TipoProducto Tipo { get; private set; }
    public string Nombre { get; private set; } = "";
    public decimal PrimaBase { get; private set; }
    public bool Activo { get; private set; }

    /// <summary>Prefijo de la numeración de sus pólizas: HOG-2026-000001, AUT-2026-000001…</summary>
    public string Prefijo => Tipo == TipoProducto.Hogar ? "HOG" : "AUT";

    public void Actualizar(string nombre, decimal primaBase, bool activo)
    {
        Nombre = nombre.Trim();
        PrimaBase = primaBase;
        Activo = activo;
    }
}
