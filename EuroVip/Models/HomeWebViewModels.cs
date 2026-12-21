using System.ComponentModel.DataAnnotations;

namespace EuroVip.Models
{
    // ======================= HOME DE LA WEB (Inicio + Carrusel) =======================

    /// <summary>Una tarjeta de la Home = una fila de [Eurovip].[inicio].</summary>
    public class HwTarjeta
    {
        public int Id { get; set; }
        public int Id_Servicio { get; set; }
        public string Tipo_Servicio { get; set; } = "";
        public short Id_Campanya { get; set; }
        public string? Campanya { get; set; }
        public string Id_Moneda { get; set; } = "";
        /// <summary>Código interno (FASE 38).</summary>
        public string? Codigo { get; set; }
        public string? Id_Proveedor { get; set; }
        public string? Proveedor { get; set; }
        public string Id_Pais_Origen { get; set; } = "";
        public string Origen { get; set; } = "";
        public string Id_PaisDestino { get; set; } = "";
        public string Id_Destino { get; set; } = "";
        public string? CaratulaDestino { get; set; }
        public string? Descripcion { get; set; }
        public decimal? PrecioWeb { get; set; }
        public int? Id_Contenedor { get; set; }
        public string? Contenedor { get; set; }
        public int? Posicion_Destino { get; set; }
        public bool Estado { get; set; }
        public int? Noches { get; set; }
        public string? Notas { get; set; }
        /// <summary>null = tarjeta manual (hotel); true/false = la oferta/circuito sigue a la venta.</summary>
        public bool? Vigente { get; set; }
        /// <summary>Portada del circuito (circuito.caratula) cuando la tarjeta es un circuito.</summary>
        public string? Caratula_Circuito { get; set; }
        /// <summary>Nombre del circuito cuando la tarjeta es un circuito (sus fotos e itinerario).</summary>
        public string? Nombre_Circuito { get; set; }
        /// <summary>URL de la imagen que se ve en la tarjeta (la calcula el controlador desde las carpetas del proyecto).</summary>
        public string? Imagen { get; set; }
        /// <summary>De quién es la foto que se cambia desde la tarjeta (Eurovip.multimedia): INICIO (la tarjeta), HOTEL o CIRCUITO.</summary>
        public string Foto_Tipo { get; set; } = "INICIO";
        public string Foto_Clave { get; set; } = "";
        public short? Peso { get; set; }
        public decimal? Precio_Proveedor { get; set; }
        // CAMBIO 152 · Home de una web (solo cuando se mira una web): ¿sale en esa web?, ¿enlaza otra oferta (la más barata de esa web)?
        public bool? Web_Visible { get; set; }
        public bool Web_Cambiada { get; set; }
        public int? Web_Id_Servicio { get; set; }
        public bool Web_Con_Cambios { get; set; }
    }

    public class HwContenedor
    {
        public int Id_Contenedor { get; set; }
        public string Nombre { get; set; } = "";
        public int Posicion { get; set; }
        public bool Estado { get; set; }
        /// <summary>FASE 29: la sección ordena sus tarjetas por prioridad (★) y después por precio, en vez del orden a mano.</summary>
        public bool Prioridad { get; set; }
        /// <summary>CAMBIO 152: sección creada solo para la web que se está mirando.</summary>
        public bool Propia { get; set; }
        public List<HwTarjeta> Tarjetas { get; set; } = new();
    }

    public class HwSlideDestino
    {
        public int Id { get; set; }
        public int Id_Carrusel { get; set; }
        public string Origen { get; set; } = "";
        public string Destino { get; set; } = "";
        public decimal Precio { get; set; }
        public int Id_Campanya { get; set; }
        public string? Regimen { get; set; }
    }

