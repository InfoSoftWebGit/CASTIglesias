using CapaEntidad;
using Microsoft.EntityFrameworkCore;

namespace CapaDatos
{
    /// <summary>
    /// Catálogo de roles de servicio (por zona, grupo o ministerio) y roles de cada miembro.
    /// </summary>
    public class CD_RolServicio
    {
        private readonly AppDbContext _context;

        public CD_RolServicio(AppDbContext context) => _context = context;

        #region Ámbitos

        /// <summary>Zonas, grupos y ministerios de la sede (1000 = todas).</summary>
        public List<AmbitoRolDTO> ListarAmbitos(int sedeId)
        {
            bool todas = sedeId == Sedes.TodasLasSedes;

            var zonas = _context.Zona.AsNoTracking()
                .Where(z => todas || z.ID_sede == sedeId)
                .Select(z => new AmbitoRolDTO { tipo = AmbitoRol.Zona, id = z.ID_zona, nombre = z.nombre_zona ?? "" })
                .ToList();

            var grupos = _context.Grupos.AsNoTracking()
                .Where(g => todas || g.ID_sede == sedeId)
                .Select(g => new AmbitoRolDTO { tipo = AmbitoRol.Grupo, id = g.ID_grupo, nombre = g.Descripcion ?? "" })
                .ToList();

            var ministerios = _context.Ministerios.AsNoTracking()
                .Where(m => todas || m.ID_sede == sedeId)
                .Select(m => new AmbitoRolDTO { tipo = AmbitoRol.Ministerio, id = m.ID, nombre = m.Descripcion ?? "" })
                .ToList();

            return ministerios.OrderBy(a => a.nombre)
                .Concat(grupos.OrderBy(a => a.nombre))
                .Concat(zonas.OrderBy(a => a.nombre))
                .ToList();
        }

        /// <summary>Nombre y sede de una zona, grupo o ministerio; null si no existe.</summary>
        public AmbitoRolDTO? ObtenerAmbito(string tipo, int id, out int sede)
        {
            sede = 0;
            AmbitoRolDTO? ambito = null;
            switch (tipo)
            {
                case AmbitoRol.Zona:
                    var z = _context.Zona.AsNoTracking().FirstOrDefault(x => x.ID_zona == id);
                    if (z != null) { sede = z.ID_sede; ambito = new AmbitoRolDTO { tipo = tipo, id = id, nombre = z.nombre_zona ?? "" }; }
                    break;
                case AmbitoRol.Grupo:
                    var g = _context.Grupos.AsNoTracking().FirstOrDefault(x => x.ID_grupo == id);
                    if (g != null) { sede = g.ID_sede; ambito = new AmbitoRolDTO { tipo = tipo, id = id, nombre = g.Descripcion ?? "" }; }
                    break;
                case AmbitoRol.Ministerio:
                    var m = _context.Ministerios.AsNoTracking().FirstOrDefault(x => x.ID == id);
                    if (m != null) { sede = m.ID_sede; ambito = new AmbitoRolDTO { tipo = tipo, id = id, nombre = m.Descripcion ?? "" }; }
                    break;
            }
            return ambito;
        }

        #endregion

        #region Catálogo

