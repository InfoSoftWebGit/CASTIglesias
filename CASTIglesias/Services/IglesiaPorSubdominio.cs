using System.Text.RegularExpressions;
using CapaNegocio;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;

namespace CASTIglesias.Services
{
    /// <summary>
    /// Iglesia a la que pertenece el host de la petición (vyfillescas.congrega.es).
    /// </summary>
    public sealed record IglesiaDelHost(int Id, string Nombre, string Subdominio, string? Estado);

    /// <summary>
    /// Reglas del subdominio de cada iglesia y acceso a la iglesia resuelta en la petición.
    /// </summary>
    public static class SubdominioIglesia
    {
        private const string ClaveItems = "Congrega.IglesiaDelHost";

        /// <summary>Cookie con la que, fuera de producción, se simula un subdominio.</summary>
        public const string CookiePrueba = "congrega_iglesia_prueba";

        /// <summary>
        /// Nombres que no pueden ser de ninguna iglesia: o ya tienen uso (www, qa) o
        /// es probable que lo tengan, y una iglesia que los ocupase lo bloquearía.
        /// </summary>
        public static readonly HashSet<string> Reservados = new(StringComparer.Ordinal)
        {
            "www", "qa", "api", "admin", "app", "apps", "mail", "correo", "smtp", "imap", "pop",
            "ftp", "blog", "soporte", "ayuda", "help", "static", "cdn", "assets", "dev", "test",
            "pruebas", "staging", "demo-qa", "panel", "plataforma", "congrega", "status", "estado",
        };

        // Etiqueta DNS válida: minúsculas, números y guiones, sin guion al principio ni al final.
        private static readonly Regex Formato = new("^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?$", RegexOptions.Compiled);

        /// <summary>Si el texto puede usarse como subdominio de una iglesia.</summary>
        public static bool EsValido(string? subdominio) =>
            subdominio is { Length: >= 3 } && Formato.IsMatch(subdominio) && !Reservados.Contains(subdominio);

        /// <summary>
        /// Iglesia del host de esta petición, o null si se entra por un host general
        /// (www, qa, localhost) y la iglesia sigue saliendo de la sesión como siempre.
        /// </summary>
        public static IglesiaDelHost? Obtener(HttpContext http) => http.Items[ClaveItems] as IglesiaDelHost;

        internal static void Fijar(HttpContext http, IglesiaDelHost iglesia) => http.Items[ClaveItems] = iglesia;
    }

    /// <summary>
    /// Averigua la iglesia a partir del subdominio y la deja en la petición.
    /// </summary>
    /// <remarks>
    /// Hosts y resultado:
    ///   nombre.congrega.es / nombre.localhost  -> iglesia con ese subdominio; si no existe, 404.
    ///   www, qa, congrega.es, localhost        -> sin iglesia de host (comportamiento de siempre).
    /// Fuera de producción, ?iglesia=nombre simula el subdominio en un host general
    /// (se recuerda en una cookie; ?iglesia= vacío la borra). Sirve para probar en
    /// qa.congrega.es, que no tiene subdominios propios.
    ///
    /// Las búsquedas se guardan unos minutos en memoria: esto corre en cada petición
    /// y el catálogo de iglesias apenas cambia.
    /// </remarks>
    public sealed class IglesiaPorSubdominioMiddleware
    {
        private static readonly TimeSpan CacheEncontrada = TimeSpan.FromMinutes(5);
        private static readonly TimeSpan CacheNoEncontrada = TimeSpan.FromMinutes(1);

        private readonly RequestDelegate _siguiente;
        private readonly string _dominioBase;
        private readonly bool _permitirSimulacion;

        public IglesiaPorSubdominioMiddleware(RequestDelegate siguiente, IConfiguration config, IWebHostEnvironment entorno)
        {
            _siguiente = siguiente;
            _dominioBase = (config["Subdominios:DominioBase"] ?? "congrega.es").Trim().ToLowerInvariant();
            _permitirSimulacion = !entorno.IsProduction();
        }

        public async Task InvokeAsync(HttpContext http, CN_Plataforma plataforma, IMemoryCache cache)
        {
            var subdominio = SubdominioDelHost(http.Request.Host.Host);

            if (subdominio is null && _permitirSimulacion)
                subdominio = SubdominioSimulado(http);

            if (subdominio is null)
            {
                await _siguiente(http);
                return;
            }

            var iglesia = SubdominioIglesia.EsValido(subdominio)
                ? cache.GetOrCreate("subdominio:" + subdominio, entrada =>
                  {
                      var i = plataforma.ObtenerIglesiaPorSubdominio(subdominio);
                      entrada.AbsoluteExpirationRelativeToNow = i is null ? CacheNoEncontrada : CacheEncontrada;
                      return i is null ? null : new IglesiaDelHost(i.ID, i.nombre_iglesia ?? subdominio, subdominio, i.estado);
                  })
                : null;

            if (iglesia is null)
            {
                // Al volver a ejecutarse para pintar la página 404 no se corta otra vez,
                // o la respuesta saldría vacía.
                if (http.Features.Get<IStatusCodeReExecuteFeature>() is null)
                {
                    http.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
            }
            else
            {
                SubdominioIglesia.Fijar(http, iglesia);
            }

            await _siguiente(http);
        }

        /// <summary>
        /// "vyfillescas" para vyfillescas.congrega.es o vyfillescas.localhost; null para
        /// hosts generales. "" (inválido, acaba en 404) para hosts con más de un nivel.
        /// </summary>
        private string? SubdominioDelHost(string host)
        {
            host = host.ToLowerInvariant();

            string? etiqueta = null;
            if (host.EndsWith("." + _dominioBase, StringComparison.Ordinal))
                etiqueta = host[..^(_dominioBase.Length + 1)];
            else if (host.EndsWith(".localhost", StringComparison.Ordinal))
                etiqueta = host[..^".localhost".Length];

            if (etiqueta is null || SubdominioIglesia.Reservados.Contains(etiqueta)) return null;

            // a.b.congrega.es: el certificado comodín no lo cubre y ninguna iglesia lo tiene
            return etiqueta.Contains('.') ? "" : etiqueta;
        }

        private static string? SubdominioSimulado(HttpContext http)
        {
            if (http.Request.Query.TryGetValue("iglesia", out var valor))
            {
                var pedido = valor.ToString().Trim().ToLowerInvariant();
                if (pedido.Length == 0)
                {
                    http.Response.Cookies.Delete(SubdominioIglesia.CookiePrueba);
                    return null;
                }

                http.Response.Cookies.Append(SubdominioIglesia.CookiePrueba, pedido,
                    new CookieOptions { HttpOnly = true, Secure = http.Request.IsHttps, SameSite = SameSiteMode.Lax });
                return pedido;
            }

            var cookie = http.Request.Cookies[SubdominioIglesia.CookiePrueba];
            return string.IsNullOrWhiteSpace(cookie) ? null : cookie.Trim().ToLowerInvariant();
        }
    }
}
