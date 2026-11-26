using CapaEntidad;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CapaDatos
{
    /// <summary>
    /// Módulo Redes: cuentas en redes sociales, quién tiene acceso, biblioteca de
    /// logos, flyers y conexión con Canva.
    /// </summary>
    /// <remarks>
    /// Las sedes: un registro con ID_sede = 1000 (creado desde "Todas las sedes") se
    /// ve desde cualquier sede de la iglesia.
    /// </remarks>
    public class CD_Redes
    {
        private readonly AppDbContext _context;

        public CD_Redes(AppDbContext context) => _context = context;

        private static bool EnSede(int idSedeRegistro, int sedeID) =>
            sedeID == Sedes.TodasLasSedes || idSedeRegistro == sedeID || idSedeRegistro == Sedes.TodasLasSedes;

        #region Catálogos para los combos

        public object Catalogos(int sedeID) => new
        {
            grupos = _context.Grupos.AsNoTracking()
                .Where(g => sedeID == Sedes.TodasLasSedes || g.ID_sede == sedeID)
                .OrderBy(g => g.Descripcion)
                .Select(g => new { id = g.ID_grupo, nombre = g.Descripcion ?? "" }).ToList(),
            ministerios = _context.Ministerios.AsNoTracking()
                .Where(m => sedeID == Sedes.TodasLasSedes || m.ID_sede == sedeID)
                .OrderBy(m => m.Descripcion)
                .Select(m => new { id = m.ID, nombre = m.Descripcion ?? "" }).ToList(),
            zonas = _context.Zona.AsNoTracking()
                .Where(z => sedeID == Sedes.TodasLasSedes || z.ID_sede == sedeID)
                .OrderBy(z => z.nombre_zona)
                .Select(z => new { id = z.ID_zona, nombre = z.nombre_zona ?? "" }).ToList()
        };

        public List<object> BuscarMiembros(int sedeID, string term)
        {
            if (string.IsNullOrWhiteSpace(term)) return new List<object>();
            var t = term.Trim().ToLower();
            return _context.Miembros.AsNoTracking()
                .Where(m => sedeID == Sedes.TodasLasSedes || m.id_sede == sedeID)
                .Where(m => (m.nombre_miembro != null && m.nombre_miembro.ToLower().Contains(t)) ||
                            (m.apellidos_miembro != null && m.apellidos_miembro.ToLower().Contains(t)))
                .OrderBy(m => m.nombre_miembro)
                .Take(10)
                .Select(m => (object)new
                {
                    id = m.id_miembro,
                    nombre = ((m.nombre_miembro ?? "") + " " + (m.apellidos_miembro ?? "")).Trim()
                })
                .ToList();
        }

        #endregion

        #region Redes sociales

        public List<object> ListarRedes(int sedeID)
        {
            var redes = _context.RedesSociales.AsNoTracking()
                .Where(r => sedeID == Sedes.TodasLasSedes || r.ID_sede == sedeID || r.ID_sede == Sedes.TodasLasSedes)
                .OrderBy(r => r.Plataforma).ThenBy(r => r.Nombre_cuenta)
                .ToList();
            if (redes.Count == 0) return new List<object>();

            var ids = redes.Select(r => r.ID).ToList();
            var grupos = _context.Grupos.AsNoTracking().ToDictionary(g => g.ID_grupo, g => g.Descripcion ?? "");
            var ministerios = _context.Ministerios.AsNoTracking().ToDictionary(m => m.ID, m => m.Descripcion ?? "");
            var zonas = _context.Zona.AsNoTracking().ToDictionary(z => z.ID_zona, z => z.nombre_zona ?? "");

            var accesos = (from a in _context.RedesSocialesAcceso.AsNoTracking()
                           join m in _context.Miembros on a.ID_miembro equals m.id_miembro
                           where ids.Contains(a.ID_red)
                           orderby m.nombre_miembro, m.apellidos_miembro
                           select new
                           {
                               a.ID,
                               a.ID_red,
                               a.ID_miembro,
                               a.Rol,
                               nombre = ((m.nombre_miembro ?? "") + " " + (m.apellidos_miembro ?? "")).Trim()
                           })
                          .ToList()
                          .GroupBy(a => a.ID_red)
                          .ToDictionary(g => g.Key, g => g.Select(a => new { id = a.ID, id_miembro = a.ID_miembro, a.nombre, rol = a.Rol }).ToList());

            return redes.Select(r => (object)new
            {
                id = r.ID,
                plataforma = r.Plataforma,
                nombre_cuenta = r.Nombre_cuenta,
                url = r.Url,
                id_grupo = r.ID_grupo,
                id_ministerio = r.ID_ministerio,
                id_zona = r.ID_zona,
                // De quién es la cuenta, para la columna "Pertenece a"
                pertenece = r.ID_grupo is int g && grupos.TryGetValue(g, out var ng) ? "Grupo: " + ng
                          : r.ID_ministerio is int mi && ministerios.TryGetValue(mi, out var nm) ? "Ministerio: " + nm
                          : r.ID_zona is int z && zonas.TryGetValue(z, out var nz) ? "Zona: " + nz
                          : "Iglesia",
                descripcion = r.Descripcion,
                activa = r.Activa,
                accesos = accesos.TryGetValue(r.ID, out var lista) ? (object)lista : Array.Empty<object>()
            }).ToList();
        }

        public bool GuardarRed(RedSocial obj, int sedeID, out string mensaje)
        {
            try
            {
                if (obj.ID == 0)
                {
                    obj.ID_sede = sedeID;
                    obj.Fecha_alta = DateTime.Now;
                    _context.RedesSociales.Add(obj);
                }
                else
                {
                    var actual = _context.RedesSociales.FirstOrDefault(r => r.ID == obj.ID);
                    if (actual == null || !EnSede(actual.ID_sede, sedeID))
                    {
                        mensaje = "Red social no encontrada.";
                        return false;
                    }
                    actual.Plataforma = obj.Plataforma;
                    actual.Nombre_cuenta = obj.Nombre_cuenta;
                    actual.Url = obj.Url;
                    actual.ID_grupo = obj.ID_grupo;
                    actual.ID_ministerio = obj.ID_ministerio;
                    actual.ID_zona = obj.ID_zona;
                    actual.Descripcion = obj.Descripcion;
                    actual.Activa = obj.Activa;
                }
                _context.SaveChanges();
                mensaje = "Red social guardada correctamente.";
                return true;
            }
            catch (Exception ex)
            {
                mensaje = "Error al guardar la red social: " + ErrorHelper.Mensaje(ex);
                return false;
            }
        }

        public bool EliminarRed(int id, int sedeID, out string mensaje)
        {
            try
            {
                var red = _context.RedesSociales.FirstOrDefault(r => r.ID == id);
                if (red == null || !EnSede(red.ID_sede, sedeID))
                {
                    mensaje = "Red social no encontrada.";
                    return false;
                }
                // Los accesos caen por la FK en cascada; los flyers quedan sin red (SET NULL)
                _context.RedesSocialesAcceso.RemoveRange(_context.RedesSocialesAcceso.Where(a => a.ID_red == id));
                _context.RedesSociales.Remove(red);
                _context.SaveChanges();
                mensaje = "Red social eliminada.";
                return true;
            }
            catch (Exception ex)
            {
                mensaje = "Error al eliminar la red social: " + ErrorHelper.Mensaje(ex);
                return false;
            }
        }

        public bool AgregarAcceso(int idRed, int idMiembro, string rol, int sedeID, out string mensaje)
        {
            try
            {
                var red = _context.RedesSociales.AsNoTracking().FirstOrDefault(r => r.ID == idRed);
                if (red == null || !EnSede(red.ID_sede, sedeID))
                {
                    mensaje = "Red social no encontrada.";
                    return false;
                }
                if (!_context.Miembros.Any(m => m.id_miembro == idMiembro))
                {
                    mensaje = "El miembro no existe.";
                    return false;
                }
                var existente = _context.RedesSocialesAcceso.FirstOrDefault(a => a.ID_red == idRed && a.ID_miembro == idMiembro);
                if (existente != null)
                    existente.Rol = rol; // volver a añadirlo cambia el rol
                else
                    _context.RedesSocialesAcceso.Add(new RedSocialAcceso { ID_red = idRed, ID_miembro = idMiembro, Rol = rol });

                _context.SaveChanges();
                mensaje = existente != null ? "Rol actualizado." : "Acceso añadido.";
                return true;
            }
            catch (Exception ex)
            {
                mensaje = "Error al añadir el acceso: " + ErrorHelper.Mensaje(ex);
                return false;
            }
        }

        public bool QuitarAcceso(int id, int sedeID, out string mensaje)
        {
            try
            {
                var acceso = _context.RedesSocialesAcceso.FirstOrDefault(a => a.ID == id);
                var red = acceso == null ? null : _context.RedesSociales.AsNoTracking().FirstOrDefault(r => r.ID == acceso.ID_red);
                if (acceso == null || red == null || !EnSede(red.ID_sede, sedeID))
                {
                    mensaje = "Acceso no encontrado.";
                    return false;
                }
                _context.RedesSocialesAcceso.Remove(acceso);
                _context.SaveChanges();
                mensaje = "Acceso quitado.";
                return true;
            }
            catch (Exception ex)
            {
                mensaje = "Error al quitar el acceso: " + ErrorHelper.Mensaje(ex);
                return false;
            }
        }

        #endregion

        #region Logos

        public List<object> ListarLogos() =>
            _context.FlyerLogos.AsNoTracking()
                .OrderBy(l => l.Nombre)
                .Select(l => (object)new
                {
                    id = l.ID,
                    nombre = l.Nombre,
                    posicion_defecto = l.Posicion_defecto,
                    tamano_bytes = l.Tamano_bytes
                })
                .ToList();

        public FlyerLogo? ObtenerLogo(int id) => _context.FlyerLogos.FirstOrDefault(l => l.ID == id);

        public int RegistrarLogo(FlyerLogo logo)
        {
            _context.FlyerLogos.Add(logo);
            _context.SaveChanges();
            return logo.ID;
        }

        public bool ActualizarLogo(int id, string nombre, string? posicion, out string mensaje)
        {
            var logo = _context.FlyerLogos.FirstOrDefault(l => l.ID == id);
            if (logo == null) { mensaje = "Logo no encontrado."; return false; }
            logo.Nombre = nombre;
            logo.Posicion_defecto = posicion;
            _context.SaveChanges();
            mensaje = "Logo actualizado.";
            return true;
        }

        /// <summary>Borra la fila y devuelve la clave del fichero para que la capa web lo borre.</summary>
        public string? EliminarLogo(int id, out string mensaje)
        {
            try
            {
                var logo = _context.FlyerLogos.FirstOrDefault(l => l.ID == id);
                if (logo == null) { mensaje = "Logo no encontrado."; return null; }
                _context.FlyerLogosPosicion.RemoveRange(_context.FlyerLogosPosicion.Where(p => p.ID_logo == id));
                _context.FlyerLogos.Remove(logo);
                _context.SaveChanges();
                mensaje = "Logo eliminado.";
                return logo.Clave_almacen;
            }
            catch (Exception ex)
            {
                mensaje = "Error al eliminar el logo: " + ErrorHelper.Mensaje(ex);
                return null;
            }
        }

        public void GuardarAssetLogo(int idLogo, string assetId)
        {
            var logo = _context.FlyerLogos.FirstOrDefault(l => l.ID == idLogo);
            if (logo == null) return;
            logo.Canva_asset_id = assetId;
            _context.SaveChanges();
        }

        #endregion

        #region Flyers

        public List<object> ListarFlyers(int sedeID)
        {
            var zonas = _context.Zona.AsNoTracking().ToDictionary(z => z.ID_zona, z => z.nombre_zona ?? "");
            var plantillas = _context.CanvaPlantillas.AsNoTracking().ToDictionary(p => p.ID, p => p.Nombre);

            return _context.Flyers.AsNoTracking()
                .Where(f => sedeID == Sedes.TodasLasSedes || f.ID_sede == sedeID || f.ID_sede == Sedes.TodasLasSedes)
                .OrderByDescending(f => f.Fecha_evento).ThenByDescending(f => f.ID)
                .ToList()
                .Select(f => (object)new
                {
                    id = f.ID,
                    titulo = f.Titulo,
                    campana = f.Campana,
                    tipo_evento = f.Tipo_evento,
                    fecha_evento = f.Fecha_evento.ToString("yyyy-MM-dd"),
                    zona = f.ID_zona is int z && zonas.TryGetValue(z, out var nz) ? nz : null,
                    plantilla = f.ID_plantilla is int p && plantillas.TryGetValue(p, out var np) ? np : null,
                    formato = f.Formato,
                    estado = f.Estado,
                    canva_edit_url = f.Canva_edit_url,
                    tiene_imagen = f.Imagen_clave_almacen != null,
                    error = f.Error_mensaje
                })
                .ToList();
        }

        public Flyer? ObtenerFlyer(int id, int sedeID)
        {
            var f = _context.Flyers.FirstOrDefault(x => x.ID == id);
            return f != null && EnSede(f.ID_sede, sedeID) ? f : null;
        }

        public Dictionary<string, int> LogosDeFlyer(int idFlyer) =>
            _context.FlyerLogosPosicion.AsNoTracking()
                .Where(p => p.ID_flyer == idFlyer)
                .ToDictionary(p => p.Posicion, p => p.ID_logo);

        public int GuardarFlyer(Flyer obj, Dictionary<string, int> logos, int sedeID, int idUsuario, out string mensaje)
        {
            using var tx = _context.Database.BeginTransaction();
            try
            {
                Flyer destino;
                if (obj.ID == 0)
                {
                    destino = obj;
                    destino.ID_sede = sedeID;
                    destino.Creado_por = idUsuario;
                    destino.Fecha_creacion = DateTime.Now;
                    destino.Estado = "borrador";
                    _context.Flyers.Add(destino);
                }
                else
                {
                    var actual = ObtenerFlyer(obj.ID, sedeID);
                    if (actual == null) { mensaje = "Flyer no encontrado."; return 0; }
                    destino = actual;
                    destino.Titulo = obj.Titulo;
                    destino.Subtitulo = obj.Subtitulo;
                    destino.Tipo_evento = obj.Tipo_evento;
                    destino.Campana = obj.Campana;
                    destino.Nombre_iglesia = obj.Nombre_iglesia;
                    destino.Fecha_evento = obj.Fecha_evento;
                    destino.Hora_inicio = obj.Hora_inicio;
                    destino.Hora_fin = obj.Hora_fin;
                    destino.Horario_texto = obj.Horario_texto;
                    destino.Lugar = obj.Lugar;
                    destino.ID_zona = obj.ID_zona;
                    destino.ID_grupo = obj.ID_grupo;
                    destino.ID_ministerio = obj.ID_ministerio;
                    destino.Predicador = obj.Predicador;
                    destino.Frase = obj.Frase;
                    destino.Llamada_accion = obj.Llamada_accion;
                    destino.Formato = obj.Formato;
                    destino.ID_red = obj.ID_red;
                    destino.ID_plantilla = obj.ID_plantilla;
                    destino.Fondo_auto = obj.Fondo_auto;
                    destino.Fondo_descripcion = obj.Fondo_descripcion;
                    // Cambian los datos: el diseño anterior de Canva ya no los refleja
                    if (destino.Estado == "generado") destino.Estado = "borrador";
                }
                _context.SaveChanges();

                // Logos: se dejan exactamente los recibidos
                var idsLogo = logos.Values.Distinct().ToList();
                var validos = _context.FlyerLogos.Where(l => idsLogo.Contains(l.ID)).Select(l => l.ID).ToHashSet();
                _context.FlyerLogosPosicion.RemoveRange(_context.FlyerLogosPosicion.Where(p => p.ID_flyer == destino.ID));
                foreach (var (posicion, idLogo) in logos)
                {
                    if (!Flyer.Posiciones.Contains(posicion) || !validos.Contains(idLogo)) continue;
                    _context.FlyerLogosPosicion.Add(new FlyerLogoPosicion { ID_flyer = destino.ID, ID_logo = idLogo, Posicion = posicion });
                }
                _context.SaveChanges();
                tx.Commit();

                mensaje = "Flyer guardado correctamente.";
                return destino.ID;
            }
            catch (Exception ex)
            {
                tx.Rollback();
                mensaje = "Error al guardar el flyer: " + ErrorHelper.Mensaje(ex);
                return 0;
            }
        }

        public void ActualizarFlyer(Flyer flyer) => _context.SaveChanges();

        /// <summary>Borra el flyer y devuelve las claves de sus ficheros (fondo e imagen) para borrarlos.</summary>
        public List<string> EliminarFlyer(int id, int sedeID, out bool ok, out string mensaje)
        {
            ok = false;
            var claves = new List<string>();
            try
            {
                var f = ObtenerFlyer(id, sedeID);
                if (f == null) { mensaje = "Flyer no encontrado."; return claves; }
                if (f.Fondo_clave_almacen != null) claves.Add(f.Fondo_clave_almacen);
                if (f.Imagen_clave_almacen != null) claves.Add(f.Imagen_clave_almacen);
                _context.FlyerLogosPosicion.RemoveRange(_context.FlyerLogosPosicion.Where(p => p.ID_flyer == id));
                _context.Flyers.Remove(f);
                _context.SaveChanges();
                ok = true;
                mensaje = "Flyer eliminado.";
            }
            catch (Exception ex)
            {
                mensaje = "Error al eliminar el flyer: " + ErrorHelper.Mensaje(ex);
            }
            return claves;
        }

        /// <summary>Nombres de zona, grupo y ministerio de un flyer, para rellenar la plantilla.</summary>
        public (string? zona, string? grupo, string? ministerio) NombresOrganizador(Flyer f) => (
            f.ID_zona is int z ? _context.Zona.AsNoTracking().Where(x => x.ID_zona == z).Select(x => x.nombre_zona).FirstOrDefault() : null,
            f.ID_grupo is int g ? _context.Grupos.AsNoTracking().Where(x => x.ID_grupo == g).Select(x => x.Descripcion).FirstOrDefault() : null,
            f.ID_ministerio is int m ? _context.Ministerios.AsNoTracking().Where(x => x.ID == m).Select(x => x.Descripcion).FirstOrDefault() : null);

        #endregion

        #region Canva

        public CanvaConexion? ObtenerConexion() => _context.CanvaConexiones.FirstOrDefault();

        public void GuardarConexion(CanvaConexion conexion)
        {
            if (conexion.ID == 0) _context.CanvaConexiones.Add(conexion);
            _context.SaveChanges();
        }

        public void EliminarConexion()
        {
            _context.CanvaConexiones.RemoveRange(_context.CanvaConexiones);
            // Los assets subidos eran de esa cuenta: con otra cuenta no sirven
            foreach (var l in _context.FlyerLogos) l.Canva_asset_id = null;
            foreach (var f in _context.Flyers.Where(f => f.Fondo_canva_asset_id != null))
            {
                f.Fondo_canva_asset_id = null;
                // Una imagen elegida de la carpeta de Canva solo existía como asset de esa
                // cuenta (un diseño exportado sí tiene fichero y se puede volver a subir)
                if (f.Fondo_origen == Flyer.OrigenCanva && f.Fondo_clave_almacen == null)
                { f.Fondo_origen = null; f.Fondo_credito = null; f.Fondo_credito_url = null; }
            }
            _context.SaveChanges();
        }

        public List<CanvaPlantilla> ListarPlantillas(bool soloActivas) =>
            _context.CanvaPlantillas.AsNoTracking()
                .Where(p => !soloActivas || p.Activa)
                .OrderBy(p => p.Nombre)
                .ToList();

        public CanvaPlantilla? ObtenerPlantilla(int id) => _context.CanvaPlantillas.AsNoTracking().FirstOrDefault(p => p.ID == id);

        /// <summary>Inserta o actualiza las plantillas recibidas de Canva y desactiva las que ya no están.</summary>
        public int SincronizarPlantillas(List<CanvaPlantilla> deCanva)
        {
            var actuales = _context.CanvaPlantillas.ToList();
            var idsCanva = deCanva.Select(p => p.Brand_template_id).ToHashSet();

            foreach (var p in deCanva)
            {
                var existente = actuales.FirstOrDefault(a => a.Brand_template_id == p.Brand_template_id);
                if (existente == null)
                {
                    p.Fecha_sync = DateTime.Now;
                    _context.CanvaPlantillas.Add(p);
                }
                else
                {
                    existente.Nombre = p.Nombre;
                    existente.Campos = p.Campos;
                    existente.Miniatura_url = p.Miniatura_url;
                    existente.Activa = true;
                    existente.Fecha_sync = DateTime.Now;
                }
            }
            foreach (var a in actuales.Where(a => !idsCanva.Contains(a.Brand_template_id)))
                a.Activa = false;

            _context.SaveChanges();
            return deCanva.Count;
        }

        #endregion
    }
}
