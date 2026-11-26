using CapaDatos;
using CapaEntidad;

namespace CapaNegocio
{
    public class CN_RolServicio
    {
        private readonly CD_RolServicio _cd;

        public CN_RolServicio(CD_RolServicio cd) => _cd = cd;

        public List<AmbitoRolDTO> ListarAmbitos(int sedeId) => _cd.ListarAmbitos(sedeId);

        public List<RolServicioDTO> Listar(int sedeId, string? tipo = null, int? idAmbito = null, bool soloActivos = false)
            => _cd.Listar(sedeId, string.IsNullOrWhiteSpace(tipo) ? null : tipo, idAmbito, soloActivos);

        /// <summary>Crea o edita un rol. Devuelve su ID, o 0 si no se pudo.</summary>
        public int Guardar(RolServicio obj, int sedeId, out string mensaje)
        {
            mensaje = string.Empty;
            obj.Nombre = (obj.Nombre ?? "").Trim();

            if (obj.Nombre.Length == 0)
            {
                mensaje = "El nombre del rol es obligatorio.";
                return 0;
            }
            if (obj.Nombre.Length > 60)
            {
                mensaje = "El nombre del rol no puede pasar de 60 caracteres.";
                return 0;
            }
            if (obj.Tipo_calendario is not (null or 1 or 2 or 3))
            {
                mensaje = "Tipo de calendario no válido.";
                return 0;
            }

            if (obj.ID == 0)
            {
                if (!AmbitoRol.EsValido(obj.Tipo_ambito))
                {
                    mensaje = "Elige una zona, grupo o ministerio.";
                    return 0;
                }
                var ambito = _cd.ObtenerAmbito(obj.Tipo_ambito, obj.ID_ambito, out int sedeAmbito);
                if (ambito == null)
                {
                    mensaje = "Esa zona, grupo o ministerio no existe.";
                    return 0;
                }
                if (sedeId != Sedes.TodasLasSedes && sedeAmbito != sedeId)
                {
                    mensaje = "Esa zona, grupo o ministerio es de otra sede.";
                    return 0;
                }
                obj.ID_sede = sedeAmbito;
            }
            else
            {
                var existente = _cd.Obtener(obj.ID);
                if (existente == null)
                {
                    mensaje = "Ese rol ya no existe.";
                    return 0;
                }
                if (sedeId != Sedes.TodasLasSedes && existente.ID_sede != sedeId)
                {
                    mensaje = "Ese rol es de otra sede.";
                    return 0;
                }
                obj.Tipo_ambito = existente.Tipo_ambito;
                obj.ID_ambito = existente.ID_ambito;
            }

            if (_cd.ExisteNombre(obj.Tipo_ambito, obj.ID_ambito, obj.Nombre, obj.ID))
            {
                mensaje = $"Ya existe el rol \"{obj.Nombre}\" en ese ámbito.";
                return 0;
            }

            return _cd.Guardar(obj, out mensaje);
        }

        public bool Eliminar(int idRol, int sedeId, out string mensaje)
        {
            var rol = _cd.Obtener(idRol);
            if (rol == null)
            {
                mensaje = "Ese rol ya no existe.";
                return false;
            }
            if (sedeId != Sedes.TodasLasSedes && rol.ID_sede != sedeId)
            {
                mensaje = "Ese rol es de otra sede.";
                return false;
            }

            // Borrarlo dejaría al culto pidiendo un rol que no existe: mejor desactivarlo.
            int cultos = _cd.CultosQueLoUsan(idRol);
            if (cultos > 0)
            {
                mensaje = cultos == 1
                    ? "Un culto pide este rol. Quítalo del culto en Ajustes → Servicios o desactiva el rol."
                    : $"{cultos} cultos piden este rol. Quítalo de esos cultos en Ajustes → Servicios o desactiva el rol.";
                return false;
            }

            return _cd.Eliminar(idRol, out mensaje);
        }

        #region Roles de los miembros

        public List<MiembroServicioDTO> ListarMiembrosMinisterio(int idMinisterio, int sedeId)
            => _cd.ListarMiembrosMinisterio(idMinisterio, sedeId);

        /// <summary>
        /// Deja al miembro con estos roles en la zona, grupo o ministerio. En un
        /// ministerio, si aún no pertenece, lo añade; en una zona o grupo tiene que
        /// pertenecer ya (eso se decide en su ficha).
        /// </summary>
        public bool GuardarRolesMiembro(int idMiembro, string tipo, int idAmbito, List<int>? idsRoles,
                                        int sedeId, bool esNuevo, out string mensaje)
        {
            mensaje = string.Empty;
            idsRoles = (idsRoles ?? new()).Distinct().ToList();

            if (idMiembro <= 0)
            {
                mensaje = "Selecciona un miembro de la lista de búsqueda.";
                return false;
            }
            int sedeAmbito = 0;
            if (!AmbitoRol.EsValido(tipo) || _cd.ObtenerAmbito(tipo, idAmbito, out sedeAmbito) == null)
            {
                mensaje = "Esa zona, grupo o ministerio no existe.";
                return false;
            }
            if (sedeId != Sedes.TodasLasSedes && sedeAmbito != sedeId)
            {
                mensaje = "Esa zona, grupo o ministerio es de otra sede.";
                return false;
            }
            if (!idsRoles.Any())
            {
                mensaje = "Marca al menos un rol.";
                return false;
            }

            var roles = _cd.Obtener(idsRoles);
            if (roles.Count != idsRoles.Count || roles.Any(r => r.Tipo_ambito != tipo || r.ID_ambito != idAmbito))
            {
                mensaje = "Alguno de los roles no es de este ámbito.";
                return false;
            }

            if (tipo == AmbitoRol.Ministerio)
            {
                if (esNuevo && _cd.PerteneceAMinisterio(idMiembro, idAmbito))
                {
                    mensaje = "Este miembro ya está en el ministerio. Edítalo en la tabla para cambiar sus roles.";
                    return false;
                }
            }
            else if (!_cd.PerteneceAAmbito(idMiembro, tipo, idAmbito))
            {
                mensaje = tipo == AmbitoRol.Zona
                    ? "El miembro no pertenece a esa zona."
                    : "El miembro no pertenece a ese grupo.";
                return false;
            }

            // La pertenencia nueva se apunta en la sede del ministerio, no en la de la
            // sesión, que puede ser "todas las sedes".
            return _cd.GuardarRolesMiembro(idMiembro, tipo, idAmbito, idsRoles, sedeAmbito, out mensaje);
        }

        public bool QuitarDeMinisterio(int idMiembro, int idMinisterio, out string mensaje)
            => _cd.QuitarDeMinisterio(idMiembro, idMinisterio, out mensaje);

        #endregion
    }
}
