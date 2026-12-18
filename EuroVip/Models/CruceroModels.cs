using System.ComponentModel.DataAnnotations;

namespace EuroVip.Models
{
    // ======================= CRUCEROS (Eurovip.crucero* — documento Database/esquema-cruceros.md) =======================

    public static class CruceroValores
    {
        /// <summary>Categorías de cabina (CHECK de crucero_cabina_tipo) y su texto.</summary>
        public static readonly Dictionary<string, string> CategoriasCabina = new()
        {
            ["INTERIOR"] = "Interior", ["EXTERIOR"] = "Exterior (vista al mar)", ["BALCON"] = "Balcón", ["SUITE"] = "Suite"
        };
    }

    // ---------- Catálogos ----------
    public class CruceroNaviera
    {
        public int Id_Naviera { get; set; }
        [Required(ErrorMessage = "Escribe el nombre de la naviera"), StringLength(100)] public string Nombre { get; set; } = "";
        [StringLength(500)] public string? Logo { get; set; }
        public bool Activo { get; set; } = true;
        public int Barcos { get; set; }
    }

    public class CruceroBarco
    {
        public int Id_Barco { get; set; }
        [Range(1, int.MaxValue, ErrorMessage = "Elige la naviera")] public int Id_Naviera { get; set; }
        public string? Naviera { get; set; }
        [Required(ErrorMessage = "Escribe el nombre del barco"), StringLength(100)] public string Nombre { get; set; } = "";
        public string? Descripcion { get; set; }
        [StringLength(500)] public string? Imagen { get; set; }
        public bool Activo { get; set; } = true;
        public int Cruceros { get; set; }
    }

    public class CruceroCategoria
    {
        public int Id_Categoria { get; set; }
        [Required(ErrorMessage = "Escribe el nombre de la categoría"), StringLength(100)] public string Nombre { get; set; } = "";
        [StringLength(300)] public string? Descripcion { get; set; }
        [StringLength(500)] public string? Imagen { get; set; }
        public short Orden { get; set; } = 1;
        public bool Activo { get; set; } = true;
        public int Cruceros { get; set; }
    }

    // ---------- Lista ----------
    public class CruceroLista
    {
        public int Id_Crucero { get; set; }
        public string Titulo { get; set; } = "";
        public string? Codigo { get; set; }
        /// <summary>Código interno (FASE 38) y moneda de los precios.</summary>
        public string? Codigo_Interno { get; set; }
        public string? Id_Proveedor { get; set; }
        public string? Proveedor { get; set; }
        public string Id_Moneda { get; set; } = "DOP";
        public int? Id_Barco { get; set; }
        public string? Barco { get; set; }
        public int? Id_Naviera { get; set; }
        public string? Naviera { get; set; }
        public string? Naviera_Logo { get; set; }
        public short? Noches { get; set; }
        public string? Puerto_Salida { get; set; }
        public string? Puerto_Llegada { get; set; }
        public bool Activo { get; set; }
        public string? Itinerario { get; set; }
        public int Salidas { get; set; }
        public int Salidas_Futuras { get; set; }
        public DateTime? Proxima_Salida { get; set; }
        public decimal? Desde_Pp { get; set; }
        public decimal? Interior_Pp { get; set; }
        public decimal? Exterior_Pp { get; set; }
        public decimal? Balcon_Pp { get; set; }
        public decimal? Suite_Pp { get; set; }
        public string? Categorias { get; set; }
        public string? Ids_Categoria { get; set; }
        public int Cabinas { get; set; }
        public int Actividades { get; set; }
        public string? Usuario { get; set; }
        public DateTime? Fecha_Modificacion { get; set; }
        public DateTime Fecha_Alta { get; set; }
        /// <summary>Portada (Eurovip.multimedia, tipo CRUCERO).</summary>
        public string? Imagen { get; set; }
        public short? Peso { get; set; }
        public decimal? Precio_Proveedor { get; set; }
        /// <summary>Cuántos PDF tiene (FASE 30).</summary>
        public int Pdfs { get; set; }
    }

