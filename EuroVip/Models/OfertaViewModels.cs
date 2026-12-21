using System.ComponentModel.DataAnnotations;

namespace EuroVip.Models
{
    // ======================= CARGA MANUAL DE OFERTAS =======================

    public class OfertaHabitacionDto
    {
        public int Id_Habitacion { get; set; }
        /// <summary>Suplemento de esta habitación sobre el precio (0 = la habitación base).</summary>
        [Range(0, 999999)] public decimal Precio { get; set; }
        /// <summary>«Bloques de hoteles» (CAMBIO 132): cuántas habitaciones de este tipo hay para vender en cada fecha. null = sin límite.</summary>
        [Range(0, 100000, ErrorMessage = "El cupo va de 0 a 100.000 habitaciones")] public int? Cupo { get; set; }
        public string? Nombre { get; set; }
    }

    /// <summary>Un hotel de la carga con su régimen, sus habitaciones y SUS fechas/precios.</summary>
    public class OfertaHotelDto
    {
        public int Id_Alojamiento { get; set; }
        [Required(ErrorMessage = "Elige el régimen")] public string Id_Regimen { get; set; } = "";
        public List<OfertaHabitacionDto> Habitaciones { get; set; } = new();
        public List<CargaSalidaDto> Salidas { get; set; } = new();
        public string? Nombre { get; set; }
        // Se guardan en todas las ofertas/paquetes que se crean de este hotel
        /// <summary>Prioridad (FASE 29): 1 sale primero en la web, 2 segundo… null = sin prioridad (por precio).</summary>
        [Range(1, 999, ErrorMessage = "La prioridad va de 1 a 999")] public short? Peso { get; set; }
        /// <summary>Precio del proveedor en su web (informativo: nuestro precio no cambia).</summary>
        [Range(0, 100_000_000, ErrorMessage = "El precio del proveedor tiene que ser 0 o más")] public decimal? Precio_Proveedor { get; set; }
        /// <summary>Estado de las ofertas de este hotel (CAMBIO 131): Confirmada, Bajo petición… Opcional (null = sin estado).</summary>
        public int? Id_Estado { get; set; }
    }

    /// <summary>
    /// Datos de una carga manual de ofertas. Lo usan las DOS versiones (Express y Clásica).
    /// Por cada hotel × campaña × fecha se crea un "servicio" de tipo OFERTA.
    /// </summary>
    public class CargaOfertaDto
    {
        /// <summary>CAMBIO 149: «¿Para qué web es?» (null = las webs del usuario o todas).</summary>
        public DestinoSeleccion? Destinos { get; set; }

        public string Modo { get; set; } = "clasica";
        /// <summary>OFERTA (Solo Hotel, por defecto) o PAQUETES (Paquetes): se guarda en servicio.id_tipo_servicio.</summary>
        public string? Tipo { get; set; }
        [StringLength(30)] public string? CodigoServicio { get; set; }
        /// <summary>Código interno de la empresa (servicio.codigo_interno): letras y números, único en todos los productos. NO es el código servicio.</summary>
        [StringLength(30)] public string? CodigoInterno { get; set; }
        [Required(ErrorMessage = "Elige el proveedor")] [StringLength(10)] public string Id_Proveedor { get; set; } = "";
        [StringLength(50)] public string? Nombre { get; set; }
        [Range(1, 60, ErrorMessage = "Entre 1 y 60 noches")] public short Noches { get; set; } = 7;
        [Required] public string Divisa { get; set; } = "DOP";
        /// <summary>Ciudad de origen de venta. Opcional en Solo Hotel (vacío = sin origen); obligatoria en Paquetes (lo revisa CargaOfertaService).</summary>
        public string? Origen { get; set; } = "";
        public string? Id_Pais_Origen { get; set; } = "";

        public List<OfertaHotelDto> Hoteles { get; set; } = new();
        public List<CargaCampanyaDto> Campanyas { get; set; } = new();
        public List<CargaSuplementoDto> Suplementos { get; set; } = new();

        public bool ConVuelo { get; set; }
        public List<CargaSegmentoDto> VuelosIda { get; set; } = new();
        public List<CargaSegmentoDto> VuelosVuelta { get; set; } = new();

        public List<CargaNotaDto> Notas { get; set; } = new();
        public bool PublicarEnWeb { get; set; } = true;
    }

