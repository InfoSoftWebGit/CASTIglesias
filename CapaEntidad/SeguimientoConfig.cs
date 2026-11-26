using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CapaEntidad
{
    /// <summary>Tipos de ámbito que puede liderar un líder.</summary>
    public static class AmbitoSeguimiento
    {
        public const string Zona = "zona";
        public const string Grupo = "grupo";
        public const string Ministerio = "ministerio";

        public static bool EsValido(string? tipo) => tipo is Zona or Grupo or Ministerio;

        /// <summary>
        /// Valor si el pastor no ha decidido nada: los grupos y ministerios que lidera
        /// cuentan solos (sus personas están a su cargo); supervisar una zona entera
        /// hay que activarlo a propósito.
        /// </summary>
        public static bool ActivoPorDefecto(string tipo) => tipo != Zona;
    }

    /// <summary>
    /// Decisión del pastor sobre una zona, grupo o ministerio que lidera un líder.
    /// </summary>
    /// <remarks>
    /// - Zona activa: la supervisa, VE todos sus seguimientos (solo lectura).
    /// - Grupo o ministerio activo: sus personas pasan a estar a su cargo (las ve y
    ///   las gestiona, como las de miembros.id_responsable).
    /// Sin fila vale AmbitoSeguimiento.ActivoPorDefecto. Solo cuentan los ámbitos
    /// que el líder lidera de verdad (alguna fila de lideres con ese ID_zona,
    /// ID_grupo o ID_ministerio, aunque la fila tenga también otros), ver
    /// CD_SeguimientoConfig.AmbitosDelLider. Las configura el pastor en
    /// Configuración → Seguimientos.
    /// </remarks>
    [Table("seguimiento_ambitos_lider")]
    public class SeguimientoAmbitoLider : ITieneIglesia
    {
        // Iglesia dueña del registro. La rellena AppDbContext al guardar y alimenta
        // el filtro global por iglesia (ver ITieneIglesia).
        public int ID_iglesia { get; set; }

        [Key]
        public int ID { get; set; }

        // Miembro (líder) que hace el seguimiento
        public int ID_miembro_lider { get; set; }

        /// <summary>zona, grupo o ministerio (AmbitoSeguimiento).</summary>
        public string Tipo { get; set; } = AmbitoSeguimiento.Zona;

        /// <summary>ID de la zona, grupo o ministerio.</summary>
        public int ID_ambito { get; set; }

        public bool Activo { get; set; }
    }

    /// <summary>
    /// Persona concreta que un líder debe seguir, aunque no sea de sus zonas
    /// (por ejemplo, los contactos de una campaña).
    /// </summary>
    [Table("seguimiento_asignaciones")]
    public class SeguimientoAsignacion : ITieneIglesia
    {
        public int ID_iglesia { get; set; }

        [Key]
        public int ID { get; set; }

        public int ID_miembro_lider { get; set; }

        // Persona a la que hay que hacer seguimiento
        public int ID_miembro { get; set; }

        /// <summary>
        /// Zona en la que el líder hace el seguimiento a esta persona (un líder puede
        /// llevar Matrimonios y Hombres). Null si el líder no lidera ninguna zona.
        /// </summary>
        public int? ID_zona { get; set; }

        // Texto libre: campaña, motivo... (opcional)
        public string? Motivo { get; set; }

        public DateTime Fecha_asignacion { get; set; } = DateTime.Now;
    }

    /// <summary>
    /// Qué seguimientos puede ver y gestionar el usuario de la sesión.
    /// </summary>
    /// <remarks>
    /// Tres niveles:
    /// - Pastores (PastorGeneral, PastorSede), AdminGlobal y el administrador de
    ///   plataforma: alcance total.
    /// - Líder: ve y gestiona TODO el historial de sus personas a cargo
    ///   (miembros.id_responsable apunta a una de sus filas de lideres, o son
    ///   miembros de un grupo o ministerio que lidera y que no está desactivado) y
    ///   de las personas que el pastor le ha puesto en su lista. Nada más: no ve
    ///   los seguimientos de las personas de otros líderes.
    /// - Supervisor de zona: líder al que el pastor, en Configuración →
    ///   Seguimientos, le ha activado zonas (solo las que lidera). Además de lo
    ///   anterior, VE todos los seguimientos de esas zonas, pero solo gestiona los
    ///   de sus personas.
    /// Un usuario sin vincular a un líder no ve nada.
    /// </remarks>
    public sealed class AlcanceSeguimiento
    {
        public bool Total { get; init; }

        // Miembro vinculado al usuario de la sesión (null si no está vinculado)
        public int? IdMiembroLider { get; init; }

        /// <summary>Zonas que supervisa: solo lectura para personas que no son suyas.</summary>
        public IReadOnlyCollection<int> Zonas { get; init; } = Array.Empty<int>();

        /// <summary>Grupos que lidera y cuentan: sus personas están en MiembrosACargo.</summary>
        public IReadOnlyCollection<int> Grupos { get; init; } = Array.Empty<int>();

        /// <summary>Ministerios que lidera y cuentan: sus personas están en MiembrosACargo.</summary>
        public IReadOnlyCollection<int> Ministerios { get; init; } = Array.Empty<int>();

        /// <summary>Tiene algo que mostrar en "Mi lista de seguimiento".</summary>
        public bool TieneLista => MiembrosAsignados.Count > 0 || Grupos.Count > 0 || Ministerios.Count > 0;

        /// <summary>Personas de su lista (asignadas por el pastor).</summary>
        public IReadOnlyCollection<int> MiembrosAsignados { get; init; } = Array.Empty<int>();

        /// <summary>Personas a su cargo (miembros.id_responsable).</summary>
        public IReadOnlyCollection<int> MiembrosACargo { get; init; } = Array.Empty<int>();

        public static readonly AlcanceSeguimiento Completo = new() { Total = true };

        public bool EsSupervisor => Zonas.Count > 0;

        public bool TieneAlgo => Total || Zonas.Count > 0 || MiembrosAsignados.Count > 0 || MiembrosACargo.Count > 0;

        /// <summary>Puede registrar, editar o borrar seguimientos de este miembro.</summary>
        public bool PuedeGestionar(int idMiembro) =>
            Total || MiembrosACargo.Contains(idMiembro) || MiembrosAsignados.Contains(idMiembro);
    }
}