        /// <summary>
        /// Roles de la sede, opcionalmente de un solo ámbito, con el nombre del ámbito
        /// y cuántas personas activas los tienen.
        /// </summary>
        public List<RolServicioDTO> Listar(int sedeId, string? tipo = null, int? idAmbito = null, bool soloActivos = false)
        {
            var q = _context.RolesServicio.AsNoTracking().AsQueryable();
            if (sedeId != Sedes.TodasLasSedes) q = q.Where(r => r.ID_sede == sedeId);
            if (!string.IsNullOrEmpty(tipo)) q = q.Where(r => r.Tipo_ambito == tipo);
            if (idAmbito.HasValue) q = q.Where(r => r.ID_ambito == idAmbito.Value);
            if (soloActivos) q = q.Where(r => r.Activo);

            var roles = q.ToList();
            if (!roles.Any()) return new List<RolServicioDTO>();

            var ids = roles.Select(r => r.ID).ToList();
            var personas = (from mr in _context.MiembroRoles
                            join m in _context.Miembros on mr.ID_miembro equals m.id_miembro
                            where ids.Contains(mr.ID_rol) && m.miembro_activo != "No"
                            group mr by mr.ID_rol into g
                            select new { g.Key, Total = g.Count() })
                           .ToDictionary(x => x.Key, x => x.Total);

            var nombres = NombresDeAmbitos(roles);

            return roles
                .Select(r => new RolServicioDTO
                {
                    id = r.ID,
                    nombre = r.Nombre,
                    tipo_ambito = r.Tipo_ambito,
                    id_ambito = r.ID_ambito,
                    nombre_ambito = nombres.TryGetValue((r.Tipo_ambito, r.ID_ambito), out var n) ? n : "",
                    tipo_calendario = r.Tipo_calendario,
                    orden = r.Orden,
                    activo = r.Activo,
                    personas = personas.TryGetValue(r.ID, out var p) ? p : 0
                })
                .OrderBy(r => r.tipo_ambito == AmbitoRol.Ministerio ? 0 : r.tipo_ambito == AmbitoRol.Grupo ? 1 : 2)
                .ThenBy(r => r.nombre_ambito)
                .ThenBy(r => r.orden)
                .ThenBy(r => r.nombre)
                .ToList();
        }

        /// <summary>Nombre de la zona, grupo o ministerio de cada rol. Clave = (tipo, id).</summary>
        public Dictionary<(string, int), string> NombresDeAmbitos(IEnumerable<RolServicio> roles)
        {
            var idsZona = roles.Where(r => r.Tipo_ambito == AmbitoRol.Zona).Select(r => r.ID_ambito).Distinct().ToList();
            var idsGrupo = roles.Where(r => r.Tipo_ambito == AmbitoRol.Grupo).Select(r => r.ID_ambito).Distinct().ToList();
            var idsMin = roles.Where(r => r.Tipo_ambito == AmbitoRol.Ministerio).Select(r => r.ID_ambito).Distinct().ToList();

            var res = new Dictionary<(string, int), string>();
            foreach (var z in _context.Zona.AsNoTracking().Where(z => idsZona.Contains(z.ID_zona)).Select(z => new { z.ID_zona, z.nombre_zona }))
                res[(AmbitoRol.Zona, z.ID_zona)] = z.nombre_zona ?? "";
            foreach (var g in _context.Grupos.AsNoTracking().Where(g => idsGrupo.Contains(g.ID_grupo)).Select(g => new { g.ID_grupo, g.Descripcion }))
                res[(AmbitoRol.Grupo, g.ID_grupo)] = g.Descripcion ?? "";
            foreach (var m in _context.Ministerios.AsNoTracking().Where(m => idsMin.Contains(m.ID)).Select(m => new { m.ID, m.Descripcion }))
                res[(AmbitoRol.Ministerio, m.ID)] = m.Descripcion ?? "";
            return res;
        }

        public RolServicio? Obtener(int id) =>
            _context.RolesServicio.AsNoTracking().FirstOrDefault(r => r.ID == id);

        public List<RolServicio> Obtener(IEnumerable<int> ids)
        {
            var lista = ids.Distinct().ToList();
            return _context.RolesServicio.AsNoTracking().Where(r => lista.Contains(r.ID)).ToList();
        }