    // ======================= LISTA / EDICIÓN =======================

    public class OfertaFiltro
    {
        /// <summary>OFERTA (Solo Hotel, por defecto) o PAQUETES (Paquetes).</summary>
        public string? Tipo { get; set; }
        public string? Q { get; set; }
        public string? Destino { get; set; }
        public short? Campanya { get; set; }
        public int? Estado { get; set; }        // 1 activas, 0 inactivas
        public int? Vuelo { get; set; }         // 1 con vuelo, 0 sin vuelo
        /// <summary>Estado de la oferta (CAMBIO 131): id del catálogo; -1 = sin estado; null = todos.</summary>
        public int? EstadoOferta { get; set; }
        public DateTime? Desde { get; set; }
        public DateTime? Hasta { get; set; }
        public bool Pasadas { get; set; }
        public string Orden { get; set; } = "fecha";
        public int Pagina { get; set; } = 1;
        public int Tam { get; set; } = 25;
        /// <summary>Filtro «Web»: «w:5» / «m:ES» (solo las cargadas para esa web o mercado; con «+» también las de todas) o «t:» (sin web elegida).</summary>
        public string? Web { get; set; }
        /// <summary>CAMBIO 150: condición «solo sus cargas» que pone el servidor para un usuario limitado (nunca viene del navegador).</summary>
        [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever, System.Text.Json.Serialization.JsonIgnore] public string? SoloMias { get; set; }
    }

    /// <summary>Vista «Por hotel» de /Ofertas: resumen de las ofertas de un hotel (con los filtros de la lista).</summary>
    public class OfertaHotel
    {
        public string? Codigo_Interno { get; set; }   // código interno de sus cargas (si hay varios, Codigos_Internos > 1)
        public int Codigos_Internos { get; set; }
        // Estado (CAMBIO 131): si todas las fechas tienen el mismo, Id_Estado/Estado_Oferta; Estados = cuántos distintos
        public int Estados { get; set; }
        public int? Id_Estado { get; set; }
        public string? Estado_Oferta { get; set; }
        public int SinEstado { get; set; }
        public int Id_Alojamiento { get; set; }
        public string Hotel { get; set; } = "";
        public string? Caratula { get; set; }
        public string? Destino { get; set; }
        public int Ofertas { get; set; }
        public int Activas { get; set; }
        public int ConVuelo { get; set; }
        public DateTime Primera { get; set; }
        public DateTime Ultima { get; set; }
        public decimal? PrecioDesde { get; set; }
        public decimal? PrecioHasta { get; set; }
        public string Id_Moneda { get; set; } = "";
        public short? Peso { get; set; }
        /// <summary>Regímenes distintos (vienen repetidos de la consulta y se limpian aquí).</summary>
        public string? Regimenes { get => _reg; set => _reg = value is null ? null : string.Join(", ", value.Split(',').Select(x => x.Trim()).Where(x => x != "").Distinct()); }
        private string? _reg;
    }

    public class OfertaItem
    {
        /// <summary>Contenedor (sección de la Home) elegido para este hotel; null = automático (agrupa por destino donde ya está).</summary>
        public int? Id_Contenedor_Inicio { get; set; }
        /// <summary>«Bloques de hoteles» (CAMBIO 132): suma del cupo de sus habitaciones (null = sin límite) y lo vendido.</summary>
        public int? Cupo_Total { get; set; }
        public int? Cupo_Vendido { get; set; }
        /// <summary>Estado de la oferta (CAMBIO 131): Confirmada, Bajo petición… null = sin estado.</summary>
        public int? Id_Estado { get; set; }
        public string? Estado_Oferta { get; set; }
        public int Id_Servicio { get; set; }
        public string? Nombre { get; set; }
        public int Id_Alojamiento { get; set; }
        public string Hotel { get; set; } = "";
        public string? Caratula { get; set; }
        public string? Destino { get; set; }
        public string? Id_Pais { get; set; }
        public string Id_Regimen { get; set; } = "";
        public string? Regimen { get; set; }
        public DateTime Desde { get; set; }
        public DateTime Hasta { get; set; }
        public short Noches { get; set; }
        public short Id_Campanya { get; set; }
        public string? Campanya { get; set; }
        public string Id_Moneda { get; set; } = "";
        public decimal Precio_Base { get; set; }
        public decimal Descuento { get; set; }
        public decimal Tasas { get; set; }
        public decimal? PrecioWeb { get; set; }
        public string? Origen { get; set; }
        public int Vuelos { get; set; }
        public int Habitaciones { get; set; }
        public bool Activo { get; set; }
        public string? Codigo { get; set; }
        /// <summary>Código interno de la empresa (servicio.codigo_interno, CAMBIO 128).</summary>
        public string? Codigo_Interno { get; set; }
        public string? Usuario { get; set; }
        public string? Proveedor { get; set; }
        public short? Peso { get; set; }
        public decimal? Precio_Proveedor { get; set; }
    }

