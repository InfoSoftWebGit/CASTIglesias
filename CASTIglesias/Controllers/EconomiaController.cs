using CapaDatos;
using CapaEntidad;
using CapaNegocio;
using CASTIglesias.Filters;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Security.Claims;

namespace CASTIglesias.Controllers
{
    // Asegurarse de que BaseController ahora devuelve 'int' en ObtenerIdSedeUsuario()
    [Authorize]
    public class EconomiaController : BaseController
    {
        private readonly CN_Diezmo _negocioDiezmo;
        private readonly CN_Concepto _negocioConcepto;
        private readonly CN_Miembros _negocioMiembros;
        private readonly CN_Usuarios _cnUsuario;
        private readonly CN_Gasto _cnGasto;
        private readonly CN_Zonas _cnZonas;
        private readonly CN_CuentasBancarias _cnCuentas;

        public EconomiaController(
            CN_Diezmo negocioDiezmo,
            CN_Concepto negocioConcepto,
            CN_Miembros negocioMiembro,
            CN_Sedes negocioSedes,
            CN_Usuarios negocioUsuarios,
            CN_Permisos negocioPermisos,
            CN_Gasto cnGasto,
            CN_Zonas cnZonas,
            CN_CuentasBancarias cnCuentas
        ) : base(negocioSedes,negocioPermisos)
        {
            _negocioDiezmo = negocioDiezmo;
            _negocioConcepto = negocioConcepto;
            _negocioMiembros = negocioMiembro;
            _cnUsuario = negocioUsuarios;
            _cnGasto = cnGasto;
            _cnZonas = cnZonas;
            _cnCuentas = cnCuentas;
        }

        // ------------------------------------------------------------------------------------------------
        #region Diezmos

        [RequierePermiso(nameof(Permisos.Diezmos))]
        public IActionResult Diezmos()
        {
            // 🎉 Lógica de Permisos para la Vista Diezmos
            // El BaseController ya ha cargado ViewBag.PermisosMiembro en OnActionExecuting.

            // 1. Obtener los permisos del ViewBag
            var permisos = ViewBag.PermisosMiembro as Permisos;

            // 2. Verificar si el rol actual es uno que tiene acceso total (AdminGlobal, PastorGeneral, PastorSede)
            bool esRolAltoGlobal = HttpContext.User.IsInRole("AdminGlobal") || HttpContext.User.IsInRole("PastorGeneral");
            bool esPastorSede = HttpContext.User.IsInRole("PastorSede");
            bool tieneAccesoTotal = esRolAltoGlobal || esPastorSede;

            // 3. Evaluar el permiso de VISTA. Si no es un rol alto y no tiene el permiso explícito de vista, redirigir.
            if (!tieneAccesoTotal && (permisos == null || permisos.Diezmos == false))
            {
                // Si el usuario no tiene acceso total y su objeto de permisos es nulo o el permiso específico es false.
                return RedirectToAction("NoAutorizado", "Home");
            }

            return View();
        }