    /// <summary>PDF de un crucero (Eurovip.crucero_pdf, FASE 30). Ruta relativa a la carpeta PDF; Url = la que ve el cliente.</summary>
    public class CruceroPdf
    {
        public int Id_Pdf { get; set; }
        public int Id_Crucero { get; set; }
        public string Titulo { get; set; } = "";
        public string Ruta { get; set; } = "";
        public int Bytes { get; set; }
        public short Orden { get; set; }
        public string? Usuario { get; set; }
        public DateTime Fecha_Alta { get; set; }
        public string? Url { get; set; }
        public string? Local { get; set; }
    }

    // ---------- Crucero completo (lo que carga y guarda el editor) ----------
    // Las partes que se relacionan entre sí (salidas, tarifas, tipos de cabina, cubiertas) llevan una "Clave" de texto que pone
    // la pantalla: al guardar se reemplazan todas las filas hijas y se vuelven a enlazar por esa clave.
    // Solo el título es obligatorio (pedido de la usuaria: "que casi todo sea opcional"); lo vacío se limpia al guardar.
    public class CruceroDto
    {
        /// <summary>CAMBIO 149: «¿Para qué web es?» (null o sin tocar en una edición = no se cambia).</summary>
        public DestinoSeleccion? Destinos { get; set; }

        public int? Id_Crucero { get; set; }

        [Required(ErrorMessage = "Escribe el título del crucero"), StringLength(200, ErrorMessage = "Máximo 200 caracteres")]
        public string Titulo { get; set; } = "";
        [StringLength(300)] public string? Subtitulo { get; set; }
        public int? Id_Barco { get; set; }
        /// <summary>Naviera y barco escritos a mano: si no existen se crean al guardar (no hace falta ir a Catálogos antes).</summary>
        [StringLength(100)] public string? Naviera_Nombre { get; set; }
        [StringLength(100)] public string? Barco_Nombre { get; set; }
        [StringLength(100)] public string? Puerto_Salida { get; set; }
        [StringLength(100)] public string? Puerto_Llegada { get; set; }
        [Range(1, 180, ErrorMessage = "Noches: de 1 a 180")] public short? Noches { get; set; }
        [StringLength(50)] public string? Codigo { get; set; }
        /// <summary>Código interno (FASE 38): letras y números, único entre todos los productos. «Codigo» es el ID del proveedor.</summary>
        [StringLength(30, ErrorMessage = "El código interno admite como máximo 30 caracteres")] public string? Codigo_Interno { get; set; }
        /// <summary>Proveedor de donde sale el crucero (CAMBIO 129, Eurovip.proveedor). Opcional.</summary>
        [StringLength(10)] public string? Id_Proveedor { get; set; }
        /// <summary>Moneda de todos los precios del crucero (FASE 38), DOP por defecto.</summary>
        public string Id_Moneda { get; set; } = "DOP";
        public string? Descripcion { get; set; }
        public string? Incluye { get; set; }
        public string? No_Incluye { get; set; }
        // Información para el cliente (CAMBIO 130), opcional
        public string? Condiciones { get; set; }
        public string? Documentacion { get; set; }
        public string? Importante { get; set; }
        public string? Oferta_Especial { get; set; }
        [StringLength(150)] public string? Titulo_Seccion { get; set; }
        public bool Activo { get; set; } = true;
        /// <summary>Prioridad (FASE 29): 1 sale primero en la web, 2 segundo… null = sin prioridad (por precio).</summary>
        [Range(1, 999, ErrorMessage = "La prioridad va de 1 a 999")] public short? Peso { get; set; }
        /// <summary>Precio del proveedor en su web (informativo: nuestro precio no cambia).</summary>
        [Range(0, 100_000_000, ErrorMessage = "El precio del proveedor tiene que ser 0 o más")] public decimal? Precio_Proveedor { get; set; }
        /// <summary>
        /// Tasas por persona (20/11/2026): el precio que escribe la persona es el PRECIO BASE y el precio web (Eurovip.crucero_precio.precio_pp) es
        /// precio base + tasas. Aquí solo va la tasa; «Precio_Pp» de cada precio ya viene sumado. null = sin tasas.
        /// </summary>
        [Range(0, 10_000_000, ErrorMessage = "Las tasas tienen que ser 0 o más")] public decimal? Tasas { get; set; }
        /// <summary>Solo lectura: false mientras la base de datos no tenga la columna Eurovip.crucero.tasas (Database/cruceros-tasas.sql); entonces la pantalla no muestra las tasas.</summary>
        public bool Tasas_Disponible { get; set; }
        public List<int> Categorias { get; set; } = new();
        /// <summary>Categorías nuevas escritas en el editor (se crean al guardar).</summary>
        public List<string> Categorias_Nuevas { get; set; } = new();

