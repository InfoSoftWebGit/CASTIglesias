using CapaEntidad;
using CapaNegocio;
using CASTIglesias.Models;
using CASTIglesias.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace CASTIglesias.Controllers
{
    /// <summary>
    /// Pantalla del administrador de plataforma (el equipo de Congrega) para elegir
    /// en qué iglesia cliente trabajar.
    /// </summary>
    /// <remarks>
    /// Cada acción comprueba el permiso contra la BBDD además del claim, para que
    /// retirarlo por SQL tenga efecto aunque haya una sesión abierta.
    /// Dentro de la iglesia elegida el administrador actúa como AdminGlobal de esa
    /// iglesia; nunca ve datos de dos iglesias a la vez.
    /// </remarks>
    [Authorize]
    public class PlataformaController : BaseController
    {
        private readonly CN_Plataforma _negocioPlataforma;

        public PlataformaController(CN_Sedes negocioSedes, CN_Permisos negocioPermisos, CN_Plataforma negocioPlataforma)
            : base(negocioSedes, negocioPermisos)
        {
            _negocioPlataforma = negocioPlataforma;
        }

        private bool EsAdminVerificado() =>
            SesionClaims.EsAdminPlataforma(User) &&
            _negocioPlataforma.EsAdminPlataforma(SesionClaims.ObtenerIdUsuario(User));

        /// <summary>
        /// En el subdominio de una iglesia, el administrador solo puede trabajar con esa:
        /// así la dirección del navegador siempre coincide con los datos que se ven.
        /// En www (sin iglesia de host) puede elegir cualquiera, como siempre.
        /// </summary>
        private bool PermitidaEnEsteHost(int idIglesia) =>
            SubdominioIglesia.Obtener(HttpContext) is not { } host || host.Id == idIglesia;

        [HttpGet]
        public IActionResult Index(string? buscar)
        {
            // 404 en vez de 403: no se revela que la pantalla existe a quien no debe verla
            if (!EsAdminVerificado()) return NotFound();

            var host = SubdominioIglesia.Obtener(HttpContext);
            ViewBag.Buscar = buscar;
            ViewBag.IdIglesiaActiva = SesionClaims.ObtenerIdIglesia(User);
            ViewBag.IglesiaHost = host;
            return View(host is null
                ? _negocioPlataforma.ListarIglesias(buscar)
                : _negocioPlataforma.ListarIglesias(null, host.Id));
        }

        /// <summary>
        /// Activa o desactiva el área financiera de una iglesia.
        /// </summary>
        /// <remarks>
        /// El área financiera se vende aparte y todavía no hay pasarela, así que
        /// de momento la contrata el administrador de plataforma desde aquí.
        /// Cuando el dato salga del plan contratado, esta acción desaparece.
        /// </remarks>
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CambiarModuloFinanzas(int idIglesia, bool activo)
        {
            if (!EsAdminVerificado()) return NotFound();
            if (!PermitidaEnEsteHost(idIglesia))
                return Json(new { resultado = false, activo = !activo, mensaje = "Desde esta dirección solo se puede gestionar su propia iglesia." });

            bool cambiado = _negocioPlataforma.CambiarModuloFinanzas(idIglesia, activo);

            return Json(new
            {
                resultado = cambiado,
                activo,
                mensaje = cambiado
                    ? (activo ? "Área financiera activada." : "Área financiera desactivada.")
                    : "No se pudo cambiar el área financiera de esa iglesia."
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Entrar(int idIglesia, string? motivo)
        {
            if (!EsAdminVerificado()) return NotFound();
            if (!PermitidaEnEsteHost(idIglesia))
            {
                TempData["ErrorPlataforma"] = "Desde esta dirección solo se puede entrar en su propia iglesia.";
                return RedirectToAction(nameof(Index));
            }

            int idUsuario = SesionClaims.ObtenerIdUsuario(User);
            var ip = HttpContext.Connection.RemoteIpAddress?.ToString();

            var iglesia = _negocioPlataforma.EntrarEnIglesia(idUsuario, idIglesia, motivo, ip, out string mensaje);
            if (iglesia == null)
            {
                TempData["ErrorPlataforma"] = mensaje;
                return RedirectToAction(nameof(Index));
            }

            // Se cambia la iglesia activa y se entra con acceso total a sus sedes.
            // El rol pasa a AdminGlobal para que todas las comprobaciones existentes
            // (IsInRole en vistas y controladores) le den acceso completo en esa iglesia.
            await SesionClaims.ReemplazarAsync(HttpContext, new Dictionary<string, string>
            {
                [SesionClaims.IdIglesia] = iglesia.ID.ToString(),
                [SesionClaims.NombreIglesia] = iglesia.nombre_iglesia ?? string.Empty,
                [SesionClaims.IdSede] = Sedes.TodasLasSedes.ToString(),
                [SesionClaims.NombreSede] = "Todas las Sedes",
                [SesionClaims.Multisede] = "true",
                [ClaimTypes.Role] = "AdminGlobal"
            });

            return RedirectToAction("Bienvenida", "Home");
        }
    }
}