    public class OfertaEstadisticas
    {
        public int Total { get; set; }
        public int Activas { get; set; }
        public int Futuras { get; set; }
        public int Hoteles { get; set; }
        public int ConVuelo { get; set; }
        public decimal? PrecioDesde { get; set; }
    }

    public class OfertaTasa { public string Id_Tasa { get; set; } = ""; public decimal Valor { get; set; } }
    public class OfertaNota { public short Secuencia { get; set; } public string Tipo { get; set; } = ""; public string Nota1 { get; set; } = ""; }

    public class OfertaHabitacionDetalle
    {
        public int Id_Habitacion { get; set; }
        public string Nombre { get; set; } = "";
        public string? Id_Tipo_Habitacion { get; set; }
        public decimal Precio { get; set; }
        /// <summary>Cupo (CAMBIO 132): habitaciones para vender (null = sin límite), vendidas y las que quedan.</summary>
        public int? Cupo { get; set; }
        public int Vendidas { get; set; }
        public int? Disponibles => Cupo is int c ? Math.Max(0, c - Vendidas) : null;
    }

    public class OfertaVuelo
    {
        public short Segmento { get; set; }
        public string Id_Proveedor { get; set; } = "";
        public string Id_Estacion_Origen { get; set; } = "";
        public string Id_Estacion_Destino { get; set; } = "";
        public string? Vuelo { get; set; }
        public DateTime Fecha_Salida { get; set; }
        public string Hora_Salida { get; set; } = "";
        public DateTime Fecha_Regreso { get; set; }
        public string Hora_Regreso { get; set; } = "";
    }

    public class OfertaDetalle : OfertaItem
    {
        public string Id_Proveedor { get; set; } = "";
        public string? Id_Pais_Origen { get; set; }
        public List<OfertaHabitacionDetalle> HabitacionesDetalle { get; set; } = new();
        public List<OfertaTasa> TasasDetalle { get; set; } = new();
        public List<OfertaNota> Notas { get; set; } = new();
        public List<OfertaVuelo> VuelosDetalle { get; set; } = new();
    }

    /// <summary>Edición de una salida de oferta (lo que se puede cambiar sin recrearla).</summary>
    public class OfertaEditarDto
    {
        /// <summary>Estado (CAMBIO 131), opcional; EstadoTodas = el mismo en todas las fechas de este hotel.</summary>
        public int? Id_Estado { get; set; }
        public bool EstadoTodas { get; set; }
        /// <summary>26/11/2026: contenedor de la Home donde sale el destino de este hotel (null = automático). Se aplica a todas las fechas del hotel.</summary>
        public int? Id_Contenedor_Inicio { get; set; }
        public bool CambiarContenedor { get; set; }
        public int Id_Servicio { get; set; }
        [Range(1, 999999, ErrorMessage = "Precio inválido")] public decimal PrecioTotal { get; set; }
        [Range(0, 100, ErrorMessage = "Descuento de 0 a 100")] public decimal Descuento { get; set; }
        public short Id_Campanya { get; set; }
        [Required] public string Id_Regimen { get; set; } = "";
        public DateTime Desde { get; set; }
        [Range(1, 60)] public short Noches { get; set; }
        public bool Activo { get; set; } = true;
        public List<OfertaHabitacionDto> Habitaciones { get; set; } = new();
        public List<CargaSuplementoDto> Suplementos { get; set; } = new();
        /// <summary>Prioridad (FASE 29): 1 sale primero en la web, 2 segundo… null = sin prioridad (por precio).</summary>
        [Range(1, 999, ErrorMessage = "La prioridad va de 1 a 999")] public short? Peso { get; set; }
        /// <summary>Precio del proveedor en su web (informativo: nuestro precio no cambia).</summary>
        [Range(0, 100_000_000, ErrorMessage = "El precio del proveedor tiene que ser 0 o más")] public decimal? Precio_Proveedor { get; set; }
        /// <summary>true = la prioridad y el precio del proveedor se ponen también en las demás fechas de este hotel (mismo tipo).</summary>
        public bool PrioridadTodas { get; set; }

