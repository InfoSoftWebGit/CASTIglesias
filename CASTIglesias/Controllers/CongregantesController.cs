using CapaEntidad;
using CapaNegocio;
using CASTIglesias.Filters;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace CASTIglesias.Controllers
{
    #region Constructor
    public class CongregantesController(
        CN_Miembros negocioMiembros,
        CN_Familias cnFamilias,
        CN_Zonas cnZonas,
        CN_Grupos cnGrupos,
        CN_Sedes cnSedes,
        CN_Provincia cnProvincia,
        CN_Ministerio cnMinisterio,
        CN_Municipio cnMunicipio,
        CN_ConfigDiezmo cnConfigDiezmo,
        CN_Seguimiento cnSeguimiento,
        CN_DetalleSeguimiento cnDetalleSeguimiento,
        CN_SeguimientoConfig cnSeguimientoConfig,
        CN_Lideres cnLideres,
        CN_Matrimonio cnMatrimonio,
        CN_Jovenes cnJovenes,
        CN_ConfigJovenes cnConfigJovenes,
        CN_ZonaDiscipulado cnZonaDiscipulado,
        CN_Permisos negocioPermisos) : BaseController(cnSedes, negocioPermisos)

    {
        private readonly CN_Miembros _cnMiembros = negocioMiembros;
        private readonly CN_Provincia _cnProvincias = cnProvincia;
        private readonly CN_Municipio _cnMunicipios = cnMunicipio;
        private readonly CN_Grupos _cnGrupos = cnGrupos;
        private readonly CN_Ministerio _cnMinisterio = cnMinisterio;
        private readonly CN_Familias _cnFamilias = cnFamilias;
        private readonly CN_Zonas _cnZonas = cnZonas;
        private readonly CN_Sedes _cnSedes = cnSedes;
        private readonly CN_ConfigDiezmo _cnConfigDiezmo = cnConfigDiezmo;
        private readonly CN_Seguimiento _cnSeguimiento = cnSeguimiento;
        private readonly CN_DetalleSeguimiento _cnDetalleSeguimiento = cnDetalleSeguimiento;
        private readonly CN_SeguimientoConfig _cnSeguimientoConfig = cnSeguimientoConfig;
        private readonly CN_Lideres _cnLideres = cnLideres;
        private readonly CN_Matrimonio _cnMatrimonio = cnMatrimonio;
        private readonly CN_Jovenes _cnJovenes = cnJovenes;
        private readonly CN_ConfigJovenes _cnConfigJovenes = cnConfigJovenes;
        private readonly CN_ZonaDiscipulado _cnZonaDiscipulado = cnZonaDiscipulado;
        #endregion Constructor

        #region Permisos por registro
        // Visitantes, Simpatizantes, En proceso y Miembros comparten acciones (eliminar,
        // avanzar/retroceder estado, guardar). El permiso se decide por el estado REAL del
        // congregante en la BBDD, no por la pantalla que hace la llamada: si no, quien solo
        // puede eliminar visitantes podría eliminar miembros llamando a la misma acción.
        private static readonly Dictionary<string, string> ModuloPorEstado = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Visitante"] = nameof(Permisos.Visitantes),
            ["Simpatizante"] = nameof(Permisos.Simpatizantes),
            ["Proceso"] = nameof(Permisos.Proceso),
            ["Miembro"] = nameof(Permisos.Miembros)
        };

        // Las zonas de discipulado comparten vista y acciones; cada tipo tiene su permiso
        private static readonly Dictionary<string, string> ModuloPorTipoZona = new(StringComparer.OrdinalIgnoreCase)
        {
            ["hombres"] = nameof(Permisos.Hombres),
            ["mujeres"] = nameof(Permisos.Mujeres),
            ["ninos"] = nameof(Permisos.Ninos)
        };

        /// <param name="estado">Estado del congregante (Visitante, Simpatizante...).</param>
        /// <param name="sufijo">"CrearEditar" o "Eliminar".</param>
        private bool TienePermisoSobreEstado(string? estado, string sufijo)
        {
            // Estados desconocidos se tratan como Miembro, el permiso más restrictivo
            var modulo = estado != null && ModuloPorEstado.TryGetValue(estado.Trim(), out var m)
                ? m
                : nameof(Permisos.Miembros);
            return TienePermiso(modulo + sufijo);
        }

        private bool TienePermisoSobreCongregante(int idMiembro, string sufijo)
        {
            // El filtro por iglesia hace que un ID de otra iglesia "no exista": se deniega
            var estado = _cnMiembros.ObtenerEstadoMiembro(idMiembro, out bool existe);
            return existe && TienePermisoSobreEstado(estado, sufijo);
        }

        private bool TienePermisoSobreZona(string? tipo, string sufijo) =>
            tipo != null && ModuloPorTipoZona.TryGetValue(tipo, out var modulo) && TienePermiso(modulo + sufijo);

        private const string CrearEditar = "CrearEditar";
        private const string Eliminar = "Eliminar";
        #endregion Permisos por registro

        // GET: Congregamtes
        #region Miembros
        #region MÉTODOS COMUNES
        [RequierePermiso(nameof(Permisos.Miembros))]
        public IActionResult Miembros()
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                ViewBag.sedeID = sedeID;
                // CORRECCIÓN: Usar el nombre de la variable de la dependencia consolidada
                ViewBag.nombre_sede = _cnSedes.ObtenerNombreSede(sedeID);

                var listaProvincias = _cnProvincias.ListarProvincias();
                ViewBag.ListaProvincias = listaProvincias;
            }
            catch (Exception ex)
            {
                ViewBag.ListaProvincias = new List<object>();
            }

            return View();
        }

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Miembros))]
        public JsonResult ListarMiembros(bool bajas = false)
        {
            int sedeID = ObtenerIdSedeUsuario();
            try
            {
                // CORRECCIÓN: Usar el nombre de la variable de la dependencia consolidada
                List<MiembroDetalleDTO> oListaMiembros = _cnMiembros.ListarMiembros(sedeID, bajas);

                var oListaSedes = _cnSedes.ListarSedes();
                var sedesMap = oListaSedes.ToDictionary(s => s.ID, s => s.nombre_sede);
                const string SedeDesconocida = "Sede Desconocida";

                var data = oListaMiembros.Select(m =>
                {
                    m.nombre_sede = sedesMap.GetValueOrDefault(m.id_sede, SedeDesconocida);
                    return m;
                });
                return Json(new { data = data });
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = "Error interno al listar miembros: " + ErrorHelper.Mensaje(ex) });
            }
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult RegistrarMiembro([FromBody] MiembroDetalleDTO data)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();

                if (data == null)
                    return Json(new { resultado = 0, mensaje = "Los datos del miembro son inválidos." });

                // Alta: permiso del estado con el que se crea. Edición: permiso del estado
                // que tiene ahora en la BBDD (el que envía el navegador no es fiable).
                bool permitido = data.id_miembro == 0
                    ? TienePermisoSobreEstado(data.estado ?? "Miembro", CrearEditar)
                    : TienePermisoSobreCongregante(data.id_miembro, CrearEditar);
                if (!permitido) return SinPermiso();

                if (string.IsNullOrWhiteSpace(data.telefono_movil))
                    return Json(new { resultado = 0, mensaje = "El teléfono móvil es obligatorio." });

                // Asignamos sede desde backend
                data.id_sede = sedeID;

                string mensaje;
                object resultado;

                int idGuardado;
                if (data.id_miembro == 0)
                {
                    // Crear nuevo miembro
                    idGuardado = _cnMiembros.RegistrarMiembro(data, sedeID, out mensaje);
                    resultado = idGuardado;
                }
                else
                {
                    // Editar miembro existente
                    bool ok = _cnMiembros.EditarMiembro(data, sedeID, out mensaje);
                    idGuardado = ok ? data.id_miembro : 0;
                    resultado = ok;
                }

                var conyuge = VincularConyugeTrasGuardar(idGuardado, data, sedeID);
                return Json(new { resultado, mensaje, conyuge });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = false, mensaje = $"Error interno: {ErrorHelper.Mensaje(ex)}" });
            }
        }

        /// <summary>
        /// Después de guardar una ficha (de cualquier estado), deja vinculada a la
        /// pareja elegida en "Casado/a con" y comparte el diezmo familiar.
        /// </summary>
        /// <returns>
        /// Lo que la pantalla necesita para abrir la ficha del cónyuge, o null si no
        /// se guardó la ficha.
        /// </returns>
        private ResultadoConyuge? VincularConyugeTrasGuardar(int idGuardado, MiembroDetalleDTO data, int sedeID)
        {
            if (idGuardado <= 0) return null;

            var conyuge = _cnMiembros.VincularConyuge(idGuardado, data.id_conyuge, sedeID, out string error);
            if (!string.IsNullOrEmpty(error)) conyuge.aviso = error;
            return conyuge;
        }



        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult EliminarMiembro(int id)
        {
            try
            {
                if (!TienePermisoSobreCongregante(id, Eliminar)) return SinPermiso();

                int? sedeID_Nullable = ObtenerIdSedeUsuario();

                // 🌟 CORRECCIÓN: Convertir NULL a 0 para el método de CN_Miembros (Eliminar)
                int sedeID_Int = sedeID_Nullable ?? 0;

                string mensaje;
                // Usamos sedeID_Int
                bool resultado = _cnMiembros.EliminarMiembro(id, sedeID_Int, out mensaje); // ⬅️ CORREGIDO
                return Json(new { resultado, mensaje });
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { resultado = false, mensaje = ErrorHelper.Mensaje(ex), error = true });
            }
        }

        #endregion MIEMBROS
        #endregion MÉTODOS COMUNES

        #region CONTADORES
        [HttpGet]
        [RequierePermiso(nameof(Permisos.Miembros))]
        public JsonResult ContadorMiembros()
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                int totalMiembros = _cnMiembros.ContadorMiembros(sedeID);

                // 3. Devolver el resultado (usando la notación simple de ASP.NET Core).
                return Json(new { resultado = totalMiembros });
            }
            catch (UnauthorizedAccessException ex)
            {
                // Manejo de acceso no autorizado
                return Json(new { resultado = 0, error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
            catch (Exception)
            {
                // Manejo de errores genéricos
                return Json(new { resultado = 0, error = true, mensaje = "Ocurrió un error al contar los miembros." });
            }
        }

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Miembros))]
        public JsonResult ContadorMiembrosBaja()
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                int totalMiembrosBaja = _cnMiembros.ContadorMiembrosBaja(sedeID);

                return Json(new { resultado = totalMiembrosBaja });
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { resultado = 0, error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
            catch (Exception)
            {
                return Json(new { resultado = 0, error = true, mensaje = "Ocurrió un error al contar los miembros de baja." });
            }
        }

        [HttpGet]
        public JsonResult ContadorMiembrosHombres()
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario(); // 👈 Obtener sedeID
                return Json(new { resultado = _cnMiembros.ContadorMiembrosHombres(sedeID) }); // 👈 Pasar sedeID
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { resultado = 0, error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpGet]
        public JsonResult ContadorMiembrosMujeres()
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario(); // 👈 Obtener sedeID
                return Json(new { resultado = _cnMiembros.ContadorMiembrosMujeres(sedeID) }); // 👈 Pasar sedeID
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { resultado = 0, error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }
        [HttpGet]
        public JsonResult ContadorMiembrosJUVEC()
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario(); // 👈 Obtener sedeID
                return Json(new { resultado = _cnMiembros.ContadorMiembrosJUVEC(sedeID) }); // 👈 Pasar sedeID
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { resultado = 0, error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }
        [HttpGet]
        [RequierePermiso(nameof(Permisos.Visitantes))]
        public JsonResult ContadorVisitantes()
        {
            try { return Json(new { resultado = _cnMiembros.ContadorPorEstado(ObtenerIdSedeUsuario(), "Visitante") }); }
            catch (UnauthorizedAccessException ex) { return Json(new { resultado = 0, error = true, mensaje = ErrorHelper.Mensaje(ex) }); }
            catch (Exception) { return Json(new { resultado = 0, error = true }); }
        }

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Simpatizantes))]
        public JsonResult ContadorSimpatizantes()
        {
            try { return Json(new { resultado = _cnMiembros.ContadorPorEstado(ObtenerIdSedeUsuario(), "Simpatizante") }); }
            catch (UnauthorizedAccessException ex) { return Json(new { resultado = 0, error = true, mensaje = ErrorHelper.Mensaje(ex) }); }
            catch (Exception) { return Json(new { resultado = 0, error = true }); }
        }

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Proceso))]
        public JsonResult ContadorEnProceso()
        {
            try { return Json(new { resultado = _cnMiembros.ContadorPorEstado(ObtenerIdSedeUsuario(), "Proceso") }); }
            catch (UnauthorizedAccessException ex) { return Json(new { resultado = 0, error = true, mensaje = ErrorHelper.Mensaje(ex) }); }
            catch (Exception) { return Json(new { resultado = 0, error = true }); }
        }

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Familias))]
        public JsonResult ContadorFamilias()
        {
            try { return Json(new { resultado = _cnFamilias.ContadorFamilias(ObtenerIdSedeUsuario()) }); }
            catch (UnauthorizedAccessException ex) { return Json(new { resultado = 0, error = true, mensaje = ErrorHelper.Mensaje(ex) }); }
            catch (Exception) { return Json(new { resultado = 0, error = true }); }
        }

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Matrimonios))]
        public JsonResult ContadorMatrimonios()
        {
            try { return Json(new { resultado = _cnMatrimonio.ContadorMatrimonios(ObtenerIdSedeUsuario()) }); }
            catch (UnauthorizedAccessException ex) { return Json(new { resultado = 0, error = true, mensaje = ErrorHelper.Mensaje(ex) }); }
            catch (Exception) { return Json(new { resultado = 0, error = true }); }
        }

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Mujeres))]
        public JsonResult ContadorMujeresActivas()
        {
            try { return Json(new { resultado = _cnMiembros.ContadorMujeresActivas(ObtenerIdSedeUsuario()) }); }
            catch (UnauthorizedAccessException ex) { return Json(new { resultado = 0, error = true, mensaje = ErrorHelper.Mensaje(ex) }); }
            catch (Exception) { return Json(new { resultado = 0, error = true }); }
        }

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Hombres))]
        public JsonResult ContadorHombres()
        {
            try { return Json(new { resultado = _cnZonaDiscipulado.ContadorMiembrosZona(ObtenerIdSedeUsuario(), "hombres") }); }
            catch (UnauthorizedAccessException ex) { return Json(new { resultado = 0, error = true, mensaje = ErrorHelper.Mensaje(ex) }); }
            catch (Exception) { return Json(new { resultado = 0, error = true }); }
        }

        // La zona de jóvenes se cuenta por tipo igual que las demás de discipulado:
        // la configuración de edades solo filtra la vista, no la pertenencia.
        [HttpGet]
        [RequierePermiso(nameof(Permisos.Jovenes))]
        public JsonResult ContadorJovenes()
        {
            try { return Json(new { resultado = _cnZonaDiscipulado.ContadorMiembrosZona(ObtenerIdSedeUsuario(), "jovenes") }); }
            catch (UnauthorizedAccessException ex) { return Json(new { resultado = 0, error = true, mensaje = ErrorHelper.Mensaje(ex) }); }
            catch (Exception) { return Json(new { resultado = 0, error = true }); }
        }

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Ninos))]
        public JsonResult ContadorNinos()
        {
            try { return Json(new { resultado = _cnZonaDiscipulado.ContadorMiembrosZona(ObtenerIdSedeUsuario(), "ninos") }); }
            catch (UnauthorizedAccessException ex) { return Json(new { resultado = 0, error = true, mensaje = ErrorHelper.Mensaje(ex) }); }
            catch (Exception) { return Json(new { resultado = 0, error = true }); }
        }

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Miembros), nameof(Permisos.Lideres))]
        public JsonResult ContadorLideresActivos()
        {
            try { return Json(new { resultado = _cnLideres.ContadorLideresActivos(ObtenerIdSedeUsuario()) }); }
            catch (UnauthorizedAccessException ex) { return Json(new { resultado = 0, error = true, mensaje = ErrorHelper.Mensaje(ex) }); }
            catch (Exception) { return Json(new { resultado = 0, error = true }); }
        }
        #endregion CONTADORES

        #region MIEMBROS CON ZONAS, GRUPOS Y MINISTERIOS
        // Zonas, grupos y ministerios se asignan en cualquier estado (Visitante,
        // Simpatizante, Proceso o Miembro): una persona nueva puede entrar en un grupo
        // de bienvenida y su líder la tiene a su cargo en Seguimiento. El permiso es
        // el del estado REAL de la persona, como en el resto de acciones compartidas.
        [HttpGet]
        public IActionResult ObtenerMiembrosZonasGruposMinisterios(int idMiembro)
        {
            try
            {
                if (!TienePermisoSobreCongregante(idMiembro, "")) return SinPermiso();
                var lista = _cnMiembros.ObtenerMiembrosZonasGruposMinisterios(idMiembro);
                return Json(new { zonas_grupos_ministerios = lista });
            }
            catch (Exception ex)
            {
                return Json(new { error = ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        /// <param name="idMiembro">
        /// Persona a la que se le guardan las filas. Va aparte para poder guardar una
        /// lista vacía (quitarle todo); si no llega, se toma de la primera fila.
        /// </param>
        public IActionResult GuardarZGM([FromBody] List<Miembro_zona_grupo_ministerio> lista, [FromQuery] int idMiembro = 0)
        {
            lista ??= new List<Miembro_zona_grupo_ministerio>();
            if (idMiembro <= 0 && lista.Count > 0) idMiembro = lista[0].ID_miembro;
            if (idMiembro <= 0)
                return Json(new { resultado = false, mensaje = "La lista está vacía." });
            if (lista.Any(x => x.ID_miembro != idMiembro))
                return Json(new { resultado = false, mensaje = "Datos inválidos." });

            if (!TienePermisoSobreCongregante(idMiembro, CrearEditar)) return SinPermiso();

            string mensaje;
            int sedeID = ObtenerIdSedeUsuario();
            bool resultado = _cnMiembros.SincronizarZGM(idMiembro, sedeID, lista, out mensaje);
            return Json(new { resultado, mensaje });
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.MiembrosCrearEditar), nameof(Permisos.ProcesoCrearEditar))]
        public IActionResult EditarZGM([FromBody] List<Miembro_zona_grupo_ministerio> lista)
        {
            if (lista == null || lista.Count == 0)
                return Json(new { resultado = false, mensaje = "Datos inválidos." });

            string mensaje;
            int resultado = _cnMiembros.EditarGZMLista(lista, out mensaje);

            return Json(new { resultado = resultado == 1, mensaje });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.MiembrosCrearEditar), nameof(Permisos.ProcesoCrearEditar))]
        public IActionResult EliminarZGM([FromBody] List<Miembro_zona_grupo_ministerio> lista)
        {
            if (lista == null || lista.Count == 0)
                return Json(new { resultado = false, mensaje = "Datos inválidos." });

            string mensaje;
            int resultado = _cnMiembros.EliminarGZMLista(lista, out mensaje);

            return Json(new { resultado = resultado == 1, mensaje });
        }

        #endregion MIEMBROS CON ZONAS, GRUPOS Y MINISTERIOS
        #region OTROS MÉTODOS MIEMBROS
        // Buscador compartido por casi todas las pantallas de congregantes, por las
        // zonas de discipulado y por matrimonios (para elegir a cada cónyuge).
        // Devuelve nombres de miembros, así que basta con tener permiso sobre alguno
        // de los colectivos que lo consultan.
        [HttpGet]
        [RequierePermiso(nameof(Permisos.Miembros), nameof(Permisos.Proceso),
                         nameof(Permisos.Simpatizantes), nameof(Permisos.Visitantes),
                         nameof(Permisos.Jovenes), nameof(Permisos.Hombres),
                         nameof(Permisos.Mujeres), nameof(Permisos.Ninos),
                         nameof(Permisos.Matrimonios), nameof(Permisos.Lideres),
                         nameof(Permisos.Seguimiento), nameof(Permisos.DetalleSeguimiento))]
        public JsonResult BuscarMiembros(string term)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var lista = _cnMiembros.BuscarMiembrosPorTexto(sedeID, term);

                return Json(new { data = lista });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }
        public JsonResult ObtenerMiembroDetalle(int id)
        {
            var miembro = _cnMiembros.ObtenerMiembroPorId(id);
            var zonasGrupos = _cnMiembros.ObtenerMiembrosZonasGruposMinisterios(id);

            return Json(new
            {
                miembro = miembro,
                zonasGrupos = zonasGrupos
            });
        }
        [HttpGet]
        public JsonResult ListarFamiliasCongregantes()
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var familias = _cnFamilias.ListarFamilias(sedeID);
                return Json(new { data = familias });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }
        // Listado de fechas conmemorativas (cumpleaños, bautismo, boda y llegada a la
        // iglesia) que comparten las cuatro pantallas de congregantes. El estado llega
        // como parámetro porque la acción es la misma para todas: el permiso se exige
        // sobre el estado PEDIDO, no sobre la pantalla que llama, para que quien solo
        // ve visitantes no pueda leer los cumpleaños de los miembros cambiando el
        // parámetro. TienePermisoSobreEstado con sufijo vacío pide el permiso de
        // lectura del módulo ("Visitantes", "Miembros"...).
        [HttpGet]
        public JsonResult ListarFechasConmemorativas(string estado, int dias = 3)
        {
            try
            {
                if (!TienePermisoSobreEstado(estado, string.Empty))
                    return SinPermiso();

                int sedeID = ObtenerIdSedeUsuario();
                var lista = _cnMiembros.ListarFechasConmemorativas(sedeID, estado, dias);

                var sedesMap = _cnSedes.ListarSedes().ToDictionary(s => s.ID, s => s.nombre_sede);
                const string SedeDesconocida = "Sede Desconocida";

                var data = lista.Select(f =>
                {
                    f.nombre_sede = sedesMap.GetValueOrDefault(f.id_sede, SedeDesconocida);
                    return f;
                });

                return Json(new { data });
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = "Error interno al listar las fechas conmemorativas: " + ErrorHelper.Mensaje(ex) });
            }
        }
        #endregion OTROS MÉTODOS MIEMBROS

        #region Visitantes
        [RequierePermiso(nameof(Permisos.Visitantes))]
        public IActionResult Visitantes() {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                ViewBag.sedeID = sedeID;
                // CORRECCIÓN: Usar el nombre de la variable de la dependencia consolidada
                ViewBag.nombre_sede = _cnSedes.ObtenerNombreSede(sedeID);

                var listaProvincias = _cnProvincias.ListarProvincias();
                ViewBag.ListaProvincias = listaProvincias;
            }
            catch (Exception ex)
            {
                ViewBag.ListaProvincias = new List<object>();
            }

            return View();
        }
        [HttpGet]
        [RequierePermiso(nameof(Permisos.Visitantes))]
        public JsonResult ListarVisitantes(bool bajas = false)
        {
            int sedeID = ObtenerIdSedeUsuario();
            try
            {
                // CORRECCIÓN: Usar el nombre de la variable de la dependencia consolidada
                List<MiembroDetalleDTO> oListaMiembros = _cnMiembros.ListarVisitantes(sedeID, bajas);

                var oListaSedes = _cnSedes.ListarSedes();
                var sedesMap = oListaSedes.ToDictionary(s => s.ID, s => s.nombre_sede);
                const string SedeDesconocida = "Sede Desconocida";

                var data = oListaMiembros.Select(m =>
                {
                    m.nombre_sede = sedesMap.GetValueOrDefault(m.id_sede, SedeDesconocida);
                    return m;
                });
                return Json(new { data = data });
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = "Error interno al listar miembros: " + ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.VisitantesCrearEditar))]
        public JsonResult RegistrarMiembroVisitante([FromBody] MiembroDetalleDTO data)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();

                if (data == null)
                    return Json(new { resultado = 0, mensaje = "Los datos del miembro son inválidos." });

                if (string.IsNullOrWhiteSpace(data.telefono_movil))
                    return Json(new { resultado = 0, mensaje = "El teléfono móvil es obligatorio." });

                // Asignamos sede desde backend
                data.id_sede = sedeID;

                string mensaje;
                object resultado;

                int idGuardado;
                if (data.id_miembro == 0)
                {
                    // Crear nuevo miembro
                    idGuardado = _cnMiembros.RegistrarMiembroVisitante(data, sedeID, out mensaje);
                    resultado = idGuardado;
                }
                else
                {
                    // Editar miembro existente
                    bool ok = _cnMiembros.EditarMiembroVisitante(data, sedeID, out mensaje);
                    idGuardado = ok ? data.id_miembro : 0;
                    resultado = ok;
                }

                var conyuge = VincularConyugeTrasGuardar(idGuardado, data, sedeID);
                return Json(new { resultado, mensaje, conyuge });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = false, mensaje = $"Error interno: {ErrorHelper.Mensaje(ex)}" });
            }
        }

        #endregion Visitantes

        #region Simpatizantes
        [RequierePermiso(nameof(Permisos.Simpatizantes))]
        public IActionResult Simpatizantes() {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                ViewBag.sedeID = sedeID;
                // CORRECCIÓN: Usar el nombre de la variable de la dependencia consolidada
                ViewBag.nombre_sede = _cnSedes.ObtenerNombreSede(sedeID);

                var listaProvincias = _cnProvincias.ListarProvincias();
                ViewBag.ListaProvincias = listaProvincias;
            }
            catch (Exception ex)
            {
                ViewBag.ListaProvincias = new List<object>();
            }

            return View();
        }
        [HttpGet]
        [RequierePermiso(nameof(Permisos.Simpatizantes))]
        public JsonResult ListarSimpatizantes(bool bajas = false)
        {
            int sedeID = ObtenerIdSedeUsuario();
            try
            {
                // CORRECCIÓN: Usar el nombre de la variable de la dependencia consolidada
                List<MiembroDetalleDTO> oListaMiembros = _cnMiembros.ListarSimpatizantes(sedeID, bajas);

                var oListaSedes = _cnSedes.ListarSedes();
                var sedesMap = oListaSedes.ToDictionary(s => s.ID, s => s.nombre_sede);
                const string SedeDesconocida = "Sede Desconocida";

                var data = oListaMiembros.Select(m =>
                {
                    m.nombre_sede = sedesMap.GetValueOrDefault(m.id_sede, SedeDesconocida);
                    return m;
                });
                return Json(new { data = data });
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = "Error interno al listar miembros: " + ErrorHelper.Mensaje(ex) });
            }
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.SimpatizantesCrearEditar))]
        public JsonResult EditarMiembroSimpatizante([FromBody] MiembroDetalleDTO data)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();

                if (data == null)
                    return Json(new { resultado = 0, mensaje = "Los datos del miembro son inválidos." });

                if (string.IsNullOrWhiteSpace(data.telefono_movil))
                    return Json(new { resultado = 0, mensaje = "El teléfono móvil es obligatorio." });

                // Asignamos sede desde backend
                data.id_sede = sedeID;

                string mensaje;
                bool resultado = false;

                if (data.id_miembro > 0)
                {
                    // ✅ Llamar al método de la capa de negocio
                    resultado = _cnMiembros.EditarMiembroSimpatizante(data, sedeID, out mensaje);
                }
                else
                {
                    mensaje = "El ID del miembro es inválido para edición.";
                }

                var conyuge = VincularConyugeTrasGuardar(resultado ? data.id_miembro : 0, data, sedeID);
                return Json(new { resultado, mensaje, conyuge });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = false, mensaje = $"Error interno: {ErrorHelper.Mensaje(ex)}" });
            }
        }
        #endregion Simpatizantes

        #region Proceso
        [RequierePermiso(nameof(Permisos.Proceso))]
        public IActionResult Proceso() {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                ViewBag.sedeID = sedeID;
                // CORRECCIÓN: Usar el nombre de la variable de la dependencia consolidada
                ViewBag.nombre_sede = _cnSedes.ObtenerNombreSede(sedeID);

                var listaProvincias = _cnProvincias.ListarProvincias();
                ViewBag.ListaProvincias = listaProvincias;
            }
            catch (Exception ex)
            {
                ViewBag.ListaProvincias = new List<object>();
            }

            return View();
        }
        [HttpGet]
        [RequierePermiso(nameof(Permisos.Proceso))]
        public JsonResult ListarMiembrosProceso(bool bajas = false)
        {
            int sedeID = ObtenerIdSedeUsuario();
            try
            {
                // CORRECCIÓN: Usar el nombre de la variable de la dependencia consolidada
                List<MiembroDetalleDTO> oListaMiembros = _cnMiembros.ListarMiembrosProceso(sedeID, bajas);

                var oListaSedes = _cnSedes.ListarSedes();
                var sedesMap = oListaSedes.ToDictionary(s => s.ID, s => s.nombre_sede);
                const string SedeDesconocida = "Sede Desconocida";

                var data = oListaMiembros.Select(m =>
                {
                    m.nombre_sede = sedesMap.GetValueOrDefault(m.id_sede, SedeDesconocida);
                    return m;
                });
                return Json(new { data = data });
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = "Error interno al listar miembros: " + ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpGet]
        public JsonResult ObtenerSiguienteNumeroMiembro()
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                int maxNumero = _cnMiembros.ObtenerMaxNumeroMiembro(sedeID);
                int siguiente = maxNumero + 1;

                var config = _cnConfigDiezmo.ObtenerConfig(sedeID);
                string prefijo = config?.prefijo_miembro ?? "";
                string formateado = prefijo + siguiente.ToString("D4");

                return Json(new { success = true, numero = siguiente, formateado });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.ProcesoCrearEditar))]
        public JsonResult EditarMiembroProceso([FromBody] MiembroDetalleDTO data)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();

                if (data == null)
                    return Json(new { resultado = 0, mensaje = "Los datos del miembro son inválidos." });

                if (string.IsNullOrWhiteSpace(data.telefono_movil))
                    return Json(new { resultado = 0, mensaje = "El teléfono móvil es obligatorio." });

                // Asignamos sede desde backend
                data.id_sede = sedeID;

                string mensaje;
                bool resultado = false;

                if (data.id_miembro > 0)
                {
                    // ✅ Llamar al método de la capa de negocio
                    resultado = _cnMiembros.EditarMiembroProceso(data, sedeID, out mensaje);
                }
                else
                {
                    mensaje = "El ID del miembro es inválido para edición.";
                }

                var conyuge = VincularConyugeTrasGuardar(resultado ? data.id_miembro : 0, data, sedeID);
                return Json(new { resultado, mensaje, conyuge });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = false, mensaje = $"Error interno: {ErrorHelper.Mensaje(ex)}" });
            }
        }
        #endregion Proceso
        #region Municipio
        [HttpGet]
        public IActionResult ListarMunicipiosPorProvincia(int idProvincia)
        {
            try
            {
                var listaMunicipios = _cnMunicipios.ListarMunicipiosPorProvincia(idProvincia);

                var data = listaMunicipios.Select(m => new
                {
                    idMunicipio = m.idMunicipio,
                    nombre_municipio = m.nombre_municipio
                }).ToList();

                return Json(new { data });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = "Error al filtrar municipios: " + ErrorHelper.Mensaje(ex) });
            }
        }
        #endregion
        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult AvanzarEstado(int idMiembro)
        {
            try
            {
                // Cambiar de estado es editar el congregante en la pantalla donde está ahora
                if (!TienePermisoSobreCongregante(idMiembro, CrearEditar)) return SinPermiso();

                int sedeID = ObtenerIdSedeUsuario();
                var resultado = _cnMiembros.AvanzarEstado(sedeID, idMiembro);

                if (resultado == null)
                    return Json(new { success = false, mensaje = "No se pudo avanzar el estado del miembro." });

                return Json(new { success = true, data = resultado });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, mensaje = $"Error interno: {ErrorHelper.Mensaje(ex)}" });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult RetrocederEstado(int idMiembro)
        {
            try
            {
                if (!TienePermisoSobreCongregante(idMiembro, CrearEditar)) return SinPermiso();

                int sedeID = ObtenerIdSedeUsuario();
                var resultado = _cnMiembros.RetrocederEstado(sedeID, idMiembro);

                if (resultado == null)
                    return Json(new { success = false, mensaje = "No se pudo retroceder el estado del miembro." });

                return Json(new { success = true, data = resultado });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, mensaje = $"Error interno: {ErrorHelper.Mensaje(ex)}" });
            }
        }

        [HttpGet]
        public JsonResult ObtenerMiembroPorID(int idMiembro)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var resultado = _cnMiembros.ObtenerMiembroPorID(sedeID, idMiembro);

                if (resultado == null)
                    return Json(new { success = false, mensaje = "No se encontró el miembro solicitado." });

                return Json(new { success = true, data = resultado });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, mensaje = $"Error interno: {ErrorHelper.Mensaje(ex)}" });
            }
        }


        [HttpGet]
        public JsonResult ListarZonasPorNombre(string nombre)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var zonas = _cnZonas.BuscarZonasPorNombre(sedeID, nombre);

                return Json(zonas.Select(z => new {
                    id = z.ID_zona,
                    nombre = z.nombre_zona
                }));
            }
            catch (Exception ex)
            {
                return Json(new { error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpGet]
        public JsonResult ListarGruposPorNombre(string nombre)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var grupos = _cnGrupos.BuscarGruposPorNombre(sedeID, nombre);

                return Json(grupos.Select(g => new {
                    id = g.ID_grupo,
                    nombre = g.Descripcion
                }));
            }
            catch (Exception ex)
            {
                return Json(new { error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }
        [HttpGet]
        public JsonResult ListarMinisteriosPorNombre(string nombre)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var ministerios = _cnMinisterio.BuscarMinisteriosPorNombre(sedeID, nombre);

                // Retornamos solo ID y Nombre
                return Json(ministerios.Select(m => new {
                    id = m.ID,
                    nombre = m.Descripcion
                }));
            }
            catch (Exception ex)
            {
                return Json(new { error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        #region Seguimiento

        // Pastores, AdminGlobal y admin de plataforma ven todo y tienen los filtros.
        // Un líder ve y gestiona solo a sus personas a cargo y su lista; el supervisor
        // de zona (lo nombra el pastor en Configuración → Seguimientos) además VE toda
        // su zona (ver AlcanceSeguimiento). Ver = MiembroEnAlcance; registrar, editar
        // o borrar = AlcanceSeguimiento.PuedeGestionar.
        private bool EsPastorOAdmin => CASTIglesias.Models.SesionClaims.EsPastorOAdmin(User);

        private AlcanceSeguimiento? _alcanceSeguimiento;
        private AlcanceSeguimiento AlcanceSeguimientoActual =>
            _alcanceSeguimiento ??= _cnSeguimientoConfig.ObtenerAlcance(
                CASTIglesias.Models.SesionClaims.ObtenerIdUsuario(User), EsPastorOAdmin);

        [RequierePermiso(nameof(Permisos.Seguimiento))]
        public IActionResult Seguimiento()
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                ViewBag.sedeID = sedeID;
                ViewBag.nombre_sede = _cnSedes.ObtenerNombreSede(sedeID);

                var alcance = AlcanceSeguimientoActual;
                ViewBag.EsPastorSeguimiento = alcance.Total;
                ViewBag.TieneAlcanceSeguimiento = alcance.TieneAlgo;
                ViewBag.LiderVinculado = alcance.Total || alcance.IdMiembroLider != null;
                ViewBag.TieneAsignados = alcance.TieneLista;
                ViewBag.EsSupervisorSeguimiento = alcance.EsSupervisor;
            }
            catch (Exception)
            {
            }
            return View();
        }

        /// <param name="idZona">Solo pastores: filtra por los miembros de esa zona.</param>
        [HttpGet]
        [RequierePermiso(nameof(Permisos.Seguimiento))]
        public JsonResult ListarSeguimientos(int? idZona)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var alcance = AlcanceSeguimientoActual;

                ICollection<int>? ids = _cnSeguimientoConfig.IdsMiembrosEnAlcance(alcance);
                if (alcance.Total && idZona is int zona && zona > 0)
                    ids = _cnSeguimientoConfig.IdsMiembrosDeZona(zona);

                var lista = _cnSeguimiento.ListarSeguimientos(sedeID, ids);

                // Seguimientos que el supervisor ve por su zona pero no puede tocar:
                // la vista oculta sus botones (el servidor lo vuelve a comprobar al guardar).
                var soloLectura = alcance.Total
                    ? new List<int>()
                    : lista.Where(s => !alcance.PuedeGestionar(s.ID_miembro)).Select(s => s.ID).ToList();

                return Json(new { data = lista, soloLectura });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        /// <summary>Miembros activos sin ningún seguimiento (solo pastores).</summary>
        [HttpGet]
        [RequierePermiso(nameof(Permisos.Seguimiento))]
        public JsonResult ListarSinSeguimiento(int? idZona)
        {
            try
            {
                if (!EsPastorOAdmin) return SinPermiso();
                int sedeID = ObtenerIdSedeUsuario();
                return Json(new { data = _cnSeguimientoConfig.ListarSinSeguimiento(sedeID, idZona) });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        /// <summary>Zonas para el filtro de la pantalla de Seguimiento (solo pastores).</summary>
        [HttpGet]
        [RequierePermiso(nameof(Permisos.Seguimiento))]
        public JsonResult ListarZonasSeguimiento()
        {
            try
            {
                if (!EsPastorOAdmin) return SinPermiso();
                int sedeID = ObtenerIdSedeUsuario();
                return Json(new { data = _cnSeguimientoConfig.ListarZonas(sedeID) });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        /// <summary>Lista de personas que el pastor ha asignado al líder de la sesión.</summary>
        [HttpGet]
        [RequierePermiso(nameof(Permisos.Seguimiento))]
        public JsonResult ListarMisAsignados()
        {
            try
            {
                var alcance = AlcanceSeguimientoActual;
                if (alcance.IdMiembroLider is not int idLider)
                    return Json(new { data = new object[0] });

                int sedeID = ObtenerIdSedeUsuario();
                return Json(new { data = _cnSeguimientoConfig.ListarAsignadosConUltimoSeguimiento(idLider, sedeID) });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        /// <summary>
        /// Buscador de miembros de Seguimiento y Detalle de seguimiento: solo devuelve
        /// personas dentro del alcance del usuario.
        /// </summary>
        [HttpGet]
        [RequierePermiso(nameof(Permisos.Seguimiento), nameof(Permisos.DetalleSeguimiento))]
        /// <param name="gestionar">
        /// true desde los modales de registrar: solo personas cuyo seguimiento puede
        /// gestionar (un supervisor ve su zona, pero solo registra para sus personas).
        /// </param>
        public JsonResult BuscarMiembrosSeguimiento(string term, bool gestionar = false)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var lista = _cnSeguimientoConfig.BuscarMiembrosEnAlcance(sedeID, AlcanceSeguimientoActual, term, gestionar);
                return Json(new { data = lista });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.SeguimientoCrearEditar))]
        public JsonResult RegistrarSeguimiento([FromBody] CapaEntidad.Seguimiento data)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                if (data == null)
                    return Json(new { resultado = 0, mensaje = "Los datos son inválidos." });

                // Un líder solo puede registrar seguimientos de su alcance y, al editar,
                // tampoco puede tocar uno ajeno cambiándole el miembro.
                // Un supervisor de zona VE toda su zona, pero solo gestiona a sus personas.
                var alcance = AlcanceSeguimientoActual;
                if (!alcance.PuedeGestionar(data.ID_miembro))
                    return SinPermiso();
                if (data.ID != 0 && !alcance.Total)
                {
                    var idMiembroActual = _cnSeguimiento.ObtenerIdMiembro(data.ID);
                    if (idMiembroActual == null || !alcance.PuedeGestionar(idMiembroActual.Value))
                        return SinPermiso();
                }

                string mensaje;
                object resultado;

                if (data.ID == 0)
                    resultado = _cnSeguimiento.RegistrarSeguimiento(data, sedeID, out mensaje);
                else
                    resultado = _cnSeguimiento.EditarSeguimiento(data, sedeID, out mensaje);

                return Json(new { resultado, mensaje });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = false, mensaje = $"Error interno: {ErrorHelper.Mensaje(ex)}" });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.SeguimientoEliminar))]
        public JsonResult EliminarSeguimiento(int id)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var alcance = AlcanceSeguimientoActual;
                if (!alcance.Total)
                {
                    var idMiembro = _cnSeguimiento.ObtenerIdMiembro(id);
                    if (idMiembro == null || !alcance.PuedeGestionar(idMiembro.Value))
                        return SinPermiso();
                }

                string mensaje;
                bool resultado = _cnSeguimiento.EliminarSeguimiento(id, sedeID, out mensaje);
                return Json(new { resultado, mensaje });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = false, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        // Solo lo usa la pantalla de Seguimiento.
        [HttpGet]
        [RequierePermiso(nameof(Permisos.Seguimiento))]
        public JsonResult BuscarLideres(string term)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var lista = _cnSeguimiento.BuscarLideres(sedeID, term);
                return Json(new { data = lista });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }
        #endregion Seguimiento

        #region DetallesSeguimiento
        [RequierePermiso(nameof(Permisos.DetalleSeguimiento))]
        public IActionResult DetallesSeguimiento()
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                ViewBag.sedeID = sedeID;

                var alcance = AlcanceSeguimientoActual;
                ViewBag.EsPastorSeguimiento = alcance.Total;
                ViewBag.TieneAlcanceSeguimiento = alcance.TieneAlgo;
                ViewBag.LiderVinculado = alcance.Total || alcance.IdMiembroLider != null;
            }
            catch (Exception) { }
            return View();
        }

        [HttpGet]
        [RequierePermiso(nameof(Permisos.DetalleSeguimiento))]
        public JsonResult ListarDetallesSeguimiento(int idMiembro, string? tipo, string? fechaDesde, string? fechaHasta)
        {
            try
            {
                if (!_cnSeguimientoConfig.MiembroEnAlcance(AlcanceSeguimientoActual, idMiembro))
                    return SinPermiso();

                int sedeID = ObtenerIdSedeUsuario();
                DateTime? desde = string.IsNullOrEmpty(fechaDesde) ? null : DateTime.Parse(fechaDesde);
                DateTime? hasta = string.IsNullOrEmpty(fechaHasta) ? null : DateTime.Parse(fechaHasta);
                var lista = _cnDetalleSeguimiento.ListarDetalles(idMiembro, tipo, desde, hasta, sedeID);
                return Json(new { data = lista });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        /// <summary>
        /// Trayectoria de la persona: estados, zonas/grupos/ministerios y seguimientos
        /// en una línea de tiempo. Mismo alcance que su historial de seguimiento.
        /// </summary>
        [HttpGet]
        [RequierePermiso(nameof(Permisos.DetalleSeguimiento))]
        public JsonResult ObtenerTrayectoriaMiembro(int idMiembro)
        {
            try
            {
                if (!_cnSeguimientoConfig.MiembroEnAlcance(AlcanceSeguimientoActual, idMiembro))
                    return SinPermiso();

                var data = _cnSeguimientoConfig.ObtenerTrayectoria(idMiembro);
                return data == null
                    ? Json(new { success = false, mensaje = "El miembro no existe." })
                    : Json(new { success = true, data });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.DetalleSeguimientoCrearEditar))]
        public JsonResult RegistrarDetalleSeguimiento([FromBody] CapaEntidad.DetalleSeguimiento data)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                if (data == null)
                    return Json(new { resultado = 0, mensaje = "Los datos son inválidos." });

                var alcance = AlcanceSeguimientoActual;
                if (!alcance.PuedeGestionar(data.ID_miembro))
                    return SinPermiso();
                if (data.ID != 0 && !alcance.Total)
                {
                    var idMiembroActual = _cnDetalleSeguimiento.ObtenerIdMiembro(data.ID);
                    if (idMiembroActual == null || !alcance.PuedeGestionar(idMiembroActual.Value))
                        return SinPermiso();
                }

                string mensaje;
                object resultado;

                if (data.ID == 0)
                    resultado = _cnDetalleSeguimiento.RegistrarDetalle(data, sedeID, out mensaje);
                else
                    resultado = _cnDetalleSeguimiento.EditarDetalle(data, sedeID, out mensaje);

                return Json(new { resultado, mensaje });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = false, mensaje = $"Error interno: {ErrorHelper.Mensaje(ex)}" });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.DetalleSeguimientoEliminar))]
        public JsonResult EliminarDetalleSeguimiento(int id)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var alcance = AlcanceSeguimientoActual;
                if (!alcance.Total)
                {
                    var idMiembro = _cnDetalleSeguimiento.ObtenerIdMiembro(id);
                    if (idMiembro == null || !alcance.PuedeGestionar(idMiembro.Value))
                        return SinPermiso();
                }

                string mensaje;
                bool resultado = _cnDetalleSeguimiento.EliminarDetalle(id, sedeID, out mensaje);
                return Json(new { resultado, mensaje });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = false, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }
        #endregion DetallesSeguimiento

        #region Lideres
        [RequierePermiso(nameof(Permisos.Lideres))]
        public IActionResult Lideres()
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                ViewBag.sedeID = sedeID;
                ViewBag.nombre_sede = _cnSedes.ObtenerNombreSede(sedeID);
            }
            catch (Exception) { }
            return View();
        }

        // Listado compartido: lo usan Líderes, Miembros, Proceso, Simpatizantes y
        // Visitantes para rellenar el desplegable de líder asignado.
        [HttpGet]
        [RequierePermiso(nameof(Permisos.Lideres), nameof(Permisos.Miembros), nameof(Permisos.Proceso),
                         nameof(Permisos.Simpatizantes), nameof(Permisos.Visitantes))]
        public JsonResult ListarLideres()
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var lista = _cnLideres.ListarLideres(sedeID);
                return Json(new { data = lista });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.LideresCrearEditar))]
        public JsonResult RegistrarLider([FromBody] CapaEntidad.Lider data)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                if (data == null)
                    return Json(new { resultado = 0, mensaje = "Los datos son inválidos." });

                string mensaje;
                object resultado;

                if (data.ID == 0)
                    resultado = _cnLideres.RegistrarLider(data, sedeID, out mensaje);
                else
                    resultado = _cnLideres.EditarLider(data, sedeID, out mensaje);

                return Json(new { resultado, mensaje });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = false, mensaje = $"Error interno: {ErrorHelper.Mensaje(ex)}" });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.LideresEliminar))]
        public JsonResult EliminarLider(int id)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                string mensaje;
                bool resultado = _cnLideres.EliminarLider(id, sedeID, out mensaje);
                return Json(new { resultado, mensaje });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = false, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }
        #endregion Lideres

        #region Encargados y personas a cargo
        // El reparto del seguimiento: cada encargado con los congregantes que
        // atiende. Lo consultan la pantalla de Líderes y la de Detalle de
        // seguimiento, para que quien revisa y quien hace el seguimiento vean lo
        // mismo. A diferencia de los listados, este NO se recorta: su utilidad es
        // tener el reparto completo para compartirlo.
        [HttpGet]
        [RequierePermiso(nameof(Permisos.Miembros))]
        public JsonResult ListarEncargados()
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var lista = _cnLideres.ListarEncargadosAgrupados(sedeID);
                RellenarNombresDeSede(lista);
                return Json(new { data = lista });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Miembros))]
        public IActionResult ExportarEncargadosExcel()
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var encargados = _cnLideres.ListarEncargadosAgrupados(sedeID);
                RellenarNombresDeSede(encargados);

                string nombreSede = _cnSedes.ObtenerNombreSede(sedeID);
                return GenerarExcelEncargados(encargados, nombreSede);
            }
            catch (Exception ex)
            {
                // La descarga se abre en una pestaña nueva, así que no hay JavaScript
                // que pueda mostrar un mensaje: se devuelve el texto del error.
                return BadRequest($"No se pudo generar el fichero: {ErrorHelper.Mensaje(ex)}");
            }
        }

        /// <summary>
        /// Pone el nombre de la sede en los encargados y en sus personas a cargo.
        /// </summary>
        /// <remarks>
        /// Igual que en ListarMiembros: la consulta devuelve el ID y el nombre se
        /// resuelve aquí, porque con sede 1000 el listado mezcla varias sedes y hay
        /// que poder distinguirlas en el fichero.
        /// </remarks>
        private void RellenarNombresDeSede(List<EncargadoDTO> encargados)
        {
            const string SedeDesconocida = "Sede Desconocida";
            var sedes = _cnSedes.ListarSedes().ToDictionary(s => s.ID, s => s.nombre_sede);

            string NombreDe(int id) =>
                sedes.TryGetValue(id, out var nombre) ? (nombre ?? SedeDesconocida) : SedeDesconocida;

            foreach (var encargado in encargados)
            {
                encargado.nombre_sede = NombreDe(encargado.id_sede);
                foreach (var persona in encargado.personas)
                    persona.nombre_sede = NombreDe(persona.id_sede);
            }
        }

        /// <summary>
        /// Hoja de cálculo del reparto: una fila por entrada a cargo.
        /// </summary>
        /// <remarks>
        /// Se repite el nombre del encargado en cada una de sus filas en lugar de
        /// combinar celdas: así el fichero se puede filtrar y ordenar en Excel, que
        /// es lo que hace quien revisa el seguimiento. Los encargados sin nadie
        /// asignado también salen, con la fila marcada, porque el hueco es parte de
        /// lo que se revisa.
        /// </remarks>
        private IActionResult GenerarExcelEncargados(List<EncargadoDTO> encargados, string nombreSede)
        {
            using var libro = new XLWorkbook();
            var hoja = libro.Worksheets.Add("Encargados");

            string[] cabeceras =
            [
                "Encargado", "Zona", "Grupo", "Ministerio",
                "Área", "Persona(s) a cargo", "Estado", "Teléfono", "Correo electrónico", "Sede"
            ];

            hoja.Cell(1, 1).Value = "Encargados y personas a cargo";
            hoja.Range(1, 1, 1, cabeceras.Length).Merge();
            hoja.Cell(1, 1).Style.Font.SetBold(true).Font.SetFontSize(14)
                .Font.SetFontColor(XLColor.FromHtml("#1E3A8A"));

            int totalPersonas = encargados.Sum(e => e.total_personas);
            hoja.Cell(2, 1).Value = $"{nombreSede} — {encargados.Count} encargado(s), {totalPersonas} persona(s) a cargo";
            hoja.Range(2, 1, 2, cabeceras.Length).Merge();
            hoja.Cell(2, 1).Style.Font.SetItalic(true).Font.SetFontSize(10)
                .Font.SetFontColor(XLColor.FromHtml("#64748b"));

            const int filaCabecera = 4;
            for (int c = 0; c < cabeceras.Length; c++)
                hoja.Cell(filaCabecera, c + 1).Value = cabeceras[c];

            hoja.Range(filaCabecera, 1, filaCabecera, cabeceras.Length).Style
                .Font.SetBold(true).Font.SetFontColor(XLColor.White)
                .Fill.SetBackgroundColor(XLColor.FromHtml("#1E3A8A"))
                .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Center);

            int fila = filaCabecera + 1;
            foreach (var encargado in encargados)
            {
                if (encargado.personas.Count == 0)
                {
                    EscribirFilaEncargado(hoja, fila, encargado, null);
                    hoja.Range(fila, 1, fila, cabeceras.Length).Style
                        .Fill.SetBackgroundColor(XLColor.FromHtml("#fff7ed"));
                    fila++;
                    continue;
                }

                foreach (var persona in encargado.personas)
                {
                    EscribirFilaEncargado(hoja, fila, encargado, persona);
                    fila++;
                }
            }

            int ultimaFila = fila - 1;
            if (ultimaFila >= filaCabecera + 1)
            {
                hoja.Range(filaCabecera, 1, ultimaFila, cabeceras.Length).Style
                    .Border.SetOutsideBorder(XLBorderStyleValues.Thin)
                    .Border.SetInsideBorder(XLBorderStyleValues.Hair)
                    .Border.SetInsideBorderColor(XLColor.FromHtml("#cbd5e1"));
                hoja.Range(filaCabecera, 1, ultimaFila, cabeceras.Length).SetAutoFilter();
            }

            hoja.Cell(ultimaFila + 2, 1).Value = $"Generado con Congrega CRM — {DateTime.Now:dd/MM/yyyy HH:mm}";
            hoja.Range(ultimaFila + 2, 1, ultimaFila + 2, cabeceras.Length).Merge();
            hoja.Cell(ultimaFila + 2, 1).Style
                .Font.SetItalic(true).Font.SetFontSize(9)
                .Font.SetFontColor(XLColor.FromHtml("#94a3b8"))
                .Alignment.SetHorizontal(XLAlignmentHorizontalValues.Right);

            hoja.SheetView.FreezeRows(filaCabecera);
            hoja.Columns().AdjustToContents(8.0, 45.0);

            using var memoria = new MemoryStream();
            libro.SaveAs(memoria);
            return File(memoria.ToArray(),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                $"Encargados_y_personas_a_cargo_{DateTime.Now:yyyyMMdd_HHmm}.xlsx");
        }

        private static void EscribirFilaEncargado(IXLWorksheet hoja, int fila, EncargadoDTO encargado, PersonaACargoDTO? persona)
        {
            hoja.Cell(fila, 1).SetValue(encargado.titulo);
            hoja.Cell(fila, 2).SetValue(encargado.nombre_zona ?? "—");
            hoja.Cell(fila, 3).SetValue(encargado.descripcion_grupo ?? "—");
            hoja.Cell(fila, 4).SetValue(encargado.descripcion_ministerio ?? "—");
            // Área en la que la lleva (zona o ministerio): una persona puede salir en dos
            hoja.Cell(fila, 5).SetValue(persona?.area ?? "");
            hoja.Cell(fila, 6).SetValue(persona?.titulo ?? "Sin personas a cargo");
            hoja.Cell(fila, 7).SetValue(persona?.estado ?? "");
            // Teléfonos y correos como texto: los teléfonos pueden traer prefijos y
            // espacios, y un cero inicial se perdería al guardarlos como número.
            hoja.Cell(fila, 8).SetValue(persona?.telefono_movil ?? "");
            hoja.Cell(fila, 9).SetValue(persona?.correo_electronico ?? "");
            hoja.Cell(fila, 10).SetValue(persona?.nombre_sede ?? encargado.nombre_sede);

            if (persona == null)
                hoja.Cell(fila, 6).Style.Font.SetItalic(true).Font.SetFontColor(XLColor.FromHtml("#b45309"));
        }
        #endregion Encargados y personas a cargo

        #region Familias
        [RequierePermiso(nameof(Permisos.Familias))]
        public IActionResult Familias()
        {
            try { ViewBag.ListaProvincias = _cnProvincias.ListarProvincias(); }
            catch { ViewBag.ListaProvincias = new List<object>(); }
            return View();
        }

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Familias))]
        public JsonResult ListarFamilias()
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var oListaFamilias = _cnFamilias.ListarFamilias(sedeID);
                return Json(new { data = oListaFamilias });
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.FamiliasCrearEditar))]
        public JsonResult GuardarFamilia([FromBody] CapaEntidad.Familia objeto)
        {
            object resultado;
            string mensaje = string.Empty;
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                objeto.ID_sede = sedeID;
                if (objeto.ID_familia == 0)
                    resultado = _cnFamilias.RegistrarFamilia(objeto, sedeID, out mensaje);
                else
                    resultado = _cnFamilias.EditarFamilia(objeto, sedeID, out mensaje);
                return Json(new { resultado, mensaje });
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { resultado = 0, mensaje = ErrorHelper.Mensaje(ex), error = true });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.FamiliasEliminar))]
        public JsonResult EliminarFamilia(int id)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var respuesta = _cnFamilias.EliminarFamilia(id, sedeID, out string mensaje);
                return Json(new { resultado = respuesta, mensaje });
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { resultado = false, mensaje = ErrorHelper.Mensaje(ex), error = true });
            }
        }

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Familias))]
        public JsonResult ListarMiembrosPorFamilia(int idFamilia)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var miembros = _cnFamilias.ListarMiembrosDeFamilia(idFamilia, sedeID);
                return Json(new { data = miembros });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        // Lo usan las dos pantallas de Familias (Congregantes y Mantenedor).
        [HttpGet]
        [RequierePermiso(nameof(Permisos.Familias))]
        public JsonResult BuscarMiembrosParaFamilia(string query = "")
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var miembros = _cnFamilias.BuscarMiembrosParaAsignar(query, sedeID);
                return Json(new { data = miembros });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.FamiliasCrearEditar))]
        public JsonResult AsignarMiembroAFamilia(int idMiembro, int idFamilia, string tipoRelacion)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var ok = _cnFamilias.AsignarMiembroAFamilia(idMiembro, idFamilia, tipoRelacion, sedeID, out string mensaje);
                return Json(new { resultado = ok, mensaje });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = false, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.FamiliasCrearEditar))]
        public JsonResult QuitarMiembroFamilia(int idMiembro)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var ok = _cnFamilias.QuitarMiembroFamilia(idMiembro, sedeID, out string mensaje);
                return Json(new { resultado = ok, mensaje });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = false, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }
        #endregion Familias

        #region Jovenes
        [RequierePermiso(nameof(Permisos.Jovenes))]
        public IActionResult Jovenes()
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var config = _cnConfigJovenes.ObtenerConfig(sedeID);
                var zonas = _cnZonas.ListarZonas(sedeID);
                var grupos = config.id_zona_jovenes.HasValue
                    ? _cnGrupos.ListarGrupos(sedeID)
                        .Where(g => g.ID_zona == config.id_zona_jovenes.Value)
                        .ToList()
                    : new List<CapaEntidad.Grupos>();

                ViewBag.ConfigJovenes = config;
                ViewBag.GruposJovenes = grupos;
                // Lo usa el subtítulo del Excel que se descarga desde esta pantalla
                ViewBag.nombre_sede = _cnSedes.ObtenerNombreSede(sedeID);
            }
            catch (Exception)
            {
                ViewBag.ConfigJovenes = new CapaEntidad.ConfigJovenes { edad_minima = 14, edad_maxima = 24 };
                ViewBag.GruposJovenes = new List<CapaEntidad.Grupos>();
            }
            return View();
        }

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Jovenes))]
        public JsonResult ListarJovenes()
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var lista = _cnJovenes.ListarJovenes(sedeID);
                return Json(new { data = lista });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Jovenes))]
        public JsonResult ListarJovenesProximosSalir()
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var lista = _cnJovenes.ListarJovenesProximosSalir(sedeID);
                return Json(new { data = lista });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpGet]
        public JsonResult ObtenerConfigJovenes()
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var config = _cnConfigJovenes.ObtenerConfig(sedeID);
                var grupos = config.id_zona_jovenes.HasValue
                    ? _cnGrupos.ListarGrupos(sedeID)
                        .Where(g => g.ID_zona == config.id_zona_jovenes.Value)
                        .Select(g => new { id = g.ID_grupo, nombre = g.Descripcion })
                        .ToList<object>()
                    : new List<object>();

                return Json(new { success = true, data = config, grupos });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.JovenesCrearEditar))]
        public JsonResult AgregarJoven(int idMiembro, int idGrupo)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                string mensaje;
                int resultado = _cnJovenes.AgregarJoven(idMiembro, idGrupo, sedeID, out mensaje);
                return Json(new { resultado, mensaje });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = 0, mensaje = $"Error interno: {ErrorHelper.Mensaje(ex)}" });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.JovenesEliminar))]
        public JsonResult EliminarJoven(int idZgm)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                string mensaje;
                bool resultado = _cnJovenes.EliminarJoven(idZgm, sedeID, out mensaje);
                return Json(new { resultado, mensaje });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = false, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.JovenesCrearEditar))]
        public JsonResult CambiarGrupoJoven(int idZgm, int idGrupo)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                string mensaje;
                bool resultado = _cnJovenes.EditarGrupoJoven(idZgm, idGrupo, sedeID, out mensaje);
                return Json(new { resultado, mensaje });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = false, mensaje = $"Error interno: {ErrorHelper.Mensaje(ex)}" });
            }
        }
        #endregion Jovenes

        #region Zonas de Discipulado (Hombres, Mujeres, Niños)

        // Título e icono de cada zona de discipulado por defecto.
        private static readonly Dictionary<string, (string Titulo, string Icono)> ZonasDiscipulado = new()
        {
            ["hombres"] = ("Hombres", "fas fa-person"),
            ["mujeres"] = ("Mujeres", "fas fa-person-dress"),
            ["ninos"] = ("Niños", "fas fa-child")
        };

        [RequierePermiso(nameof(Permisos.Hombres))]
        public IActionResult Hombres() => VistaZonaDiscipulado("hombres");
        [RequierePermiso(nameof(Permisos.Mujeres))]
        public IActionResult Mujeres() => VistaZonaDiscipulado("mujeres");
        [RequierePermiso(nameof(Permisos.Ninos))]
        public IActionResult Ninos() => VistaZonaDiscipulado("ninos");

        private IActionResult VistaZonaDiscipulado(string tipo)
        {
            var (titulo, icono) = ZonasDiscipulado[tipo];
            ViewBag.TipoZona = tipo;
            ViewBag.TituloZona = titulo;
            ViewBag.IconoZona = icono;

            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                ViewBag.EsSedeGlobal = sedeID == 1000;
                // Lo usa el subtítulo del Excel que se descarga desde esta pantalla
                ViewBag.nombre_sede = _cnSedes.ObtenerNombreSede(sedeID);

                // Crea la zona por defecto de la sede si aún no existe (null en la vista global).
                var zona = _cnZonaDiscipulado.ObtenerZona(sedeID, tipo);
                ViewBag.ZonaDiscipulado = zona;
                ViewBag.GruposZona = zona != null
                    ? _cnGrupos.ListarGrupos(sedeID).Where(g => g.ID_zona == zona.ID_zona).ToList()
                    : new List<CapaEntidad.Grupos>();
            }
            catch (Exception)
            {
                ViewBag.EsSedeGlobal = false;
                ViewBag.ZonaDiscipulado = null;
                ViewBag.GruposZona = new List<CapaEntidad.Grupos>();
            }
            return View("ZonaDiscipulado");
        }

        [HttpGet]
        public JsonResult ListarMiembrosZonaDiscipulado(string tipo)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var lista = _cnZonaDiscipulado.ListarMiembrosZona(sedeID, tipo ?? string.Empty);
                return Json(new { data = lista });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult AgregarMiembroZonaDiscipulado(string tipo, int idMiembro, int idGrupo)
        {
            try
            {
                if (!TienePermisoSobreZona(tipo, CrearEditar)) return SinPermiso();

                int sedeID = ObtenerIdSedeUsuario();
                string mensaje;
                int resultado = _cnZonaDiscipulado.AgregarMiembroZona(idMiembro, idGrupo, sedeID, tipo ?? string.Empty, out mensaje);
                return Json(new { resultado, mensaje });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = 0, mensaje = $"Error interno: {ErrorHelper.Mensaje(ex)}" });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult EliminarMiembroZonaDiscipulado(int idZgm)
        {
            try
            {
                // Permiso de la zona real del registro, no del tipo que diga la pantalla
                if (!TienePermisoSobreZona(_cnZonaDiscipulado.ObtenerTipoZonaDeRegistro(idZgm), Eliminar))
                    return SinPermiso();

                int sedeID = ObtenerIdSedeUsuario();
                string mensaje;
                bool resultado = _cnZonaDiscipulado.EliminarMiembroZona(idZgm, sedeID, out mensaje);
                return Json(new { resultado, mensaje });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = false, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public JsonResult CambiarGrupoZonaDiscipulado(int idZgm, int idGrupo)
        {
            try
            {
                if (!TienePermisoSobreZona(_cnZonaDiscipulado.ObtenerTipoZonaDeRegistro(idZgm), CrearEditar))
                    return SinPermiso();

                int sedeID = ObtenerIdSedeUsuario();
                string mensaje;
                bool resultado = _cnZonaDiscipulado.EditarGrupoMiembroZona(idZgm, idGrupo, sedeID, out mensaje);
                return Json(new { resultado, mensaje });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = false, mensaje = $"Error interno: {ErrorHelper.Mensaje(ex)}" });
            }
        }

        #endregion Zonas de Discipulado (Hombres, Mujeres, Niños)

        #region Matrimonios
        [RequierePermiso(nameof(Permisos.Matrimonios))]
        public IActionResult Matrimonios() => View();

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Matrimonios))]
        public JsonResult ListarMatrimonios()
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var lista = _cnMatrimonio.ListarMatrimonios(sedeID);
                return Json(new { data = lista });
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.MatrimoniosCrearEditar))]
        public JsonResult GuardarMatrimonio([FromBody] CapaEntidad.Matrimonio objeto)
        {
            object resultado;
            string mensaje = string.Empty;
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                objeto.ID_sede = sedeID;
                if (objeto.ID_matrimonio == 0)
                    resultado = _cnMatrimonio.RegistrarMatrimonio(objeto, sedeID, out mensaje);
                else
                    resultado = _cnMatrimonio.EditarMatrimonio(objeto, sedeID, out mensaje);
                return Json(new { resultado, mensaje });
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { resultado = 0, mensaje = ErrorHelper.Mensaje(ex), error = true });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.MatrimoniosEliminar))]
        public JsonResult EliminarMatrimonio(int id)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var respuesta = _cnMatrimonio.EliminarMatrimonio(id, sedeID, out string mensaje);
                return Json(new { resultado = respuesta, mensaje });
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { resultado = false, mensaje = ErrorHelper.Mensaje(ex), error = true });
            }
        }
        #endregion Matrimonios


    }
}