        public List<CruceroDiaDto> Itinerario { get; set; } = new();
        public List<CruceroSeccionDto> Secciones { get; set; } = new();
        public List<CruceroCubiertaDto> Cubiertas { get; set; } = new();
        public List<CruceroCabinaTipoDto> Cabinas { get; set; } = new();
        public List<CruceroSalidaDto> Salidas { get; set; } = new();
        public List<CruceroTarifaDto> Tarifas { get; set; } = new();
        public List<CruceroPrecioDto> Precios { get; set; } = new();
        /// <summary>Destinos, puertos y paradas de la ruta con sus coordenadas (para el mapa).</summary>
        public List<CruceroParadaDto> Paradas { get; set; } = new();

        // Solo lectura (para la pantalla)
        public string? Usuario { get; set; }
        public DateTime? Fecha_Alta { get; set; }
        public DateTime? Fecha_Modificacion { get; set; }
    }

    public class CruceroDiaDto
    {
        public short Dia { get; set; }
        [StringLength(150)] public string? Puerto { get; set; }
        public bool En_Navegacion { get; set; }
        /// <summary>"HH:mm" o vacío.</summary>
        public string? Hora_Llegada { get; set; }
        public string? Hora_Salida { get; set; }
        public string? Descripcion { get; set; }
        [StringLength(500)] public string? Imagen { get; set; }
    }

    public class CruceroSeccionDto
    {
        [StringLength(100)] public string? Titulo { get; set; }
        public List<CruceroActividadDto> Actividades { get; set; } = new();
    }

    public class CruceroActividadDto
    {
        [StringLength(150)] public string? Titulo { get; set; }
        public string? Descripcion { get; set; }
        [StringLength(500)] public string? Imagen { get; set; }
    }

    public class CruceroCubiertaDto
    {
        public short Numero { get; set; }
        [StringLength(100)] public string? Nombre { get; set; }
        [StringLength(500)] public string? Plano { get; set; }
    }

    public class CruceroCabinaTipoDto
    {
        public string Clave { get; set; } = "";
        public string Categoria { get; set; } = "INTERIOR";
        [StringLength(20)] public string? Codigo { get; set; }
        [StringLength(150)] public string? Nombre { get; set; }
        public string? Descripcion { get; set; }
        public byte? Capacidad_Min { get; set; }
        public byte? Capacidad_Max { get; set; }
        public decimal? Metros { get; set; }
        [StringLength(500)] public string? Imagen { get; set; }
        public bool Permite_Garantizada { get; set; } = true;
        public List<CruceroCabinaDto> Cabinas { get; set; } = new();
    }

    public class CruceroCabinaDto
    {
        [StringLength(10)] public string? Numero { get; set; }
        /// <summary>Número de la cubierta (de la lista Cubiertas) o null.</summary>
        public short? Cubierta { get; set; }
        public bool Disponible { get; set; } = true;
    }

    public class CruceroSalidaDto
    {
        public string Clave { get; set; } = "";
        public DateTime Fecha { get; set; }
        public bool Activo { get; set; } = true;
    }

    public class CruceroTarifaDto
    {
        public string Clave { get; set; } = "";
        [StringLength(50)] public string? Codigo { get; set; }
        [StringLength(100)] public string? Nombre { get; set; }
        [StringLength(300)] public string? Descripcion { get; set; }
    }

    /// <summary>Parada de la ruta del crucero (Eurovip.crucero_parada): PUERTO, DESTINO o PARADA, con latitud y longitud.</summary>
    public class CruceroParadaDto
    {
        [StringLength(150)] public string? Nombre { get; set; }
        public string Tipo { get; set; } = "PUERTO";
        public short? Dia { get; set; }
        public decimal? Latitud { get; set; }
        public decimal? Longitud { get; set; }
        [StringLength(500)] public string? Descripcion { get; set; }
    }

    public class CruceroPrecioDto
    {
        public string Salida { get; set; } = "";
        public string Tarifa { get; set; } = "";
        public string Cabina { get; set; } = "";
        public decimal Precio_Pp { get; set; }
    }
}