    /// <summary>Un slide = la fila formato 1 (web) de [Eurovip].[carrusel]; tablet (2) y móvil (3) comparten el nombre de archivo.</summary>
    public class HwSlide
    {
        public int Id_Carrusel { get; set; }
        public int Orden { get; set; }
        public string Orientacion { get; set; } = "H";
        public string Ruta { get; set; } = "";
        public bool Activo { get; set; }
        public string? Url { get; set; }
        public bool TieneTablet { get; set; }
        public bool TieneMovil { get; set; }
        /// <summary>Programación opcional: desde cuándo (null = ya) y hasta cuándo (null = sin fin) sale el slide. Sin ninguna de las dos es manual.</summary>
        public DateTime? Inicio { get; set; }
        public DateTime? Fin { get; set; }
        /// <summary>Hora de las imágenes del slide (?v=…): cambia al reemplazarlas, así el navegador no muestra la vieja de su caché.</summary>
        public string Version { get; set; } = "0";
        /// <summary>CAMBIO 152/153: web dueña del slide (null = Home general). Solo se lee si ya se corrió HOME_POR_WEB.</summary>
        public int? Id_Web { get; set; }
        public List<HwSlideDestino> Destinos { get; set; } = new();
    }

    /// <summary>Una imagen del slide (web, tablet o móvil) tal como está guardada: tamaño real, peso y fechas del archivo.</summary>
    public class HwImagenFicha
    {
        public string Dispositivo { get; set; } = "";
        public bool Existe { get; set; }
        public string? Url { get; set; }
        public int Ancho { get; set; }
        public int Alto { get; set; }
        public long Bytes { get; set; }
        public string? Formato { get; set; }
        public DateTime? Subida { get; set; }
        public DateTime? Modificada { get; set; }
    }

    /// <summary>Un cambio hecho al slide (de la auditoría): quién, cuándo y qué.</summary>
    public class HwCambioSlide
    {
        public DateTime Fecha { get; set; }
        public string Usuario { get; set; } = "";
        public string Que { get; set; } = "";
        public List<string> Detalle { get; set; } = new();
    }

    public class HwImagenes
    {
        public string Web { get; set; } = "";
        public string Tablet { get; set; } = "";
        public string Movil { get; set; } = "";
    }

    public class HwDatos
    {
        public List<HwContenedor> Contenedores { get; set; } = new();
        public List<HwTarjeta> SinContenedor { get; set; } = new();
        public List<HwSlide> Slides { get; set; } = new();
        /// <summary>Circuitos y destinos de ofertas que NO salen en la Home, con el motivo (para que el usuario lo vea).</summary>
        public List<HwFuera> Fuera { get; set; } = new();
        public HwImagenes Imagenes { get; set; } = new();
        /// <summary>CAMBIO 152: ¿la base ya admite una Home por web?, las webs y la que se está mirando (null = Home general).</summary>
        public bool PorWeb { get; set; }
        public List<EuroVip.Services.HomePorWeb.Web> Webs { get; set; } = new();
        public HwWeb? Web { get; set; }
    }

    /// <summary>Algo cargado que no aparece en la Home y por qué.</summary>
    public class HwWeb
    {
        public int Id_Web { get; set; }
        public string Nombre { get; set; } = "";
        public string? Mercado { get; set; }
        public bool Propia { get; set; }
    }

    public class HwFuera
    {
        public string Tipo { get; set; } = "";          // CIRCUITO · OFERTA
        public string Nombre { get; set; } = "";        // circuito o destino de las ofertas
        public string? Codigo { get; set; }             // código del circuito (para "Cargar salidas")
        public int Total { get; set; }                  // salidas/fechas activas
        public DateTime? Proxima { get; set; }          // primera salida desde mañana
        public DateTime? Ultima { get; set; }           // última salida activa
        public string Motivo { get; set; } = "";
        public string? Accion { get; set; }             // texto del botón
        public string? Url { get; set; }                // a dónde lleva el botón
    }

    // ---------- DTOs ----------
    public class HwOrdenDto
    {
        public int? Id_Contenedor { get; set; }
        public List<int> Ids { get; set; } = new();
        /// <summary>La tarjeta que se arrastró (en secciones con ★ prioridad se le pone el puesto donde se soltó).</summary>
        public int? Movida { get; set; }
    }