        public bool ExisteNombre(string tipo, int idAmbito, string nombre, int idExcluir)
        {
            // Se trae a memoria para comparar sin depender de la collation de MySQL.
            return _context.RolesServicio.AsNoTracking()
                .Where(r => r.Tipo_ambito == tipo && r.ID_ambito == idAmbito && r.ID != idExcluir)
                .Select(r => r.Nombre)
                .AsEnumerable()
                .Any(n => string.Equals(n.Trim(), nombre.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Crea o edita un rol. Devuelve su ID, o 0 si falla.</summary>
        public int Guardar(RolServicio obj, out string mensaje)
        {
            mensaje = string.Empty;
            try
            {
                if (obj.ID == 0)
                {
                    _context.RolesServicio.Add(obj);
                    _context.SaveChanges();
                    mensaje = "Rol creado.";
                    return obj.ID;
                }

                var existente = _context.RolesServicio.FirstOrDefault(r => r.ID == obj.ID);
                if (existente == null)
                {
                    mensaje = "Ese rol ya no existe.";
                    return 0;
                }

                // El ámbito no se cambia: las personas que tienen el rol pertenecen a él.
                existente.Nombre = obj.Nombre;
                existente.Tipo_calendario = obj.Tipo_calendario;
                existente.Orden = obj.Orden;
                existente.Activo = obj.Activo;

                // Los cultos guardan una copia del nombre: se mantiene al día.
                _context.RequerimientosCulto
                    .Where(q => q.id_rol == obj.ID)
                    .ExecuteUpdate(s => s.SetProperty(q => q.rol_nombre, obj.Nombre));

                _context.SaveChanges();
                mensaje = "Rol actualizado.";
                return existente.ID;
            }
            catch (Exception ex)
            {
                mensaje = "Error al guardar el rol: " + ErrorHelper.Mensaje(ex);
                return 0;
            }
        }

        public int CultosQueLoUsan(int idRol) =>
            _context.RequerimientosCulto.Where(q => q.id_rol == idRol).Select(q => q.id_culto).Distinct().Count();

        /// <summary>Borra el rol y se lo quita a las personas que lo tenían.</summary>
        public bool Eliminar(int idRol, out string mensaje)
        {
            mensaje = string.Empty;
            using var transaccion = _context.Database.BeginTransaction();
            try
            {
                _context.MiembroRoles.Where(mr => mr.ID_rol == idRol).ExecuteDelete();
                _context.RolesServicio.Where(r => r.ID == idRol).ExecuteDelete();
                transaccion.Commit();
                mensaje = "Rol eliminado.";
                return true;
            }
            catch (Exception ex)
            {
                transaccion.Rollback();
                mensaje = "Error al eliminar el rol: " + ErrorHelper.Mensaje(ex);
                return false;
            }
        }

        #endregion

        #region Roles de los miembros

        /// <summary>Miembros de un ministerio con los roles que tienen en él.</summary>
        public List<MiembroServicioDTO> ListarMiembrosMinisterio(int idMinisterio, int sedeId)
        {
            var miembros = (from z in _context.Miembros_Zona_Grupo_Ministerio
                            join m in _context.Miembros on z.ID_miembro equals m.id_miembro
                            where z.ID_ministerio == idMinisterio
                                  && (sedeId == Sedes.TodasLasSedes || m.id_sede == sedeId)
                            select new { m.id_miembro, m.numero_miembro, m.nombre_miembro, m.apellidos_miembro })
                           .AsNoTracking()
                           .ToList()
                           .GroupBy(x => x.id_miembro)
                           .Select(g => g.First())
                           .ToList();

            var roles = (from mr in _context.MiembroRoles
                         join r in _context.RolesServicio on mr.ID_rol equals r.ID
                         where r.Tipo_ambito == AmbitoRol.Ministerio && r.ID_ambito == idMinisterio
                         select new { mr.ID_miembro, r.ID, r.Nombre, r.Orden })
                        .AsNoTracking()
                        .ToList()
                        .GroupBy(x => x.ID_miembro)
                        .ToDictionary(g => g.Key, g => g.OrderBy(x => x.Orden).ThenBy(x => x.Nombre).ToList());

            return miembros
                .Select(m =>
                {
                    var suyos = roles.TryGetValue(m.id_miembro, out var l) ? l : new();
                    return new MiembroServicioDTO
                    {
                        id_miembro = m.id_miembro,
                        numero_miembro = m.numero_miembro,
                        nombre_miembro = m.nombre_miembro,
                        apellidos_miembro = m.apellidos_miembro,
                        id_ministerio = idMinisterio,
                        ids_roles = suyos.Select(x => x.ID).ToList(),
                        roles = suyos.Select(x => x.Nombre).ToList()
                    };
                })
                .OrderBy(m => m.apellidos_miembro)
                .ThenBy(m => m.nombre_miembro)
                .ToList();
        }

        public bool PerteneceAMinisterio(int idMiembro, int idMinisterio) =>
            _context.Miembros_Zona_Grupo_Ministerio.Any(z => z.ID_miembro == idMiembro && z.ID_ministerio == idMinisterio);

        public bool PerteneceAAmbito(int idMiembro, string tipo, int idAmbito) => tipo switch
        {
            AmbitoRol.Ministerio => PerteneceAMinisterio(idMiembro, idAmbito),
            AmbitoRol.Grupo => _context.Miembros_Zona_Grupo_Ministerio.Any(z => z.ID_miembro == idMiembro && z.ID_grupo == idAmbito),
            AmbitoRol.Zona => _context.Miembros_Zona_Grupo_Ministerio.Any(z => z.ID_miembro == idMiembro && z.ID_zona == idAmbito),
            _ => false
        };

        /// <summary>
        /// Deja al miembro exactamente con estos roles en el ámbito (quita los que no
        /// vengan). Si es un ministerio y aún no pertenece a él, lo añade.
        /// </summary>
        public bool GuardarRolesMiembro(int idMiembro, string tipo, int idAmbito, List<int> idsRoles,
                                        int sedeId, out string mensaje)
        {
            mensaje = string.Empty;
            using var transaccion = _context.Database.BeginTransaction();
            try
            {
                if (tipo == AmbitoRol.Ministerio && !PerteneceAMinisterio(idMiembro, idAmbito))
                {
                    _context.Miembros_Zona_Grupo_Ministerio.Add(new Miembro_zona_grupo_ministerio
                    {
                        ID_miembro = idMiembro,
                        ID_ministerio = idAmbito,
                        ID_sede = sedeId
                    });
                }

                var idsDelAmbito = _context.RolesServicio
                    .Where(r => r.Tipo_ambito == tipo && r.ID_ambito == idAmbito)
                    .Select(r => r.ID)
                    .ToList();

                var actuales = _context.MiembroRoles
                    .Where(mr => mr.ID_miembro == idMiembro && idsDelAmbito.Contains(mr.ID_rol))
                    .ToList();

                _context.MiembroRoles.RemoveRange(actuales.Where(a => !idsRoles.Contains(a.ID_rol)));

                foreach (var idRol in idsRoles.Distinct().Where(id => actuales.All(a => a.ID_rol != id)))
                    _context.MiembroRoles.Add(new MiembroRol { ID_miembro = idMiembro, ID_rol = idRol });

                _context.SaveChanges();
                transaccion.Commit();
                mensaje = "Roles guardados.";
                return true;
            }
            catch (Exception ex)
            {
                transaccion.Rollback();
                mensaje = "Error al guardar los roles: " + ErrorHelper.Mensaje(ex);
                return false;
            }
        }

        /// <summary>Saca al miembro del ministerio y le quita los roles que tenía en él.</summary>
        public bool QuitarDeMinisterio(int idMiembro, int idMinisterio, out string mensaje)
        {
            mensaje = string.Empty;
            using var transaccion = _context.Database.BeginTransaction();
            try
            {
                var idsDelAmbito = _context.RolesServicio
                    .Where(r => r.Tipo_ambito == AmbitoRol.Ministerio && r.ID_ambito == idMinisterio)
                    .Select(r => r.ID)
                    .ToList();
                _context.MiembroRoles
                    .Where(mr => mr.ID_miembro == idMiembro && idsDelAmbito.Contains(mr.ID_rol))
                    .ExecuteDelete();

                var filas = _context.Miembros_Zona_Grupo_Ministerio
                    .Where(z => z.ID_miembro == idMiembro && z.ID_ministerio == idMinisterio)
                    .ToList();
                foreach (var fila in filas)
                {
                    // Una fila puede llevar también su zona o grupo: esos se conservan.
                    if (fila.ID_zona == 0 && fila.ID_grupo == 0)
                    {
                        _context.Miembros_Zona_Grupo_Ministerio.Remove(fila);
                    }
                    else
                    {
                        fila.ID_ministerio = 0;
                        fila.rol_servicio = null;
                        fila.es_ministra = "No";
                    }
                }

                _context.SaveChanges();
                transaccion.Commit();
                mensaje = "Miembro quitado del ministerio.";
                return true;
            }
            catch (Exception ex)
            {
                transaccion.Rollback();
                mensaje = "Error al quitar al miembro: " + ErrorHelper.Mensaje(ex);
                return false;
            }
        }

        #endregion
    }
}
