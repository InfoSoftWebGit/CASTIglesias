using CapaEntidad;
using CapaNegocio;
using CASTIglesias.Filters;
using CASTIglesias.Models;
using CASTIglesias.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json;

namespace CASTIglesias.Controllers
{
    /// <summary>
    /// Módulo Redes: redes sociales de la iglesia y sus grupos, quién tiene acceso,
    /// biblioteca de logos y flyers generados con Canva.
    /// </summary>
    /// <remarks>
    /// Conectar o desconectar Canva y sincronizar sus plantillas es cosa de pastores
    /// y administradores (es la cuenta de la iglesia). El modo 'congrega' (cuenta de
    /// Congrega, servicio de pago) solo lo puede activar el administrador de plataforma.
    /// </remarks>
    [Authorize]
    public class RedesController : BaseController
    {
        private readonly CN_Redes _cnRedes;
        private readonly AlmacenDocumentos _almacen;
        private readonly CanvaApi _canva;
        private readonly ILogger<RedesController> _log;
        private readonly IDataProtector _protector;

        private const string CookieOAuth = "canva_oauth";

        public RedesController(
            CN_Redes cnRedes,
            AlmacenDocumentos almacen,
            CanvaApi canva,
            ILogger<RedesController> log,
            IDataProtectionProvider proteccion,
            CN_Sedes cnSedes,
            CN_Permisos cnPermisos) : base(cnSedes, cnPermisos)
        {
            _cnRedes = cnRedes;
            _almacen = almacen;
            _canva = canva;
            _log = log;
            _protector = proteccion.CreateProtector("Redes.CanvaOAuth");
        }

        private bool PuedeConfigurarCanva => SesionClaims.EsPastorOAdmin(User);
        private int IdIglesia => SesionClaims.ObtenerIdIglesia(User);
        private int IdUsuario => SesionClaims.ObtenerIdUsuario(User);

