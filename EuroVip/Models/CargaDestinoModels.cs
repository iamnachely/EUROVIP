namespace EuroVip.Models
{
    /// <summary>
    /// CAMBIO 149 · Multiweb (16/12/2026): «¿Para qué web es?» de una carga. Viaja dentro del JSON de cada pantalla de carga
    /// (propiedad «destinos») y se guarda con Eurovip.spCargaDestinoGuardar. Sin nada marcado = la ven todas las webs.
    /// </summary>
    public class DestinoSeleccion
    {
        /// <summary>El usuario tocó el bloque. En una edición, si no lo tocó, se deja lo que la carga ya tenía.</summary>
        public bool Cambiado { get; set; }
        /// <summary>IDWeb que sí la ven (Eurovip.web).</summary>
        public List<int> Webs { get; set; } = new();
        /// <summary>Mercados que sí la ven (ES, DO, CO, EC, US, AR).</summary>
        public List<string> Mercados { get; set; } = new();
        /// <summary>IDWeb que no la ven aunque su mercado esté incluido.</summary>
        public List<int> ExcluirWebs { get; set; } = new();
        /// <summary>Mercados que no la ven.</summary>
        public List<string> ExcluirMercados { get; set; } = new();

        public bool Vacia => Webs.Count == 0 && Mercados.Count == 0 && ExcluirWebs.Count == 0 && ExcluirMercados.Count == 0;
    }

    /// <summary>Una web para la que se puede cargar (Eurovip.web: copia de VDTDESA.dbo.RelacionWeb con la marca y la empresa).</summary>
    public class WebCarga
    {
        public int Id_Web { get; set; }
        public string Nombre { get; set; } = "";
        /// <summary>EUROVIP, GRUPOVDT, MARCA_BLANCA u OTRA.</summary>
        public string Marca { get; set; } = "";
        public string? Mercado { get; set; }
        /// <summary>Empresa (EmpresaKronos de RelacionWeb).</summary>
        public int? Id_Empresa { get; set; }
        public bool Activo { get; set; }
        public int Orden { get; set; }
    }

    public class MercadoCarga
    {
        public string Codigo { get; set; } = "";
        public string Nombre { get; set; } = "";
    }

    /// <summary>Para qué webs puede cargar un usuario. Sin filas en Eurovip.usuario_web = todas (como hasta ahora).</summary>
    public class PermisoWebs
    {
        public bool Todas { get; set; } = true;
        public HashSet<int> Webs { get; set; } = new();
        public bool Puede(int idWeb) => Todas || Webs.Contains(idWeb);
    }

    /// <summary>Una fila de Eurovip.spCargaDestinoListar.</summary>
    public class DestinoFila
    {
        public int Id_Carga { get; set; }
        public string? Mercado { get; set; }
        public string? Mercado_Nombre { get; set; }
        public int? Id_Web { get; set; }
        public bool Excluir { get; set; }
        public string? Usuario_Alta { get; set; }
        public DateTime Fecha_Alta { get; set; }
    }

    /// <summary>Guardar «¿Quién la ve?» de una carga que ya existe (modal de los listados).</summary>
    public class DestinoGuardarDto
    {
        public string Tipo { get; set; } = "";
        public int Id { get; set; }
        /// <summary>Varias cargas a la vez (p. ej. las seleccionadas en Consultar ofertas). Se suma a Id.</summary>
        public List<int> Ids { get; set; } = new();
        public DestinoSeleccion Destinos { get; set; } = new();
    }

    /// <summary>Webs que puede cargar un usuario (pantalla Usuarios). Todas = sin límite.</summary>
    public class UsuarioWebsDto
    {
        public string Usuario { get; set; } = "";
        public bool Todas { get; set; } = true;
        public List<int> Webs { get; set; } = new();
    }
}