        [RequierePermiso(nameof(Permisos.Diezmos))]
        public JsonResult ListarDiezmos()
        {
            try
            {
                // 1. Obtener el ID de sede. Ahora devuelve INT (1000 para Global).
                int sedeID = ObtenerIdSedeUsuario();

                // 2. Pasar el 'int' no anulable a la capa de negocio.
                // La CN/CD debe manejar 1000 como "Todas las Sedes".
                var oListaDiezmos = _negocioDiezmo.ListarDiezmos(sedeID);
                var oListaConceptos = _negocioConcepto.ListarConceptos(sedeID);


                var data = oListaDiezmos.GroupJoin(oListaConceptos,
                    diezmo => diezmo.ID_concepto,
                    concepto => concepto.ID_concepto,
                    (diezmo, conceptos) => new { diezmo, conceptos })
                    .SelectMany(x => x.conceptos.DefaultIfEmpty(),
                    (diezmo, concepto) => new
                    {
                        diezmo.diezmo.ID_diezmo,
                        diezmo.diezmo.ID_miembro,
                        diezmo.diezmo.numero_miembro,
                        diezmo.diezmo.nombre_miembro,
                        diezmo.diezmo.apellidos_miembro,
                        diezmo.diezmo.ID_concepto,
                        nombre_concepto = concepto != null ? concepto.nombre_concepto : "Desconocido",
                        diezmo.diezmo.cantidad_diezmo,
                        diezmo.diezmo.sede,
                        fecha_diezmo = diezmo.diezmo.fecha_diezmo,
                        FechaFormateada = diezmo.diezmo.FechaFormateada
                    }).ToList();

                return Json(new { data });
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.DiezmosCrearEditar))]
        public JsonResult IngresarDiezmo(Diezmo objeto)
        {
            string mensaje = "";
            object resultado = null;
            bool operacionExitosa = false;

            try
            {
                // 1. Obtener el ID de sede. Ahora devuelve INT (1000 para Global).
                int sedeID = ObtenerIdSedeUsuario(); // 👈 CAMBIADO a 'int'

                // 2. Restricción para Administrador Global (1000)
                // El Admin Global no debe poder ingresar datos sin seleccionar una sede específica.
                if (sedeID == 1000) // 👈 NUEVA LÓGICA: Comprobación con 1000
                {
                    throw new UnauthorizedAccessException("El usuario es Administrador Global. Debe seleccionar una sede específica para ingresar diezmos.");
                }

                // 3. Obtener datos del miembro (si aplica)
                if (objeto.ID_miembro > 0)
                {
                    // ID_miembro es int?, pero sabemos que tiene valor (> 0), así que usamos .Value
                    // Se asume que ObtenerMiembroPorId acepta un ID de sede y que 'objeto.ID_miembro' es int?
                    // Si la entidad Diezmo tuviera ID_miembro como int, se usaría directamente.
                    Miembro miembro = _negocioMiembros.ObtenerMiembroPorId(objeto.ID_miembro.Value);

                    if (miembro != null)
                    {
                        objeto.numero_miembro = miembro.numero_miembro;
                    }
                }

                // 4. Asignar la sede actual
                objeto.ID_sede = sedeID;
                objeto.sede = ObtenerNombreSede(sedeID); // 👈 CAMBIADO: Paso 'int' al método

                // 5. Registrar o Editar
                if (objeto.ID_diezmo == 0)
                {
                    resultado = _negocioDiezmo.IngresarDiezmo(objeto, sedeID, out mensaje); // 👈 Paso 'int'
                    operacionExitosa = (int)resultado > 0;
                }
                else
                {
                    operacionExitosa = _negocioDiezmo.EditarDiezmo(objeto, sedeID, out mensaje); // 👈 Paso 'int'
                    resultado = operacionExitosa ? objeto.ID_diezmo : 0;
                }

                // 6. Obtener nombre del concepto para la respuesta
                if (operacionExitosa)
                {
                    var concepto = _negocioConcepto.ListarConceptos(sedeID)
                        .FirstOrDefault(c => c.ID_concepto == objeto.ID_concepto);

                    if (concepto != null)
                    {
                        objeto.nombre_concepto = concepto.nombre_concepto;
                    }
                }

                return Json(new { resultado = (int)resultado, mensaje = mensaje, objeto });
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { resultado = 0, mensaje = ErrorHelper.Mensaje(ex), objeto = (Diezmo)null, error = true });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = 0, mensaje = "Error interno: " + ErrorHelper.Mensaje(ex), objeto = (Diezmo)null, error = true });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.DiezmosEliminar))]
        public JsonResult EliminarDiezmo(int id)
        {
            try
            {
                // 1. Obtener el ID de sede. Ahora devuelve INT (1000 para Global).
                int sedeID = ObtenerIdSedeUsuario(); // 👈 CAMBIADO a 'int'
                string mensaje;

                // Nota: Tu capa de negocio debe permitir la eliminación a los usuarios con sedeID=1000 si tienen permisos.
                bool resultado = _negocioDiezmo.EliminarDiezmo(id, sedeID, out mensaje); // 👈 Paso 'int'
                return Json(new { resultado, mensaje });
            }
            catch (UnauthorizedAccessException ex)
            {
                // Manejar la excepción: devolver JSON de error si falla la autorización
                return Json(new { resultado = false, mensaje = ErrorHelper.Mensaje(ex), error = true });
            }
        }

        #endregion

        // ------------------------------------------------------------------------------------------------
        #region Miembros

        // Lo usan Asistencia (para buscar a quien pasa lista), Diezmos, Gastos y
        // Cuentas bancarias (estas dos con el permiso de Gastos). Si otra pantalla
        // empieza a usarlo, hay que añadir su permiso aquí o dejará de funcionar
        // sin decir por qué.
        [HttpGet]
        [RequierePermiso(nameof(Permisos.Asistencia), nameof(Permisos.Diezmos), nameof(Permisos.Gastos))]
        public JsonResult BuscarMiembros(string busqueda, string tipoBusqueda)
        {
            try
            {
                // 1. Obtener el ID de sede. Ahora devuelve INT (1000 para Global).
                int sedeID = ObtenerIdSedeUsuario(); // 👈 CAMBIADO a 'int'

                if (string.IsNullOrWhiteSpace(busqueda))
                {
                    return Json(new { data = new List<object>() });
                }

                List<Miembro> oListaMiembros;
                string busquedaLimpia = busqueda.Trim();

                // Búsqueda por NÚMERO DE MIEMBRO
                if (int.TryParse(busquedaLimpia, out int num_miembro))
                {
                    oListaMiembros = _negocioMiembros.BuscarMiembroPorID(sedeID, num_miembro); // 👈 Paso 'int'
                }
                // Búsqueda por TEXTO (Nombre o Apellido)
                else
                {
                    oListaMiembros = _negocioMiembros.BuscarMiembrosPorTexto(sedeID, busquedaLimpia); // 👈 Paso 'int'
                }

                // Mapear el resultado para el front-end
                var data = oListaMiembros.Select(m => new
                {
                    id_miembro = m.id_miembro,
                    numero_miembro = m.numero_miembro,
                    nombre_miembro = m.nombre_miembro,
                    apellidos_miembro = m.apellidos_miembro
                }).ToList();

                return Json(new { data });
            }
            catch (Exception ex)
            {
                return Json(new { data = new List<object>(), error = "Error al buscar miembros: " + ErrorHelper.Mensaje(ex) });
            }
        }

        #endregion

        // ------------------------------------------------------------------------------------------------
        #region Conceptos

        [RequierePermiso(nameof(Permisos.Conceptos))]
        public IActionResult Conceptos()
        {

            var permisos = ViewBag.PermisosMiembro as Permisos;

            bool esRolAltoGlobal = HttpContext.User.IsInRole("AdminGlobal") || HttpContext.User.IsInRole("PastorGeneral");
            bool esPastorSede = HttpContext.User.IsInRole("PastorSede");
            bool tieneAccesoTotal = esRolAltoGlobal || esPastorSede;

            if (!tieneAccesoTotal && (permisos == null || permisos.Conceptos == false))
            {
                return RedirectToAction("NoAutorizado", "Home");
            }

            return View();
        }


        [HttpGet]
        [RequierePermiso(nameof(Permisos.Conceptos))]
        public JsonResult ListarConceptos()
        {
            try
            {
                // 1. Obtener el ID de sede. Ahora devuelve INT (1000 para Global).
                int sedeID = ObtenerIdSedeUsuario(); // 👈 CAMBIADO a 'int'

                // 2. Listar conceptos filtrando por sedeID (La CN/CD maneja el 1000 para todas las sedes)
                var oListaConceptos = _negocioConcepto.ListarConceptos(sedeID); // 👈 Paso 'int'

                // 3. Mapear los resultados
                var data = oListaConceptos.Select(c => new
                {
                    c.ID_concepto,
                    c.nombre_concepto,
                    c.ID_sede,
                    // Usar el ID_sede del concepto para obtener el NOMBRE (esto es importante 
                    // si el Admin Global ve conceptos de sedes específicas)
                    nombre_sede = ObtenerNombreSede(c.ID_sede)
                }).ToList();

                return Json(new { data });
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.ConceptosCrearEditar))]
        public JsonResult IngresarConcepto(Concepto obj)
        {
            string mensaje = string.Empty;

            try
            {
                // 1. Obtener el ID de sede. Ahora devuelve INT (1000 para Global).
                int sedeID = ObtenerIdSedeUsuario(); // 👈 CAMBIADO a 'int'

                // 2. Restricción para Administrador Global (1000)
                if (sedeID == 1000) // 👈 NUEVA LÓGICA: Comprobación con 1000
                {
                    throw new UnauthorizedAccessException("El usuario es Administrador Global. Debe seleccionar una sede específica para ingresar conceptos.");
                }

                // 3. Registrar (CN asigna obj.ID_sede = sedeID antes de la BD)
                int idGenerado = _negocioConcepto.RegistrarConceptos(obj, sedeID, out mensaje); // 👈 Paso 'int'

                if (idGenerado != 0)
                {
                    obj.ID_concepto = idGenerado;

                    // 4. Crear el objeto de respuesta con el nombre de la sede
                    var objetoRespuesta = new
                    {
                        obj.ID_concepto,
                        obj.nombre_concepto,
                        ID_sede = sedeID,
                        nombre_sede = ObtenerNombreSede(sedeID) // 👈 Paso 'int'
                    };

                    return Json(new { resultado = idGenerado, mensaje = string.Empty, objeto = objetoRespuesta });
                }
                else
                {
                    return Json(new { resultado = 0, mensaje = mensaje });
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { resultado = 0, mensaje = ErrorHelper.Mensaje(ex), error = true });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.ConceptosCrearEditar))]
        public JsonResult EditarConcepto(Concepto obj)
        {
            string mensaje = string.Empty;

            try
            {
                // 1. Obtener el ID de sede. Ahora devuelve INT (1000 para Global).
                int sedeID = ObtenerIdSedeUsuario(); // 👈 CAMBIADO a 'int'

                // 2. Restricción para Administrador Global (1000)
                if (sedeID == 1000) // 👈 NUEVA LÓGICA: Comprobación con 1000
                {
                    throw new UnauthorizedAccessException("El usuario es Administrador Global. Debe seleccionar una sede específica para editar conceptos.");
                }

                // 3. Editar (CN asigna obj.ID_sede = sedeID para validación de seguridad)
                bool resultado = _negocioConcepto.EditarConcepto(obj, sedeID, out mensaje); // 👈 Paso 'int'

                if (resultado)
                {
                    // 4. Crear el objeto de respuesta con el nombre de la sede
                    var objetoRespuesta = new
                    {
                        obj.ID_concepto,
                        obj.nombre_concepto,
                        ID_sede = sedeID,
                        nombre_sede = ObtenerNombreSede(sedeID) // 👈 Paso 'int'
                    };

                    return Json(new { resultado = 1, mensaje = string.Empty, objeto = objetoRespuesta });
                }
                else
                {
                    return Json(new { resultado = 0, mensaje = mensaje });
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { resultado = 0, mensaje = ErrorHelper.Mensaje(ex), error = true });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.ConceptosEliminar))]
        public JsonResult EliminarConcepto(int id)
        {
            try
            {
                // 1. Obtener el ID de sede. Ahora devuelve INT (1000 para Global).
                int sedeID = ObtenerIdSedeUsuario(); // 👈 CAMBIADO a 'int'

                // 2. Restricción para Administrador Global (1000)
                if (sedeID == 1000) // 👈 NUEVA LÓGICA: Comprobación con 1000
                {
                    throw new UnauthorizedAccessException("El usuario es Administrador Global. Debe seleccionar una sede específica para eliminar conceptos.");
                }

                string mensaje = string.Empty;
                bool resultado = _negocioConcepto.EliminarConcepto(id, sedeID, out mensaje); // 👈 Paso 'int'

                if (resultado)
                {
                    return Json(new { resultado = 1, mensaje = string.Empty });
                }
                else
                {
                    return Json(new { resultado = 0, mensaje = mensaje });
                }
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { resultado = 0, mensaje = ErrorHelper.Mensaje(ex), error = true });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.ConceptosCrearEditar))]
        public JsonResult GuardarConcepto(Concepto obj)
        {
            if (obj.ID_concepto == 0)
                return IngresarConcepto(obj);
            else
                return EditarConcepto(obj);
        }

        [HttpGet]
        public JsonResult ObtenerConceptos()
        {
            try
            {
                // 1. Obtener el ID de sede. Ahora devuelve INT (1000 para Global).
                int sedeID = ObtenerIdSedeUsuario(); // 👈 CAMBIADO a 'int'

                // 2. Listar Conceptos
                var lista = _negocioConcepto.ListarConceptos(sedeID) // 👈 Paso 'int'
                    .Select(c => new
                    {
                        c.ID_concepto,
                        nombre_concepto = c.nombre_concepto
                    })
                    .ToList();

                return Json(new { data = lista });
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { data = new object[0], error = true, mensaje = ErrorHelper.Mensaje(ex) });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = ErrorHelper.Mensaje(ex) });
            }
        }
        #endregion

        // ------------------------------------------------------------------------------------------------
        #region Gastos

        [RequierePermiso(nameof(Permisos.Gastos))]
        public IActionResult Gastos()
        {
            var permisos = ViewBag.PermisosMiembro as Permisos;
            bool tieneAccesoTotal = HttpContext.User.IsInRole("AdminGlobal")
                || HttpContext.User.IsInRole("PastorGeneral")
                || HttpContext.User.IsInRole("PastorSede");

            if (!tieneAccesoTotal && (permisos == null || !permisos.Gastos))
                return RedirectToAction("NoAutorizado", "Home");

            int sedeID = ObtenerIdSedeUsuario();
            ViewBag.Zonas = _cnZonas.ListarZonas(sedeID);
            ViewBag.CuentasBancarias = _cnCuentas.ListarDeIglesia(sedeID, soloActivas: true);
            return View();
        }

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Gastos))]
        public JsonResult ListarGastos()
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var data = _cnGasto.ListarGastos(sedeID);
                return Json(new { data });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.GastosCrearEditar))]
        public JsonResult GuardarGasto(Gasto obj, string? iban_miembro)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                if (sedeID == 1000)
                    throw new UnauthorizedAccessException("El Administrador Global debe seleccionar una sede específica.");

                string mensaje;
                int resultado;
                if (obj.id_gasto == 0)
                    resultado = _cnGasto.IngresarGasto(obj, iban_miembro, sedeID, out mensaje);
                else
                    resultado = _cnGasto.EditarGasto(obj, iban_miembro, sedeID, out mensaje) ? obj.id_gasto : 0;

                return Json(new { resultado, mensaje });
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { resultado = 0, mensaje = ErrorHelper.Mensaje(ex) });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = 0, mensaje = "Error interno: " + ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.GastosEliminar))]
        public JsonResult EliminarGasto(int id)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                bool resultado = _cnGasto.EliminarGasto(id, sedeID, out string mensaje);
                return Json(new { resultado, mensaje });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = false, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        #endregion

        // ------------------------------------------------------------------------------------------------
        #region DetallePago

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Gastos))]
        public JsonResult ListarDetallePagos(int? numeroPago = null)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var data = _cnGasto.ListarDetallePagos(sedeID);
                if (numeroPago.HasValue)
                    data = data.Where(d => d.numero_pago == numeroPago.Value).ToList();
                return Json(new { data });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.GastosCrearEditar))]
        public JsonResult GuardarDetallePago(DetallePago obj, string? iban_miembro)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                if (sedeID == 1000)
                    throw new UnauthorizedAccessException("El Administrador Global debe seleccionar una sede específica.");

                string mensaje;
                int resultado;
                if (obj.id_detalle == 0)
                    resultado = _cnGasto.IngresarDetallePago(obj, iban_miembro, sedeID, out mensaje);
                else
                    resultado = _cnGasto.EditarDetallePago(obj, iban_miembro, sedeID, out mensaje) ? obj.id_detalle : 0;

                return Json(new { resultado, mensaje });
            }
            catch (UnauthorizedAccessException ex)
            {
                return Json(new { resultado = 0, mensaje = ErrorHelper.Mensaje(ex) });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = 0, mensaje = "Error interno: " + ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.GastosEliminar))]
        public JsonResult EliminarDetallePago(int id)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                bool resultado = _cnGasto.EliminarDetallePago(id, sedeID, out string mensaje);
                return Json(new { resultado, mensaje });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = false, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        #endregion

        // ------------------------------------------------------------------------------------------------
        #region Cuentas bancarias
        // Cuentas de la iglesia y cuentas propias de miembros (IBAN para reembolsar
        // gastos). Usan los permisos de Gastos: quien lleva los gastos es quien
        // necesita saber de qué cuenta sale el dinero o a qué IBAN devolverlo.

        [RequierePermiso(nameof(Permisos.Gastos))]
        public IActionResult CuentasBancarias()
        {
            int sedeID = ObtenerIdSedeUsuario();
            ViewBag.EsSedeGlobal = sedeID == 1000;
            ViewBag.NombreSedeActual = sedeID == 1000 ? string.Empty : ObtenerNombreSede(sedeID);
            return View();
        }

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Gastos))]
        public JsonResult ListarCuentasBancarias()
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                // Nombres explícitos: con el camelCase por defecto, "IBAN_formateado"
                // saldría como "ibaN_formateado".
                var data = _cnCuentas.ListarDeIglesia(sedeID).Select(c => new
                {
                    id = c.ID,
                    alias = c.Alias,
                    titular = c.Titular,
                    banco = c.Banco,
                    iban = c.IBAN,
                    iban_formateado = c.IBAN_formateado,
                    bic = c.BIC,
                    observaciones = c.Observaciones,
                    activa = c.Activa,
                    id_sede = c.ID_sede,
                    nombre_sede = c.ID_sede.HasValue ? ObtenerNombreSede(c.ID_sede.Value) : null
                });
                return Json(new { data });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpGet]
        [RequierePermiso(nameof(Permisos.Gastos))]
        public JsonResult ListarCuentasMiembros()
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                var data = _cnCuentas.ListarDeMiembros(sedeID).Select(c => new
                {
                    id = c.ID,
                    id_miembro = c.ID_miembro,
                    nombre_miembro = c.nombre_miembro,
                    iban = c.IBAN,
                    iban_formateado = c.IBAN_formateado
                });
                return Json(new { data });
            }
            catch (Exception ex)
            {
                return Json(new { data = new object[0], error = ErrorHelper.Mensaje(ex) });
            }
        }

        /// <summary>IBAN guardado de un miembro, para rellenar el gasto con "Cuenta Propia".</summary>
        [HttpGet]
        [RequierePermiso(nameof(Permisos.Gastos))]
        public JsonResult ObtenerIbanMiembro(int idMiembro)
        {
            var cuenta = _cnCuentas.ObtenerDeMiembro(idMiembro);
            // Si no se pudo descifrar, vacío: "···· 1234" no es un IBAN que se pueda volver a guardar
            return Json(new { iban = string.IsNullOrEmpty(cuenta?.IBAN) ? string.Empty : cuenta.IBAN_formateado });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.GastosCrearEditar))]
        public JsonResult GuardarCuentaBancaria(CuentaBancaria obj, string? iban, bool solo_esta_sede)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                int resultado = _cnCuentas.Guardar(obj, iban, solo_esta_sede, sedeID, out string mensaje);
                return Json(new { resultado, mensaje });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = 0, mensaje = "Error interno: " + ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.GastosCrearEditar))]
        public JsonResult GuardarIbanMiembro(int id_miembro, string? iban)
        {
            try
            {
                int resultado = _cnCuentas.GuardarDeMiembro(id_miembro, iban, out string mensaje);
                return Json(new { resultado, mensaje });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = 0, mensaje = "Error interno: " + ErrorHelper.Mensaje(ex) });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        [RequierePermiso(nameof(Permisos.GastosEliminar))]
        public JsonResult EliminarCuentaBancaria(int id)
        {
            try
            {
                int sedeID = ObtenerIdSedeUsuario();
                bool resultado = _cnCuentas.Eliminar(id, sedeID, out string mensaje);
                return Json(new { resultado, mensaje });
            }
            catch (Exception ex)
            {
                return Json(new { resultado = false, mensaje = ErrorHelper.Mensaje(ex) });
            }
        }

        #endregion
    }
}
