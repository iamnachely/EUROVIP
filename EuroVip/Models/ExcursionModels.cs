using System.ComponentModel.DataAnnotations;

namespace EuroVip.Models
{
    // ======================= EXCURSIONES (Eurovip.servicio_excursion, copia de ViajeVDT) =======================

    /// <summary>Una excursión tal como se lista en el mantenimiento (con su foto, si tiene).</summary>
    public class Excursion
    {
        public int Id_Excursion { get; set; }
        public string? Id_Destino { get; set; }
        public string? Id_Tipo_Servicio { get; set; }
        public string? Nombre { get; set; }
        public string? Descripcion { get; set; }
        public bool? Cancelable { get; set; }
        public decimal? Precio { get; set; }
        /// <summary>Prioridad (FASE 29): 1 sale primero en la web, 2 segundo… null = sin prioridad (por precio).</summary>
        [Range(1, 999, ErrorMessage = "La prioridad va de 1 a 999")] public short? Peso { get; set; }
        /// <summary>Precio del proveedor en su web (informativo: nuestro precio no cambia).</summary>
        [Range(0, 100_000_000, ErrorMessage = "El precio del proveedor tiene que ser 0 o más")] public decimal? Precio_Proveedor { get; set; }
        /// <summary>URL de la foto (wwwroot/imagenes/excursiones/{Nombre sin espacios}.webp) o null.</summary>
        public string? Imagen { get; set; }
        /// <summary>Código interno (FASE 38): letras y números, único entre todos los productos.</summary>
        public string? Codigo { get; set; }
        /// <summary>Proveedor de donde sale la excursión (Eurovip.proveedor, FASE 38).</summary>
        public string? Id_Proveedor { get; set; }
        /// <summary>Moneda del precio (FASE 38), DOP por defecto.</summary>
        public string Id_Moneda { get; set; } = "DOP";
        public string? Proveedor { get; set; }
        // Información para el cliente (CAMBIO 130), opcional
        public string? Incluye { get; set; }
        public string? No_Incluye { get; set; }
        public string? Condiciones { get; set; }
        public string? Documentacion { get; set; }
        public string? Importante { get; set; }
        public string? Oferta_Especial { get; set; }
        /// <summary>CAMBIO 148: parque temático o de aventura (Ocean World, El Dorado Park…): Precio = tarifa para extranjero.</summary>
        public bool Es_Parque { get; set; }
        /// <summary>CAMBIO 148: tarifa local (residentes en RD) por persona, en la misma moneda. null = no tiene.</summary>
        public decimal? Precio_Local { get; set; }
    }

    /// <summary>Un destino con excursiones: la cabecera de su sección en la pantalla.</summary>
    public class ExcursionDestino
    {
        public string Destino { get; set; } = "";
        public string? Pais { get; set; }
        public string? Caratula { get; set; }
        /// <summary>Foto de portada de la sección (foto del destino o fondo de flyer); null = degradado o foto de una excursión.</summary>
        public string? Imagen { get; set; }
    }

    /// <summary>Lo que manda la pantalla al crear o editar.</summary>
    public class ExcursionGuardarDto
    {
        /// <summary>CAMBIO 149: «¿Para qué web es?» (null o sin tocar en una edición = no se cambia).</summary>
        public DestinoSeleccion? Destinos { get; set; }

        public int? Id_Excursion { get; set; }

        [Required(ErrorMessage = "Escribe el nombre de la excursión")]
        [StringLength(500, ErrorMessage = "El nombre admite como máximo 500 caracteres")]
        public string Nombre { get; set; } = "";

        [Required(ErrorMessage = "Elige el destino")]
        [StringLength(50)]
        public string Id_Destino { get; set; } = "";

        [Required(ErrorMessage = "Escribe el precio")]
        [Range(0, 1_000_000, ErrorMessage = "El precio tiene que ser 0 o más")]
        public decimal? Precio { get; set; }

        public bool Cancelable { get; set; }

        public string? Descripcion { get; set; }

        /// <summary>Prioridad (FASE 29): 1 sale primero en la web, 2 segundo… null = sin prioridad (por precio).</summary>
        [Range(1, 999, ErrorMessage = "La prioridad va de 1 a 999")] public short? Peso { get; set; }
        /// <summary>Precio del proveedor en su web (informativo: nuestro precio no cambia).</summary>
        [Range(0, 100_000_000, ErrorMessage = "El precio del proveedor tiene que ser 0 o más")] public decimal? Precio_Proveedor { get; set; }
        [StringLength(30, ErrorMessage = "El código admite como máximo 30 caracteres")]
        /// <summary>Código interno (FASE 38): letras y números, único entre todos los productos.</summary>
        public string? Codigo { get; set; }
        /// <summary>Proveedor de donde sale la excursión (Eurovip.proveedor, FASE 38).</summary>
        public string? Id_Proveedor { get; set; }
        /// <summary>Moneda del precio (FASE 38), DOP por defecto.</summary>
        [Required(ErrorMessage = "Elige la moneda")] public string Id_Moneda { get; set; } = "DOP";
        /// <summary>Información para el cliente (CAMBIO 130): Incluye, No incluye, Condiciones, Documentación, Importante, Oferta. null = no se toca.</summary>
        public EuroVip.Services.InfoClienteDto? Info { get; set; }
        /// <summary>CAMBIO 148: parque temático o de aventura (Precio = tarifa para extranjero). null = no se toca (Cargar Excel, cargas de proveedores).</summary>
        public bool? Es_Parque { get; set; }
        /// <summary>CAMBIO 148: tarifa local (residentes en RD) por persona, misma moneda. Obligatoria si es parque.</summary>
        [Range(0, 1_000_000, ErrorMessage = "La tarifa local tiene que ser 0 o más")] public decimal? Precio_Local { get; set; }
    }
}