    public class HwContenedorDto
    {
        public int? Id_Contenedor { get; set; }
        [Required(ErrorMessage = "Escribe el nombre de la sección")] [StringLength(60, ErrorMessage = "Máximo 60 caracteres (cada emoji cuenta como 2)")]
        public string Nombre { get; set; } = "";
        public bool Estado { get; set; } = true;
        /// <summary>null = no se cambia (renombrar u ocultar no la tocan).</summary>
        public bool? Prioridad { get; set; }
    }

    public class HwTarjetaDto
    {
        public int? Id { get; set; }
        [Required] public string Tipo_Servicio { get; set; } = "OFERTA";
        [Range(1, short.MaxValue, ErrorMessage = "Elige la campaña")] public short Id_Campanya { get; set; }
        [Required(ErrorMessage = "Elige el país de origen")] public string Id_Pais_Origen { get; set; } = "ES";
        [Required(ErrorMessage = "Elige el origen")] [StringLength(30)] public string Origen { get; set; } = "";
        [Required(ErrorMessage = "Elige el país de destino")] public string Id_PaisDestino { get; set; } = "";
        [Required(ErrorMessage = "Elige el destino")] [StringLength(1500)] public string Id_Destino { get; set; } = "";
        [StringLength(300)] public string? CaratulaDestino { get; set; }
        public string? Descripcion { get; set; }
        [Range(0, 999999, ErrorMessage = "Precio inválido")] public decimal? PrecioWeb { get; set; }
        public int? Id_Contenedor { get; set; }
        [Range(0, 60)] public int? Noches { get; set; }
        [StringLength(1000)] public string? Notas { get; set; }
        public bool Estado { get; set; } = true;
        /// <summary>Prioridad (FASE 29): 1 sale primero en la sección, 2 segundo… null = sin prioridad (por precio).</summary>
        [Range(1, 999, ErrorMessage = "La prioridad va de 1 a 999")] public short? Peso { get; set; }
        /// <summary>Precio del proveedor en su web (informativo: nuestro precio no cambia).</summary>
        [Range(0, 100_000_000, ErrorMessage = "El precio del proveedor tiene que ser 0 o más")] public decimal? Precio_Proveedor { get; set; }
        /// <summary>Moneda del precio (FASE 38), DOP por defecto.</summary>
        public string Id_Moneda { get; set; } = "DOP";
        /// <summary>Código interno (FASE 38): letras y números, único entre todos los productos.</summary>
        [StringLength(30, ErrorMessage = "El código admite como máximo 30 caracteres")] public string? Codigo { get; set; }
        /// <summary>Proveedor de donde sale la oferta (inicio.id_proveedor). Opcional.</summary>
        [StringLength(10)] public string? Id_Proveedor { get; set; }
    }

    public class HwActualizarDto
    {
        public string Tipo_Servicio { get; set; } = "OFERTA";
        public short Id_Campanya { get; set; }
        public string Id_Destino { get; set; } = "";
        public string Origen { get; set; } = "";
        public string Id_Pais_Origen { get; set; } = "ES";
        public string Id_Moneda { get; set; } = "DOP";
    }

    public class HwSlideDto
    {
        public int Id_Carrusel { get; set; }
        public string Orientacion { get; set; } = "H";
        [StringLength(500)] public string? Url { get; set; }
        public bool Activo { get; set; }
        /// <summary>Programación opcional. Si viene Inicio y/o Fin, «Activo» lo decide la fecha, no el interruptor.</summary>
        public DateTime? Inicio { get; set; }
        public DateTime? Fin { get; set; }
    }

    public class HwSlideDestinoDto
    {
        public int? Id { get; set; }
        public int Id_Carrusel { get; set; }
        [Required(ErrorMessage = "Elige el origen")] [StringLength(50)] public string Origen { get; set; } = "";
        [Required(ErrorMessage = "Elige el destino")] [StringLength(50)] public string Destino { get; set; } = "";
        [Range(0, 999999)] public decimal Precio { get; set; }
        [Range(1, int.MaxValue, ErrorMessage = "Elige la campaña")] public int Id_Campanya { get; set; }
        [StringLength(100)] public string? Regimen { get; set; }
    }
}
