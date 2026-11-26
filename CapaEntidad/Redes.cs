using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CapaEntidad
{
    /// <summary>
    /// Cuenta en una red social de la iglesia o de uno de sus grupos, ministerios o zonas.
    /// </summary>
    /// <remarks>
    /// Sin grupo, ministerio ni zona es de la iglesia. Nunca se guardan contraseñas:
    /// solo quién tiene acceso (ver RedSocialAcceso).
    /// </remarks>
    [Table("redes_sociales")]
    public class RedSocial : ITieneIglesia
    {
        public int ID_iglesia { get; set; }

        [Key]
        public int ID { get; set; }
        public int ID_sede { get; set; }
        public string Plataforma { get; set; } = "instagram";
        public string Nombre_cuenta { get; set; } = string.Empty;
        public string? Url { get; set; }
        public int? ID_grupo { get; set; }
        public int? ID_ministerio { get; set; }
        public int? ID_zona { get; set; }
        public string? Descripcion { get; set; }
        public bool Activa { get; set; } = true;
        public DateTime Fecha_alta { get; set; } = DateTime.Now;

        public static readonly string[] Plataformas =
            { "instagram", "facebook", "tiktok", "youtube", "x", "whatsapp", "telegram", "web", "otra" };
    }

    /// <summary>Miembro con acceso a una cuenta de red social.</summary>
    [Table("redes_sociales_acceso")]
    public class RedSocialAcceso : ITieneIglesia
    {
        public int ID_iglesia { get; set; }

        [Key]
        public int ID { get; set; }
        public int ID_red { get; set; }
        public int ID_miembro { get; set; }
        public string Rol { get; set; } = "editor";
        public DateTime Fecha_alta { get; set; } = DateTime.Now;

        public static readonly string[] Roles = { "administrador", "editor", "moderador", "analista" };
    }

    /// <summary>Logo de la biblioteca de la iglesia para usar en los flyers.</summary>
    [Table("flyer_logos")]
    public class FlyerLogo : ITieneIglesia
    {
        public int ID_iglesia { get; set; }

        [Key]
        public int ID { get; set; }
        public string Nombre { get; set; } = string.Empty;
        public string Clave_almacen { get; set; } = string.Empty;
        public string Tipo_mime { get; set; } = "image/png";
        public int Tamano_bytes { get; set; }
        public string? Posicion_defecto { get; set; }
        public string? Canva_asset_id { get; set; }
        public DateTime Fecha_alta { get; set; } = DateTime.Now;
    }

    /// <summary>Plantilla de marca de Canva sincronizada para la iglesia.</summary>
    [Table("canva_plantillas")]
    public class CanvaPlantilla : ITieneIglesia
    {
        public int ID_iglesia { get; set; }

        [Key]
        public int ID { get; set; }
        public string Brand_template_id { get; set; } = string.Empty;
        public string Nombre { get; set; } = string.Empty;

        /// <summary>JSON {campo: tipo} con el dataset de la plantilla.</summary>
        public string? Campos { get; set; }
        public string? Miniatura_url { get; set; }
        public bool Activa { get; set; } = true;
        public DateTime Fecha_sync { get; set; } = DateTime.Now;
    }

    /// <summary>Datos de un evento para generar su flyer en Canva.</summary>
    [Table("flyers")]
    public class Flyer : ITieneIglesia
    {
        public int ID_iglesia { get; set; }

        [Key]
        public int ID { get; set; }
        public int ID_sede { get; set; }
        public string Titulo { get; set; } = string.Empty;
        public string? Subtitulo { get; set; }
        public string? Tipo_evento { get; set; }
        public string? Campana { get; set; }
        public string? Nombre_iglesia { get; set; }
        public DateTime Fecha_evento { get; set; }
        public TimeSpan? Hora_inicio { get; set; }
        public TimeSpan? Hora_fin { get; set; }
        public string? Horario_texto { get; set; }
        public string? Lugar { get; set; }
        public int? ID_zona { get; set; }
        public int? ID_grupo { get; set; }
        public int? ID_ministerio { get; set; }
        public string? Predicador { get; set; }
        public string? Frase { get; set; }
        public string? Llamada_accion { get; set; }
        public string Formato { get; set; } = "post_vertical";
        public int? ID_red { get; set; }
        public int? ID_plantilla { get; set; }
        public string? Fondo_clave_almacen { get; set; }
        public string? Fondo_canva_asset_id { get; set; }
        /// <summary>Crear el fondo con la IA de Canva si no se elige ni se sube uno (solo QA).</summary>
        public bool Fondo_auto { get; set; }
        public string? Fondo_descripcion { get; set; }
        /// <summary>subido, canva o canva_ia (lo escribe el servidor).</summary>
        public string? Fondo_origen { get; set; }
        public string? Fondo_credito { get; set; }
        public string? Fondo_credito_url { get; set; }
        public string Estado { get; set; } = "borrador";

        /// <summary>
        /// Origen del fondo: subido a mano, elegido de la carpeta "Fondos" de la cuenta
        /// de Canva de la iglesia (solo se guarda el asset de Canva, no el fichero), o
        /// creado con la IA de Canva.
        /// </summary>
        public const string OrigenSubido = "subido", OrigenCanva = "canva", OrigenCanvaIA = "canva_ia";

        /// <summary>Lo creó el sistema (no lo eligió el usuario): se descarta si cambia la descripción.</summary>
        public bool FondoEsAutomatico => Fondo_origen == OrigenCanvaIA;

        /// <summary>Tiene fondo propio (si no, el flyer usa la imagen que trae la plantilla).</summary>
        public bool TieneFondo => Fondo_clave_almacen != null || (Fondo_origen == OrigenCanva && Fondo_canva_asset_id != null);
        public string? Canva_design_id { get; set; }
        public string? Canva_edit_url { get; set; }
        public string? Canva_view_url { get; set; }
        public string? Imagen_clave_almacen { get; set; }
        public string? Error_mensaje { get; set; }
        public int? Creado_por { get; set; }
        public DateTime Fecha_creacion { get; set; } = DateTime.Now;
        public DateTime? Fecha_generacion { get; set; }

        public static readonly string[] Formatos = { "post_cuadrado", "post_vertical", "story", "a4" };

        /// <summary>
        /// Posiciones posibles de un logo. Cada una corresponde a un campo de imagen
        /// de la plantilla de Canva con el prefijo "logo_" (logo_sup_izq...).
        /// </summary>
        public static readonly string[] Posiciones =
            { "sup_izq", "sup_centro", "sup_der", "inf_izq", "inf_centro", "inf_der" };
    }

    /// <summary>Logo que lleva un flyer y en qué posición.</summary>
    [Table("flyer_logos_posicion")]
    public class FlyerLogoPosicion : ITieneIglesia
    {
        public int ID_iglesia { get; set; }

        [Key]
        public int ID { get; set; }
        public int ID_flyer { get; set; }
        public int ID_logo { get; set; }
        public string Posicion { get; set; } = "sup_izq";
    }

    /// <summary>Conexión OAuth de la iglesia con Canva (tokens cifrados).</summary>
    [Table("canva_conexion")]
    public class CanvaConexion : ITieneIglesia
    {
        public int ID_iglesia { get; set; }

        [Key]
        public int ID { get; set; }

        /// <summary>'propia' (cuenta de la iglesia) o 'congrega' (servicio de pago).</summary>
        public string Modo { get; set; } = "propia";
        public string? Canva_user_id { get; set; }
        public string? Nombre_cuenta { get; set; }
        public byte[]? Access_token { get; set; }
        public byte[]? Refresh_token { get; set; }
        public DateTime? Expira { get; set; }
        public int? Conectado_por { get; set; }
        public DateTime? Fecha_conexion { get; set; }
    }

    /// <summary>Lo que llega del formulario de flyer: el flyer y sus logos.</summary>
    public class FlyerGuardarDTO
    {
        public Flyer Flyer { get; set; } = new();

        /// <summary>posición → ID de logo</summary>
        public Dictionary<string, int> Logos { get; set; } = new();
    }
}