        [RequierePermiso(nameof(Permisos.Redes))]
        public IActionResult Index()
        {
            ViewBag.PuedeConfigurarCanva = PuedeConfigurarCanva;
            ViewBag.EsAdminPlataforma = SesionClaims.EsAdminPlataforma(User);
            ViewBag.CanvaConfigurado = _canva.Configurado;
            ViewBag.IAImagenes = _canva.IAImagenesActiva;
            ViewBag.MensajeCanva = TempData["MensajeCanva"];
            return View();
        }

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Redes))]
        public JsonResult Catalogos() => Json(_cnRedes.Catalogos(ObtenerIdSedeUsuario()));

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Redes))]
        public JsonResult BuscarMiembros(string term) =>
            Json(new { data = _cnRedes.BuscarMiembros(ObtenerIdSedeUsuario(), term) });

        #region Redes sociales

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Redes))]
        public JsonResult ListarRedes() => Json(new { data = _cnRedes.ListarRedes(ObtenerIdSedeUsuario()) });

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.RedesCrearEditar))]
        public JsonResult GuardarRed([FromBody] RedSocial obj)
        {
            bool ok = _cnRedes.GuardarRed(obj, ObtenerIdSedeUsuario(), out string mensaje);
            return Json(new { resultado = ok, mensaje });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.RedesEliminar))]
        public JsonResult EliminarRed(int id)
        {
            bool ok = _cnRedes.EliminarRed(id, ObtenerIdSedeUsuario(), out string mensaje);
            return Json(new { resultado = ok, mensaje });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.RedesCrearEditar))]
        public JsonResult AgregarAcceso(int idRed, int idMiembro, string rol)
        {
            bool ok = _cnRedes.AgregarAcceso(idRed, idMiembro, rol, ObtenerIdSedeUsuario(), out string mensaje);
            return Json(new { resultado = ok, mensaje });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.RedesCrearEditar))]
        public JsonResult QuitarAcceso(int id)
        {
            bool ok = _cnRedes.QuitarAcceso(id, ObtenerIdSedeUsuario(), out string mensaje);
            return Json(new { resultado = ok, mensaje });
        }

        #endregion

        #region Logos

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Redes))]
        public JsonResult ListarLogos() => Json(new { data = _cnRedes.ListarLogos() });

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.RedesCrearEditar))]
        public async Task<JsonResult> SubirLogo(IFormFile fichero, string nombre, string? posicion)
        {
            if (!_cnRedes.ValidarLogo(nombre, posicion, out string mensaje))
                return Json(new { resultado = false, mensaje });

            var (contenido, mime, error) = await LeerImagenAsync(fichero);
            if (error != null) return Json(new { resultado = false, mensaje = error });

            // La carpeta sale de la sesión, nunca de la petición
            string clave = $"{IdIglesia}/redes/logos/{Guid.NewGuid():N}{CN_Redes.Extension(mime!)}";
            try { await _almacen.GuardarAsync(clave, contenido!); }
            catch (Exception ex) { return Json(new { resultado = false, mensaje = "No se ha podido guardar el fichero: " + ex.Message }); }

            int id = _cnRedes.Datos.RegistrarLogo(new FlyerLogo
            {
                Nombre = nombre.Trim(),
                Posicion_defecto = string.IsNullOrEmpty(posicion) ? null : posicion,
                Clave_almacen = clave,
                Tipo_mime = mime!,
                Tamano_bytes = contenido!.Length
            });
            return Json(new { resultado = id > 0, id, mensaje = "Logo subido correctamente." });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.RedesCrearEditar))]
        public JsonResult ActualizarLogo(int id, string nombre, string? posicion)
        {
            if (!_cnRedes.ValidarLogo(nombre, posicion, out string mensaje))
                return Json(new { resultado = false, mensaje });
            bool ok = _cnRedes.Datos.ActualizarLogo(id, nombre.Trim(), string.IsNullOrEmpty(posicion) ? null : posicion, out mensaje);
            return Json(new { resultado = ok, mensaje });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.RedesEliminar))]
        public JsonResult EliminarLogo(int id)
        {
            var clave = _cnRedes.Datos.EliminarLogo(id, out string mensaje);
            if (clave != null) _almacen.Borrar(clave);
            return Json(new { resultado = clave != null, mensaje });
        }

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Redes))]
        public async Task<IActionResult> VerLogo(int id)
        {
            // El filtro global por iglesia hace que el logo de otra iglesia "no exista"
            var logo = _cnRedes.Datos.ObtenerLogo(id);
            if (logo == null || !_almacen.Existe(logo.Clave_almacen)) return NotFound();
            return File(await _almacen.LeerAsync(logo.Clave_almacen), logo.Tipo_mime);
        }

        #endregion

        #region Flyers

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Redes))]
        public JsonResult ListarFlyers() => Json(new { data = _cnRedes.ListarFlyers(ObtenerIdSedeUsuario()) });

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Redes))]
        public JsonResult ObtenerFlyer(int id)
        {
            var f = _cnRedes.Datos.ObtenerFlyer(id, ObtenerIdSedeUsuario());
            if (f == null) return Json(new { resultado = false, mensaje = "Flyer no encontrado." });
            return Json(new
            {
                resultado = true,
                flyer = new
                {
                    id = f.ID,
                    titulo = f.Titulo,
                    subtitulo = f.Subtitulo,
                    tipo_evento = f.Tipo_evento,
                    campana = f.Campana,
                    nombre_iglesia = f.Nombre_iglesia,
                    fecha_evento = f.Fecha_evento.ToString("yyyy-MM-dd"),
                    hora_inicio = f.Hora_inicio?.ToString(@"hh\:mm"),
                    hora_fin = f.Hora_fin?.ToString(@"hh\:mm"),
                    horario_texto = f.Horario_texto,
                    lugar = f.Lugar,
                    id_zona = f.ID_zona,
                    id_grupo = f.ID_grupo,
                    id_ministerio = f.ID_ministerio,
                    predicador = f.Predicador,
                    frase = f.Frase,
                    llamada_accion = f.Llamada_accion,
                    formato = f.Formato,
                    id_red = f.ID_red,
                    id_plantilla = f.ID_plantilla,
                    tiene_fondo = f.TieneFondo,
                    // Id del elemento de la carpeta Fondos de Canva, para marcarlo en la galería
                    fondo_asset = f.Fondo_origen == Flyer.OrigenCanva ? f.Fondo_credito_url : null,
                    fondo_auto = f.Fondo_auto,
                    fondo_descripcion = f.Fondo_descripcion,
                    fondo_origen = f.TieneFondo ? f.Fondo_origen ?? Flyer.OrigenSubido : null,
                    fondo_credito = f.Fondo_credito,
                    fondo_credito_url = f.Fondo_credito_url,
                    logos = _cnRedes.Datos.LogosDeFlyer(f.ID)
                }
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.RedesCrearEditar))]
        public JsonResult GuardarFlyer([FromBody] FlyerGuardarDTO dto)
        {
            // Cómo estaba el fondo automático antes de guardar (la entidad se
            // modifica al guardar, por eso se copian los valores)
            string? descripcionAntes = null;
            bool autoAntes = false;
            if (dto?.Flyer?.ID > 0 && _cnRedes.Datos.ObtenerFlyer(dto.Flyer.ID, ObtenerIdSedeUsuario()) is { } antes)
            {
                descripcionAntes = antes.Fondo_descripcion;
                autoAntes = antes.Fondo_auto;
            }

            int id = _cnRedes.GuardarFlyer(dto!, ObtenerIdSedeUsuario(), IdUsuario, out string mensaje);

            // Si cambia la descripción o se desactiva el fondo automático, el fondo
            // generado ya no vale: se descarta y se crea otro al generar
            if (id > 0 && _cnRedes.Datos.ObtenerFlyer(id, ObtenerIdSedeUsuario()) is { FondoEsAutomatico: true } f &&
                (!f.Fondo_auto || (autoAntes && f.Fondo_descripcion != descripcionAntes)))
                QuitarFondoDe(f);

            return Json(new { resultado = id > 0, id, mensaje });
        }

        private void QuitarFondoDe(Flyer f)
        {
            if (f.Fondo_clave_almacen != null) _almacen.Borrar(f.Fondo_clave_almacen);
            f.Fondo_clave_almacen = null;
            f.Fondo_canva_asset_id = null;
            f.Fondo_origen = null;
            f.Fondo_credito = null;
            f.Fondo_credito_url = null;
            if (f.Estado == "generado") f.Estado = "borrador";
            _cnRedes.Datos.ActualizarFlyer(f);
        }

        /// <summary>
        /// Quita el fondo del flyer (subido o automático). Con fondo automático,
        /// al volver a generar se crea uno nuevo: es el botón "Otro fondo".
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.RedesCrearEditar))]
        public JsonResult QuitarFondo(int id)
        {
            var f = _cnRedes.Datos.ObtenerFlyer(id, ObtenerIdSedeUsuario());
            if (f == null) return Json(new { resultado = false, mensaje = "Flyer no encontrado." });
            QuitarFondoDe(f);
            return Json(new { resultado = true, mensaje = f.Fondo_auto ? "Fondo descartado: se creará otro al generar." : "Fondo quitado." });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.RedesEliminar))]
        public JsonResult EliminarFlyer(int id)
        {
            var claves = _cnRedes.Datos.EliminarFlyer(id, ObtenerIdSedeUsuario(), out bool ok, out string mensaje);
            foreach (var c in claves) _almacen.Borrar(c);
            return Json(new { resultado = ok, mensaje });
        }

        /// <summary>
        /// Galería de fondos: imágenes de la carpeta "Fondos" de la cuenta de Canva de la
        /// iglesia, filtradas por nombre o etiquetas. La API de Canva no deja buscar en su
        /// biblioteca de fotos: la iglesia guarda en esa carpeta las que quiera usar.
        /// </summary>
        [HttpGet]
        [RequierePermiso(nameof(Permisos.Redes))]
        public async Task<JsonResult> BuscarFondos(string? q, int pagina = 1)
        {
            const int PorPagina = 12;
            try
            {
                var todos = await _canva.ListarFondosAsync();
                var termino = CanvaApi.SinTildes(q ?? "");
                var filtrados = termino.Length == 0
                    ? todos
                    : todos.Where(f => CanvaApi.SinTildes(f.Nombre + " " + f.Etiquetas).Contains(termino)).ToList();
                pagina = Math.Max(1, pagina);
                return Json(new
                {
                    resultado = true,
                    total = filtrados.Count,
                    hay_mas = filtrados.Count > pagina * PorPagina,
                    fotos = filtrados.Skip((pagina - 1) * PorPagina).Take(PorPagina)
                                     .Select(f => new { id = f.Id, miniatura = f.Miniatura, nombre = f.Nombre })
                });
            }
            catch (CanvaException ex)
            {
                return Json(new { resultado = false, mensaje = ex.Message });
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "Error leyendo la carpeta de fondos de Canva");
                return Json(new { resultado = false, mensaje = "No se pudieron leer los fondos de Canva." });
            }
        }

        /// <summary>
        /// Usa como fondo del flyer un elemento de la carpeta "Fondos" de Canva:
        /// - una imagen: se guarda solo su asset de Canva;
        /// - un diseño: se exporta su primera página a PNG desde Canva y se guarda como
        ///   fondo (se sube a Canva como asset al generar).
        /// Fondo_credito_url guarda el id del elemento, para marcarlo en la galería.
        /// </summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.RedesCrearEditar))]
        public async Task<JsonResult> ElegirFondo(int idFlyer, string idAsset)
        {
            var f = _cnRedes.Datos.ObtenerFlyer(idFlyer, ObtenerIdSedeUsuario());
            if (f == null) return Json(new { resultado = false, mensaje = "Guarda el flyer antes de elegir el fondo." });

            try
            {
                // Solo elementos de la carpeta de fondos de ESTA iglesia
                var fondo = (await _canva.ListarFondosAsync()).FirstOrDefault(x => x.Id == idAsset);
                if (fondo == null) return Json(new { resultado = false, mensaje = "Ese fondo ya no está en la carpeta Fondos de Canva." });

                string? clave = null;
                if (fondo.EsDiseno)
                {
                    var png = await _canva.ExportarDisenoAsync(fondo.Id);
                    clave = $"{IdIglesia}/redes/fondos/{Guid.NewGuid():N}.png";
                    await _almacen.GuardarAsync(clave, png);
                }

                if (f.Fondo_clave_almacen != null) _almacen.Borrar(f.Fondo_clave_almacen);
                f.Fondo_clave_almacen = clave;
                f.Fondo_canva_asset_id = fondo.EsDiseno ? null : fondo.Id;
                f.Fondo_origen = Flyer.OrigenCanva;
                f.Fondo_credito = Recortar(fondo.Nombre, 200);
                f.Fondo_credito_url = fondo.Id;
                if (f.Estado == "generado") f.Estado = "borrador";
                _cnRedes.Datos.ActualizarFlyer(f);
                return Json(new { resultado = true, mensaje = "Fondo elegido." });
            }
            catch (CanvaException ex)
            {
                return Json(new { resultado = false, mensaje = ex.Message });
            }
        }

        /// <summary>Foto de fondo opcional (campo "fondo" de la plantilla).</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.RedesCrearEditar))]
        public async Task<JsonResult> SubirFondo(int idFlyer, IFormFile fichero)
        {
            var f = _cnRedes.Datos.ObtenerFlyer(idFlyer, ObtenerIdSedeUsuario());
            if (f == null) return Json(new { resultado = false, mensaje = "Guarda el flyer antes de subir el fondo." });

            var (contenido, mime, error) = await LeerImagenAsync(fichero);
            if (error != null) return Json(new { resultado = false, mensaje = error });

            string clave = $"{IdIglesia}/redes/fondos/{Guid.NewGuid():N}{CN_Redes.Extension(mime!)}";
            await _almacen.GuardarAsync(clave, contenido!);
            if (f.Fondo_clave_almacen != null) _almacen.Borrar(f.Fondo_clave_almacen);
            f.Fondo_clave_almacen = clave;
            f.Fondo_canva_asset_id = null;
            f.Fondo_origen = Flyer.OrigenSubido;
            f.Fondo_credito = null;
            f.Fondo_credito_url = null;
            _cnRedes.Datos.ActualizarFlyer(f);
            return Json(new { resultado = true, mensaje = "Fondo subido." });
        }

        /// <summary>Rellena la plantilla de Canva con los datos del flyer y trae el PNG.</summary>
        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.RedesCrearEditar))]
        public async Task<JsonResult> GenerarFlyer(int id)
        {
            var f = _cnRedes.Datos.ObtenerFlyer(id, ObtenerIdSedeUsuario());
            if (f == null) return Json(new { resultado = false, mensaje = "Flyer no encontrado." });
            if (f.ID_plantilla is not int idPlantilla)
                return Json(new { resultado = false, mensaje = "Elige una plantilla de Canva en el flyer." });
            var plantilla = _cnRedes.Datos.ObtenerPlantilla(idPlantilla);
            if (plantilla == null || !plantilla.Activa)
                return Json(new { resultado = false, mensaje = "La plantilla ya no está disponible en Canva. Sincroniza las plantillas." });
            if (!_canva.Configurado)
                return Json(new { resultado = false, mensaje = "La integración con Canva todavía no está configurada en el servidor." });

            try
            {
                // Fondo automático: solo si la plantilla tiene campo "fondo" y no hay uno ya
                string? avisoFondo = null;
                if (f.Fondo_auto && !f.TieneFondo && PlantillaTieneCampo(plantilla, "fondo"))
                    avisoFondo = await CrearFondoAutomaticoAsync(f);

                // Imágenes: logos en su posición (campo logo_<posición>) y fondo
                var imagenes = new Dictionary<string, CanvaApi.ImagenParaCanva>();
                foreach (var (posicion, idLogo) in _cnRedes.Datos.LogosDeFlyer(f.ID))
                {
                    var logo = _cnRedes.Datos.ObtenerLogo(idLogo);
                    if (logo == null || !_almacen.Existe(logo.Clave_almacen)) continue;
                    imagenes["logo_" + posicion] = new CanvaApi.ImagenParaCanva
                    {
                        Contenido = await _almacen.LeerAsync(logo.Clave_almacen),
                        Nombre = logo.Nombre,
                        AssetId = logo.Canva_asset_id,
                        GuardarAsset = a => _cnRedes.Datos.GuardarAssetLogo(logo.ID, a)
                    };
                }
                if (f.Fondo_clave_almacen != null && _almacen.Existe(f.Fondo_clave_almacen))
                {
                    imagenes["fondo"] = new CanvaApi.ImagenParaCanva
                    {
                        Contenido = await _almacen.LeerAsync(f.Fondo_clave_almacen),
                        Nombre = "fondo " + f.Titulo,
                        AssetId = f.Fondo_canva_asset_id,
                        GuardarAsset = a => f.Fondo_canva_asset_id = a
                    };
                }
                else if (f.Fondo_origen == Flyer.OrigenCanva && f.Fondo_canva_asset_id != null)
                {
                    // Imagen de la carpeta "Fondos" de Canva: ya es un asset de la cuenta
                    imagenes["fondo"] = new CanvaApi.ImagenParaCanva { AssetId = f.Fondo_canva_asset_id, Nombre = "fondo" };
                }

                var diseno = await _canva.GenerarAsync(plantilla, $"{f.Titulo} · {f.Fecha_evento:dd/MM/yyyy}",
                                                       _cnRedes.CamposTexto(f), imagenes);

                if (diseno.Png != null)
                {
                    string clave = $"{IdIglesia}/redes/flyers/{f.ID}-{Guid.NewGuid():N}.png";
                    await _almacen.GuardarAsync(clave, diseno.Png);
                    if (f.Imagen_clave_almacen != null) _almacen.Borrar(f.Imagen_clave_almacen);
                    f.Imagen_clave_almacen = clave;
                }
                f.Canva_design_id = diseno.DesignId;
                f.Canva_edit_url = diseno.EditUrl;
                f.Canva_view_url = diseno.ViewUrl;
                f.Estado = "generado";
                f.Error_mensaje = null;
                f.Fecha_generacion = DateTime.Now;
                _cnRedes.Datos.ActualizarFlyer(f);

                string mensajeFinal = diseno.Png != null ? "Flyer generado." : "Diseño creado en Canva (no se pudo descargar la imagen; ábrelo en Canva).";
                if (avisoFondo != null) mensajeFinal += " " + avisoFondo;
                return Json(new { resultado = true, mensaje = mensajeFinal, edit_url = diseno.EditUrl });
            }
            catch (Exception ex)
            {
                f.Estado = "error";
                var msg = ex is CanvaException ? ex.Message : "Error inesperado al generar el flyer: " + ex.Message;
                f.Error_mensaje = msg.Length > 500 ? msg[..500] : msg;
                _cnRedes.Datos.ActualizarFlyer(f);
                return Json(new { resultado = false, mensaje = msg });
            }
        }

        private static bool PlantillaTieneCampo(CanvaPlantilla p, string campo)
        {
            try
            {
                var campos = JsonSerializer.Deserialize<Dictionary<string, string>>(p.Campos ?? "{}") ?? new();
                return campos.Keys.Any(k => string.Equals(k.Trim(), campo, StringComparison.OrdinalIgnoreCase));
            }
            catch (JsonException) { return false; }
        }

        /// <summary>
        /// Crea el fondo del flyer con la IA de Canva (solo donde Canva:IAImagenes está
        /// activo: hoy QA). Lo guarda como si fuera un fondo subido, para reutilizarlo al
        /// regenerar. Si no se puede, el flyer sale con la imagen que trae la plantilla.
        /// </summary>
        /// <returns>Aviso para el usuario si no se pudo crear, o null.</returns>
        private async Task<string?> CrearFondoAutomaticoAsync(Flyer f)
        {
            if (!_canva.IAImagenesActiva) return null;
            try
            {
                var (assetId, bytes) = await _canva.GenerarImagenAsync(
                    CN_Redes.PromptFondo(f), CN_Redes.AspectoCanva(f.Formato), "Fondo " + f.Titulo);
                string clave = $"{IdIglesia}/redes/fondos/{Guid.NewGuid():N}{CN_Redes.Extension(CN_Redes.TipoImagen(bytes) ?? "image/png")}";
                await _almacen.GuardarAsync(clave, bytes);
                f.Fondo_clave_almacen = clave;
                f.Fondo_canva_asset_id = assetId;
                f.Fondo_origen = Flyer.OrigenCanvaIA;
                f.Fondo_credito = null;
                f.Fondo_credito_url = null;
                _cnRedes.Datos.ActualizarFlyer(f);
                return null;
            }
            catch (Exception ex)
            {
                _log.LogInformation(ex, "IA de Canva no disponible para el fondo del flyer {Id}", f.ID);
                return "No se pudo crear el fondo con la IA de Canva; el flyer lleva la imagen de la plantilla.";
            }
        }

        private static string Recortar(string s, int max) => s.Length > max ? s[..max] : s;

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Redes))]
        public async Task<IActionResult> ImagenFlyer(int id, bool descargar = false)
        {
            var f = _cnRedes.Datos.ObtenerFlyer(id, ObtenerIdSedeUsuario());
            if (f?.Imagen_clave_almacen == null || !_almacen.Existe(f.Imagen_clave_almacen)) return NotFound();
            var bytes = await _almacen.LeerAsync(f.Imagen_clave_almacen);
            return descargar ? File(bytes, "image/png", $"flyer-{f.Fecha_evento:yyyyMMdd}-{f.ID}.png") : File(bytes, "image/png");
        }

        #endregion

        #region Canva: conexión y plantillas

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Redes))]
        public JsonResult EstadoCanva()
        {
            var c = _cnRedes.Datos.ObtenerConexion();
            return Json(new
            {
                configurado = _canva.Configurado,
                conectado = c != null,
                modo = c?.Modo,
                cuenta = c?.Nombre_cuenta,
                fecha = c?.Fecha_conexion?.ToString("dd/MM/yyyy HH:mm"),
                plantillas = _cnRedes.Datos.ListarPlantillas(soloActivas: true).Select(p =>
                {
                    var campos = JsonSerializer.Deserialize<Dictionary<string, string>>(p.Campos ?? "{}") ?? new();
                    return new
                    {
                        id = p.ID,
                        nombre = p.Nombre,
                        miniatura = p.Miniatura_url,
                        campos = campos.Select(k => new { nombre = k.Key, tipo = k.Value }),
                        posiciones_logo = campos.Keys.Where(k => k.StartsWith("logo_")).Select(k => k[5..])
                    };
                })
            });
        }

        /// <summary>Lleva al usuario a Canva para autorizar (OAuth con PKCE).</summary>
        [HttpGet]
        [RequierePermiso(nameof(Permisos.Redes))]
        public IActionResult ConectarCanva(string modo = "propia")
        {
            if (!PuedeConfigurarCanva) return RedirectToAction(nameof(Index));
            if (!_canva.Configurado)
            {
                TempData["MensajeCanva"] = "La integración con Canva todavía no está configurada en el servidor.";
                return RedirectToAction(nameof(Index));
            }
            // Por ahora cada iglesia conecta SU cuenta de Canva (lo hace el pastor, o el
            // equipo de Congrega entrando en la iglesia). Que Congrega preste su cuenta
            // (modo 'congrega') queda para el futuro: el código lo soporta, pero no se
            // ofrece. Para activarlo, quitar esta línea y volver a pintar el botón.
            modo = "propia";

            var (verifier, challenge) = CanvaApi.NuevoPkce();
            var state = Guid.NewGuid().ToString("N");

            // Canva vuelve siempre a la misma RedirectUri (sin subdominio), donde no está
            // la sesión de la iglesia. Se anota el subdominio en el state, que Canva
            // devuelve tal cual, para que CanvaCallback reenvíe al usuario a su dirección.
            if (SubdominioIglesia.Obtener(HttpContext) is { } iglesiaHost)
                state += "." + iglesiaHost.Subdominio;

            // verifier, state, modo e iglesia viajan cifrados en una cookie de 10 minutos
            var datos = JsonSerializer.Serialize(new { verifier, state, modo, iglesia = IdIglesia, usuario = IdUsuario });
            Response.Cookies.Append(CookieOAuth, _protector.Protect(datos), new CookieOptions
            {
                HttpOnly = true,
                Secure = Request.IsHttps, // en desarrollo Canva exige volver a http://127.0.0.1
                SameSite = SameSiteMode.Lax, // vuelve desde canva.com con un GET
                MaxAge = TimeSpan.FromMinutes(10)
            });
            return Redirect(_canva.UrlAutorizacion(state, challenge));
        }

        /// <summary>Vuelta desde Canva. La URL debe estar dada de alta en el Developer Portal.</summary>
        [HttpGet]
        // Sin sesión a propósito: Canva vuelve a la dirección general (www), donde no
        // está la sesión del subdominio, y lo único que se hace ahí es reenviar. Sin
        // sesión, PuedeConfigurarCanva es false y la acción no conecta nada.
        [AllowAnonymous]
        public async Task<IActionResult> CanvaCallback(string? code, string? state, string? error)
        {
            // Vuelta a la dirección general con un state que trae subdominio: se reenvía
            // la misma respuesta al subdominio, donde están la sesión y la cookie OAuth.
            if (SubdominioIglesia.Obtener(HttpContext) is null && UrlCallbackEnSubdominio(state) is { } reenvio)
            {
                var query = QueryString.Create(new Dictionary<string, string?>
                {
                    ["code"] = code, ["state"] = state, ["error"] = error
                }.Where(p => p.Value != null));
                return Redirect(reenvio + query);
            }

            string? cookie = Request.Cookies[CookieOAuth];
            Response.Cookies.Delete(CookieOAuth);

            if (!PuedeConfigurarCanva || cookie == null)
            {
                TempData["MensajeCanva"] = "No se ha podido completar la conexión con Canva. Vuelve a intentarlo.";
                return RedirectToAction(nameof(Index));
            }
            if (!string.IsNullOrEmpty(error) || string.IsNullOrEmpty(code))
            {
                TempData["MensajeCanva"] = "Se ha cancelado la conexión con Canva.";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                using var doc = JsonDocument.Parse(_protector.Unprotect(cookie));
                var raiz = doc.RootElement;
                // Mismo state, misma iglesia y mismo usuario que inició la conexión
                if (raiz.GetProperty("state").GetString() != state ||
                    raiz.GetProperty("iglesia").GetInt32() != IdIglesia ||
                    raiz.GetProperty("usuario").GetInt32() != IdUsuario)
                {
                    TempData["MensajeCanva"] = "La respuesta de Canva no corresponde a esta sesión. Vuelve a intentarlo.";
                    return RedirectToAction(nameof(Index));
                }

                await _canva.ConectarAsync(code, raiz.GetProperty("verifier").GetString()!,
                                           raiz.GetProperty("modo").GetString() ?? "propia", IdUsuario);

                // Las plantillas se traen ya, para que el usuario pueda empezar
                try { _cnRedes.Datos.SincronizarPlantillas(await _canva.LeerPlantillasAsync()); }
                catch (CanvaException ex) { TempData["MensajeCanva"] = "Canva conectado, pero no se pudieron leer las plantillas: " + ex.Message; return RedirectToAction(nameof(Index)); }

                TempData["MensajeCanva"] = "Canva conectado correctamente.";
            }
            catch (Exception ex)
            {
                TempData["MensajeCanva"] = ex is CanvaException ? ex.Message : "No se ha podido conectar con Canva: " + ex.Message;
            }
            return RedirectToAction(nameof(Index));
        }

        /// <summary>
        /// Dirección de CanvaCallback en el subdominio anotado en el state
        /// ("guid.vyfillescas" → https://vyfillescas.congrega.es/Redes/CanvaCallback),
        /// o null si el state no trae subdominio válido.
        /// </summary>
        /// <remarks>
        /// El host se construye con el dominio de la petición actual, nunca con lo que
        /// venga en el state, para que nadie pueda usar esto para mandar a otro sitio.
        /// </remarks>
        private string? UrlCallbackEnSubdominio(string? state)
        {
            var punto = state?.IndexOf('.') ?? -1;
            if (punto < 0) return null;

            var subdominio = state![(punto + 1)..];
            if (!SubdominioIglesia.EsValido(subdominio)) return null;

            // www.congrega.es → congrega.es; en desarrollo 127.0.0.1 → localhost
            var host = Request.Host.Host;
            if (host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) host = host[4..];
            if (System.Net.IPAddress.TryParse(host, out _)) host = "localhost";

            var puerto = Request.Host.Port is { } p ? ":" + p : "";
            return $"{Request.Scheme}://{subdominio}.{host}{puerto}/Redes/CanvaCallback";
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.Redes))]
        public JsonResult DesconectarCanva()
        {
            if (!PuedeConfigurarCanva) return SinPermiso();
            _cnRedes.Datos.EliminarConexion();
            return Json(new { resultado = true, mensaje = "Canva desconectado." });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.RedesCrearEditar))]
        public async Task<JsonResult> SincronizarPlantillas()
        {
            try
            {
                int n = _cnRedes.Datos.SincronizarPlantillas(await _canva.LeerPlantillasAsync());
                return Json(new { resultado = true, mensaje = $"{n} plantilla(s) con campos encontradas en Canva." });
            }
            catch (CanvaException ex) { return Json(new { resultado = false, mensaje = ex.Message }); }
        }

        #endregion

        /// <summary>Lee y valida una imagen subida (PNG, JPG o WEBP de hasta 5 MB).</summary>
        private static async Task<(byte[]? contenido, string? mime, string? error)> LeerImagenAsync(IFormFile? fichero)
        {
            if (fichero == null || fichero.Length == 0) return (null, null, "No has elegido ninguna imagen.");
            if (fichero.Length > CN_Redes.MaximoBytesImagen) return (null, null, "La imagen pasa de 5 MB.");

            using var ms = new MemoryStream();
            await fichero.CopyToAsync(ms);
            var contenido = ms.ToArray();
            var mime = CN_Redes.TipoImagen(contenido);
            return mime == null
                ? (null, null, "Solo se admiten imágenes PNG, JPG o WEBP.")
                : (contenido, mime, null);
        }
    }
}