        // ---- Punto 7: ahora se edita todo (null = no se cambia, para que las pantallas viejas sigan funcionando) ----
        [StringLength(100, ErrorMessage = "El nombre admite como máximo 100 caracteres")] public string? Nombre { get; set; }
        public string? Id_Moneda { get; set; }
        public string? Id_Proveedor { get; set; }
        /// <summary>Origen de venta: país (2 letras) y ciudad. Vacío = sin origen (en Solo Hotel es opcional).</summary>
        public string? Id_Pais_Origen { get; set; }
        [StringLength(50)] public string? Origen { get; set; }
        /// <summary>true = se guardan País/Origen (aunque vengan vacíos).</summary>
        public bool CambiarOrigen { get; set; }
        /// <summary>Código de la carga: se cambia en TODAS las fechas de esa carga (y en sus textos).</summary>
        [StringLength(30, ErrorMessage = "El código admite como máximo 30 caracteres")] public string? Codigo { get; set; }
        /// <summary>Código interno (servicio.codigo_interno): de toda la carga, letras y números, único en todos los productos. Vacío = se quita.</summary>
        [StringLength(30)] public string? CodigoInterno { get; set; }
        /// <summary>Textos de la carga (Incluye, No incluye, Condiciones, Oferta): son de toda la carga. null = no se cambian.</summary>
        public CargaTextosDto? Textos { get; set; }
        /// <summary>
        /// 04/12/2026: «Información para el cliente» en todas las cargas de este hotel (mismo tipo). Solo se copian los textos que
        /// cambiaron en esta edición (Incluye, No_Incluye, Nota, Oferta_Especial): lo que nadie tocó se queda como estaba en cada carga.
        /// </summary>
        public List<string>? TextosTodasCampos { get; set; }
    }

    /// <summary>Los textos de una carga (Eurovip.servicio_descripcion, una fila por código de carga).</summary>
    public class CargaTextosDto
    {
        public string? Incluye { get; set; }
        public string? No_Incluye { get; set; }
        /// <summary>Condiciones / notas (columna nota).</summary>
        public string? Nota { get; set; }
        public string? Oferta_Especial { get; set; }
        /// <summary>CAMBIO 130: se guardan dentro de «nota» como «Documentación: …» e «Importante: …» (igual que Circuitos).</summary>
        public string? Documentacion { get; set; }
        public string? Importante { get; set; }
    }

    public class OfertaLoteDto
    {
        public List<int> Ids { get; set; } = new();
        public bool? Activo { get; set; }
        public decimal? AjustePrecio { get; set; }   // suma/resta al precio base
        public decimal? Descuento { get; set; }
    }

    // ======================= EXCEL DE OFERTAS =======================

    public class ExcelOfertaHotel
    {
        public string Texto { get; set; } = "";
        public string Estado { get; set; } = "not_found";
        public int? Id_Alojamiento { get; set; }
        public string? Nombre { get; set; }
        public string? Destino { get; set; }
        /// <summary>true = se reconoció por parecido (no igual): la pantalla pide revisarlo y muestra otras coincidencias.</summary>
        public bool Aproximado { get; set; }
        /// <summary>Columna «Estado» del Excel (CAMBIO 131): lo escrito y el estado reconocido (null si no se reconoce o está vacío).</summary>
        public string? EstadoTexto { get; set; }
        /// <summary>Columna «Cupo» del Excel (CAMBIO 132): habitaciones para vender en cada fecha; null = sin límite.</summary>
        public int? Cupo { get; set; }
        public int? Id_Estado { get; set; }
        public List<Opcion> Candidatos { get; set; } = new();
        public List<ExcelFecha> Precios { get; set; } = new();
    }

    public class ExcelOferta
    {
        public List<DateTime> Fechas { get; set; } = new();
        public List<ExcelOfertaHotel> Hoteles { get; set; } = new();
        public List<string> Avisos { get; set; } = new();
    }
}
