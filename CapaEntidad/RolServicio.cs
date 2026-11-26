using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CapaEntidad
{
    /// <summary>
    /// Rol de servicio de una zona, grupo o ministerio (Vocalista de Alabanza,
    /// Ujier de Bienvenida, Anfitrión de un grupo...).
    /// </summary>
    /// <remarks>
    /// Cada rol pertenece a un solo ámbito: "Sonidista" de Alabanza y "Sonidista"
    /// de Audiovisuales son dos roles distintos, cada uno con sus personas. Los
    /// cultos piden roles por ID (requerimiento_culto.id_rol) y el calendario
    /// busca a quienes lo tienen en miembro_roles: ya no se empareja por nombre.
    /// </remarks>
    [Table("roles_servicio")]
    public class RolServicio : ITieneIglesia
    {
        public int ID_iglesia { get; set; }

        [Key]
        public int ID { get; set; }

        // Copia de la sede del ámbito: permite filtrar por sede sin unir con
        // zonas, grupos y ministerios.
        public int ID_sede { get; set; }

        public string Nombre { get; set; } = "";

        /// <summary>zona, grupo o ministerio (AmbitoRol).</summary>
        public string Tipo_ambito { get; set; } = AmbitoRol.Ministerio;

        public int ID_ambito { get; set; }

        /// <summary>1 Seguridad y Bienvenida, 2 Alabanza, 3 Audiovisuales, null = en ninguno.</summary>
        public int? Tipo_calendario { get; set; }

        public int Orden { get; set; }

        public bool Activo { get; set; } = true;
    }

    /// <summary>Un rol que tiene un miembro. Un miembro puede tener varios.</summary>
    [Table("miembro_roles")]
    public class MiembroRol : ITieneIglesia
    {
        public int ID_iglesia { get; set; }

        [Key]
        public int ID { get; set; }

        public int ID_miembro { get; set; }

        public int ID_rol { get; set; }

        public DateTime Fecha_alta { get; set; } = DateTime.Now;
    }

    public static class AmbitoRol
    {
        public const string Zona = "zona";
        public const string Grupo = "grupo";
        public const string Ministerio = "ministerio";

        public static bool EsValido(string? tipo) => tipo is Zona or Grupo or Ministerio;
    }

    /// <summary>Rol con el nombre de su ámbito y cuántas personas lo tienen.</summary>
    public class RolServicioDTO
    {
        public int id { get; set; }
        public string nombre { get; set; } = "";
        public string tipo_ambito { get; set; } = "";
        public int id_ambito { get; set; }
        public string nombre_ambito { get; set; } = "";
        public int? tipo_calendario { get; set; }
        public int orden { get; set; }
        public bool activo { get; set; }
        public int personas { get; set; }
    }

    /// <summary>Zona, grupo o ministerio al que se le pueden crear roles.</summary>
    public class AmbitoRolDTO
    {
        public string tipo { get; set; } = "";
        public int id { get; set; }
        public string nombre { get; set; } = "";
    }

    /// <summary>Rol de un culto con los datos del rol vinculado (si lo hay).</summary>
    public class RequerimientoCultoDTO
    {
        public int id_req { get; set; }
        public int id_culto { get; set; }
        public int? id_bloque { get; set; }
        public int? id_rol { get; set; }
        public string rol_nombre { get; set; } = "";
        public string nombre_ambito { get; set; } = "";
        public int? tipo_calendario { get; set; }
        public int cantidad { get; set; }
        public int personas { get; set; }

        /// <summary>
        /// Rol que se escribió a mano antes de existir el catálogo y que no se pudo
        /// vincular. El calendario no lo usa hasta que se elija el rol bueno.
        /// </summary>
        public bool sin_vincular => id_rol == null;
    }
}
