using CapaDatos;
using CapaEntidad;
using Microsoft.Extensions.Caching.Memory;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace CASTIglesias.Services
{
    /// <summary>
    /// Cliente de Canva Connect: OAuth (PKCE), plantillas de marca, subida de
    /// imágenes, autofill y exportación a PNG.
    /// </summary>
    /// <remarks>
    /// Configuración (appsettings o variables de entorno, NUNCA en el repositorio):
    ///   "Canva": { "ClientId": "...", "ClientSecret": "...", "RedirectUri": "https://congrega.es/Redes/CanvaCallback" }
    /// La RedirectUri tiene que estar dada de alta igual en el Developer Portal de Canva.
    ///
    /// Requisitos de Canva (nov. 2026): autofill y plantillas de marca necesitan que
    /// la cuenta conectada sea Pro, Teams, Enterprise o Canva for Nonprofits.
    /// Los refresh tokens son de un solo uso: cada renovación devuelve uno nuevo y
    /// hay que guardarlo, o la conexión se pierde.
    ///
    /// Los tokens se guardan cifrados con ICifradoCampos (DataProtection): si se
    /// pierden las claves, basta con volver a conectar Canva.
    /// </remarks>
    public class CanvaApi
    {
        private const string UrlApi = "https://api.canva.com/rest/v1/";
        private const string UrlAutorizar = "https://www.canva.com/api/oauth/authorize";

        // folder:read: galería de fondos (carpeta "Fondos" de la cuenta de la iglesia).
        // Al añadir un scope, las conexiones anteriores no lo tienen: hay que volver a conectar.
        public const string Scopes =
            "profile:read asset:read asset:write brandtemplate:meta:read brandtemplate:content:read " +
            "design:meta:read design:content:read design:content:write folder:read";

        // PNG transparente: rellena las posiciones de logo que el flyer no usa, para que
        // no se quede la imagen de ejemplo de la plantilla. De 600x600 y no de 1x1:
        // Canva no aplicaba una imagen tan pequeña en el marco.
        private static readonly byte[] PngTransparente = CrearPngTransparente(600, 600);

        private static byte[] CrearPngTransparente(int ancho, int alto)
        {
            // Filas RGBA a cero, cada una con su byte de filtro (0)
            var crudo = new byte[alto * (1 + ancho * 4)];
            byte[] comprimido;
            using (var ms = new MemoryStream())
            {
                using (var z = new System.IO.Compression.ZLibStream(ms, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
                    z.Write(crudo);
                comprimido = ms.ToArray();
            }

            using var png = new MemoryStream();
            png.Write(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A });
            var ihdr = new byte[13];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(0), ancho);
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(ihdr.AsSpan(4), alto);
            ihdr[8] = 8; // bits por canal
            ihdr[9] = 6; // RGBA
            EscribirChunk(png, "IHDR", ihdr);
            EscribirChunk(png, "IDAT", comprimido);
            EscribirChunk(png, "IEND", Array.Empty<byte>());
            return png.ToArray();
        }

        private static void EscribirChunk(Stream s, string tipo, byte[] datos)
        {
            var buf = new byte[4];
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(buf, datos.Length);
            s.Write(buf);
            var tipoYDatos = Encoding.ASCII.GetBytes(tipo).Concat(datos).ToArray();
            s.Write(tipoYDatos);
            System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(buf, Crc32(tipoYDatos));
            s.Write(buf);
        }

        /// <summary>CRC-32 (polinomio 0xEDB88320) que exige cada chunk PNG.</summary>
        private static uint Crc32(byte[] datos)
        {
            uint crc = 0xFFFFFFFF;
            foreach (var b in datos)
            {
                crc ^= b;
                for (int k = 0; k < 8; k++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
            return ~crc;
        }

        private readonly HttpClient _http;
        private readonly IConfiguration _config;
        private readonly CD_Redes _datos;
        private readonly ICifradoCampos _cifrado;
        private readonly IMemoryCache _cache;

        public CanvaApi(HttpClient http, IConfiguration config, CD_Redes datos, ICifradoCampos cifrado, IMemoryCache cache)
        {
            _http = http;
            _config = config;
            _datos = datos;
            _cifrado = cifrado;
            _cache = cache;
        }

        private string? ClientId => _config["Canva:ClientId"];
        private string? ClientSecret => _config["Canva:ClientSecret"];
        public string? RedirectUri => _config["Canva:RedirectUri"];

        /// <summary>
        /// Fondos con la IA de Canva (Canva:IAImagenes). Esa API está en preview y
        /// Canva no aprueba en su revisión apps que la usen: en producción va a false
        /// y no se ofrece fondo automático (se elige de la carpeta "Fondos"). Solo QA/desarrollo
        /// hasta que Canva la publique.
        /// </summary>
        public bool IAImagenesActiva => _config.GetValue<bool>("Canva:IAImagenes");

        /// <summary>Hay credenciales de la integración configuradas en el servidor.</summary>
        public bool Configurado =>
            !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret) && !string.IsNullOrWhiteSpace(RedirectUri);

        #region OAuth

        /// <summary>Genera el code_verifier (43-128 caracteres) y su code_challenge S256.</summary>
        public static (string verifier, string challenge) NuevoPkce()
        {
            string verifier = Base64Url(RandomNumberGenerator.GetBytes(64));
            string challenge = Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
            return (verifier, challenge);
        }

        public string UrlAutorizacion(string state, string challenge) =>
            UrlAutorizar +
            "?code_challenge=" + Uri.EscapeDataString(challenge) +
            "&code_challenge_method=s256" +
            "&scope=" + Uri.EscapeDataString(Scopes) +
            "&response_type=code" +
            "&client_id=" + Uri.EscapeDataString(ClientId!) +
            "&state=" + Uri.EscapeDataString(state) +
            "&redirect_uri=" + Uri.EscapeDataString(RedirectUri!);

        /// <summary>Cambia el código de autorización por tokens y guarda la conexión.</summary>
        public async Task ConectarAsync(string code, string verifier, string modo, int idUsuario)
        {
            var tokens = await PedirTokenAsync(new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["code_verifier"] = verifier,
                ["redirect_uri"] = RedirectUri!
            });

            var conexion = _datos.ObtenerConexion() ?? new CanvaConexion();
            conexion.Modo = modo == "congrega" ? "congrega" : "propia";
            conexion.Conectado_por = idUsuario;
            conexion.Fecha_conexion = DateTime.Now;
            AplicarTokens(conexion, tokens);

            // Quién es (para enseñarlo en pantalla). Si falla no se pierde la conexión.
            try
            {
                var perfil = await GetAsync("users/me/profile", tokens.access);
                conexion.Nombre_cuenta = perfil?["profile"]?["display_name"]?.GetValue<string>();
                var yo = await GetAsync("users/me", tokens.access);
                conexion.Canva_user_id = yo?["team_user"]?["user_id"]?.GetValue<string>();
            }
            catch { /* opcional */ }

            _datos.GuardarConexion(conexion);
        }

        private void AplicarTokens(CanvaConexion c, (string access, string refresh, int expiresIn) t)
        {
            c.Access_token = _cifrado.Cifrar(t.access);
            c.Refresh_token = _cifrado.Cifrar(t.refresh);
            // Margen de un minuto para no usar un token a punto de caducar
            c.Expira = DateTime.UtcNow.AddSeconds(Math.Max(60, t.expiresIn - 60));
        }

        private async Task<(string access, string refresh, int expiresIn)> PedirTokenAsync(Dictionary<string, string> form)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, UrlApi + "oauth/token")
            {
                Content = new FormUrlEncodedContent(form)
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Basic",
                Convert.ToBase64String(Encoding.UTF8.GetBytes($"{ClientId}:{ClientSecret}")));

            using var resp = await _http.SendAsync(req);
            var json = await LeerJsonAsync(resp, "obtener el token de Canva");
            return (json["access_token"]!.GetValue<string>(),
                    json["refresh_token"]?.GetValue<string>() ?? "",
                    json["expires_in"]?.GetValue<int>() ?? 3600);
        }

        /// <summary>Token válido de la iglesia, renovándolo si ha caducado.</summary>
        private async Task<string> TokenAsync()
        {
            var c = _datos.ObtenerConexion()
                ?? throw new CanvaException("La iglesia no tiene Canva conectado. Conéctalo en la pestaña Canva.");

            if (c.Expira > DateTime.UtcNow && c.Access_token != null)
            {
                var actual = _cifrado.Descifrar(c.Access_token);
                if (!string.IsNullOrEmpty(actual)) return actual;
            }

            var refresh = _cifrado.Descifrar(c.Refresh_token);
            if (string.IsNullOrEmpty(refresh))
                throw new CanvaException("La conexión con Canva ha caducado. Vuelve a conectarla.");

            var tokens = await PedirTokenAsync(new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refresh
            });
            // El refresh token es de un solo uso: hay que guardar el nuevo ya
            AplicarTokens(c, tokens);
            _datos.GuardarConexion(c);
            return tokens.access;
        }

        #endregion

        #region Plantillas

        /// <summary>Trae de Canva las plantillas de marca con campos y su dataset.</summary>
        public async Task<List<CanvaPlantilla>> LeerPlantillasAsync()
        {
            var token = await TokenAsync();
            var resultado = new List<CanvaPlantilla>();
            string? continuation = null;

            do
            {
                var url = "brand-templates?dataset=non_empty&limit=100" +
                          (continuation != null ? "&continuation=" + Uri.EscapeDataString(continuation) : "");
                var pagina = await GetAsync(url, token);
                foreach (var item in pagina?["items"]?.AsArray() ?? new JsonArray())
                {
                    var id = item!["id"]!.GetValue<string>();
                    var dataset = await GetAsync($"brand-templates/{Uri.EscapeDataString(id)}/dataset", token);
                    var campos = new Dictionary<string, string>();
                    foreach (var (nombre, def) in dataset?["dataset"]?.AsObject() ?? new JsonObject())
                        campos[nombre] = def?["type"]?.GetValue<string>() ?? "";

                    resultado.Add(new CanvaPlantilla
                    {
                        Brand_template_id = id,
                        Nombre = item["title"]?.GetValue<string>() ?? id,
                        Campos = JsonSerializer.Serialize(campos),
                        Miniatura_url = item["thumbnail"]?["url"]?.GetValue<string>()
                    });
                }
                continuation = pagina?["continuation"]?.GetValue<string>();
            } while (continuation != null);

            return resultado;
        }

        #endregion

        #region Galería de fondos

        /// <summary>
        /// Elemento de la carpeta de fondos de la iglesia en Canva: una imagen (Id es su
        /// asset) o un diseño (Id es el diseño; se exporta a imagen al elegirlo).
        /// </summary>
        public sealed record FondoCanva(string Id, bool EsDiseno, string Nombre, string Etiquetas, string? Miniatura);

        /// <summary>
        /// Nombre que debe tener la carpeta de Canva (en "Proyectos") con las imágenes de
        /// fondo. Se busca sin distinguir mayúsculas ni tildes, y vale cualquier carpeta
        /// cuyo nombre empiece por "Fondos" ("Fondos", "Fondos Congrega"...).
        /// </summary>
        public const string CarpetaFondos = "Fondos";

        /// <summary>
        /// Imágenes de la carpeta "Fondos" de la cuenta de Canva de la iglesia. Las elige
        /// la propia iglesia en Canva (fotos de la biblioteca de Canva o suyas), así que no
        /// se cuela nada que no quieran. La API de Canva no permite buscar en su biblioteca
        /// de fotos: por eso se trabaja con una carpeta.
        /// </summary>
        /// <remarks>
        /// Se cachea 5 minutos por iglesia: las miniaturas de Canva caducan a los 15.
        /// </remarks>
        public async Task<List<FondoCanva>> ListarFondosAsync()
        {
            var conexion = _datos.ObtenerConexion()
                ?? throw new CanvaException("La iglesia no tiene Canva conectado. Conéctalo en la pestaña Canva.");
            string claveCache = $"canva-fondos|{conexion.ID_iglesia}|{conexion.Fecha_conexion:O}";
            if (_cache.TryGetValue(claveCache, out List<FondoCanva>? enCache) && enCache != null) return enCache;

            var token = await TokenAsync();

            // 1. La carpeta "Fondos" en la raíz de Proyectos
            string? idCarpeta = null;
            string? continuation = null;
            do
            {
                var pagina = await GetAsync("folders/root/items?item_types=folder&limit=100" +
                    (continuation != null ? "&continuation=" + Uri.EscapeDataString(continuation) : ""), token);
                idCarpeta = (pagina?["items"]?.AsArray() ?? new JsonArray())
                    .Select(i => i?["folder"])
                    .Where(c => SinTildes(c?["name"]?.GetValue<string>() ?? "").StartsWith(SinTildes(CarpetaFondos)))
                    .Select(c => c!["id"]!.GetValue<string>())
                    .FirstOrDefault();
                continuation = pagina?["continuation"]?.GetValue<string>();
            } while (idCarpeta == null && continuation != null);

            if (idCarpeta == null)
                throw new CanvaException($"No hay ninguna carpeta \"{CarpetaFondos}\" en Proyectos de la cuenta de Canva de la iglesia. " +
                                         "Créala y guarda en ella las imágenes que quieras usar de fondo.");

            // 2. Sus imágenes y diseños (máx. 300, para no recorrer carpetas enormes).
            //    Sin item_types: por defecto Canva devuelve diseños, carpetas e imágenes.
            //    Los diseños son lo normal: la iglesia hace un diseño con una foto de la
            //    biblioteca de Canva y lo guarda en la carpeta.
            var fondos = new List<FondoCanva>();
            continuation = null;
            do
            {
                var pagina = await GetAsync($"folders/{Uri.EscapeDataString(idCarpeta)}/items?limit=100" +
                    (continuation != null ? "&continuation=" + Uri.EscapeDataString(continuation) : ""), token);
                foreach (var item in pagina?["items"]?.AsArray() ?? new JsonArray())
                {
                    if (item?["image"] is JsonNode img && img["id"]?.GetValue<string>() is string idImg)
                        fondos.Add(new FondoCanva(
                            idImg, false,
                            img["name"]?.GetValue<string>() ?? "",
                            string.Join(' ', (img["tags"]?.AsArray() ?? new JsonArray()).Select(t => t?.GetValue<string>())),
                            img["thumbnail"]?["url"]?.GetValue<string>()));
                    else if (item?["design"] is JsonNode dis && dis["id"]?.GetValue<string>() is string idDis)
                        fondos.Add(new FondoCanva(
                            idDis, true,
                            dis["title"]?.GetValue<string>() ?? "",
                            "",
                            dis["thumbnail"]?["url"]?.GetValue<string>()));
                }
                continuation = pagina?["continuation"]?.GetValue<string>();
            } while (continuation != null && fondos.Count < 300);

            _cache.Set(claveCache, fondos, TimeSpan.FromMinutes(5));
            return fondos;
        }

        /// <summary>
        /// Exporta la primera página de un diseño de la carpeta de fondos a PNG, para
        /// usarlo como imagen de fondo del flyer (la API no deja usar un diseño
        /// directamente en un campo de imagen).
        /// </summary>
        public async Task<byte[]> ExportarDisenoAsync(string designId)
        {
            var token = await TokenAsync();
            return await ExportarPngAsync(token, designId);
        }

        /// <summary>Minúsculas y sin tildes, para comparar nombres de carpeta y búsquedas.</summary>
        public static string SinTildes(string s)
        {
            var d = s.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
            return new string(d.Where(c => System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c)
                                           != System.Globalization.UnicodeCategory.NonSpacingMark).ToArray());
        }

        #endregion

        #region Generar flyer

        public sealed record DisenoGenerado(string DesignId, string? EditUrl, string? ViewUrl, byte[]? Png);

        /// <param name="textos">campo → texto (ver CN_Redes.CamposTexto).</param>
        /// <param name="imagenes">campo → (clave de caché, bytes, nombre, asset ya subido o null, callback para guardar el asset).</param>
        public async Task<DisenoGenerado> GenerarAsync(
            CanvaPlantilla plantilla,
            string titulo,
            Dictionary<string, string> textos,
            Dictionary<string, ImagenParaCanva> imagenes)
        {
            var token = await TokenAsync();
            var campos = JsonSerializer.Deserialize<Dictionary<string, string>>(plantilla.Campos ?? "{}") ?? new();

            var data = new JsonObject();
            string? assetTransparente = null;

            // En Canva el campo puede llamarse "TITULO" o " Logo_Sup_Izq": se busca
            // sin distinguir mayúsculas ni espacios, y se envía con el nombre original.
            textos = new Dictionary<string, string>(textos, StringComparer.OrdinalIgnoreCase);
            imagenes = new Dictionary<string, ImagenParaCanva>(imagenes, StringComparer.OrdinalIgnoreCase);

            foreach (var (campo, tipo) in campos)
            {
                var clave = campo.Trim();
                if (tipo == "text")
                {
                    // Campo de la plantilla sin dato en el flyer: se vacía con un espacio
                    // para que no salga el texto de ejemplo de la plantilla.
                    var texto = textos.TryGetValue(clave, out var t) ? t : " ";
                    data[campo] = new JsonObject { ["type"] = "text", ["text"] = texto };
                }
                else if (tipo == "image")
                {
                    string? assetId;
                    if (imagenes.TryGetValue(clave, out var img))
                    {
                        assetId = img.AssetId;
                        if (string.IsNullOrEmpty(assetId))
                        {
                            assetId = await SubirAssetAsync(token, img.Contenido, img.Nombre);
                            img.GuardarAsset?.Invoke(assetId);
                        }
                    }
                    else if (clave.StartsWith("logo_", StringComparison.OrdinalIgnoreCase))
                    {
                        // Posición de logo que este flyer no usa: transparente
                        assetId = assetTransparente ??= await SubirAssetAsync(token, PngTransparente, "vacio");
                    }
                    else continue; // p. ej. "fondo" sin foto: se deja la de la plantilla

                    data[campo] = new JsonObject { ["type"] = "image", ["asset_id"] = assetId };
                }
            }

            var cuerpo = new JsonObject
            {
                ["brand_template_id"] = plantilla.Brand_template_id,
                ["title"] = titulo.Length > 255 ? titulo[..255] : titulo,
                ["data"] = data
            };
            var job = await PostJsonAsync("autofills", token, cuerpo);
            var resultado = await EsperarJobAsync($"autofills/{job["job"]!["id"]!.GetValue<string>()}", token, "generar el diseño");

            var diseno = resultado["result"]?["design"] ?? throw new CanvaException("Canva no devolvió el diseño.");
            string designId = diseno["id"]!.GetValue<string>();

            // La exportación a PNG es opcional: si falla, el diseño ya existe y se puede abrir en Canva
            byte[]? png = null;
            try { png = await ExportarPngAsync(token, designId); } catch { }

            return new DisenoGenerado(designId,
                diseno["urls"]?["edit_url"]?.GetValue<string>(),
                diseno["urls"]?["view_url"]?.GetValue<string>(),
                png);
        }

        public sealed class ImagenParaCanva
        {
            public byte[] Contenido { get; init; } = Array.Empty<byte>();
            public string Nombre { get; init; } = "imagen";
            public string? AssetId { get; init; }
            public Action<string>? GuardarAsset { get; init; }
        }

        /// <summary>
        /// Genera una imagen con la IA de Canva y la deja como asset en la cuenta.
        /// Gasta créditos de IA de la cuenta conectada.
        /// </summary>
        /// <remarks>
        /// API en preview (nov. 2026): Canva no aprueba apps públicas que la usen,
        /// así que con cuentas ajenas al equipo de Congrega fallará (403) y el
        /// llamador debe tener alternativa. Puede cambiar sin aviso.
        /// </remarks>
        public async Task<(string assetId, byte[] contenido)> GenerarImagenAsync(string prompt, string aspecto, string nombre)
        {
            var token = await TokenAsync();
            nombre = nombre.Length > 100 ? nombre[..100] : nombre;
            var cuerpo = new JsonObject
            {
                ["prompt"] = prompt.Length > 2000 ? prompt[..2000] : prompt,
                ["aspect_ratio"] = aspecto,
                ["idempotency_key"] = Guid.NewGuid().ToString(),
                ["asset_upload"] = new JsonObject { ["type"] = "upload", ["asset_name"] = nombre }
            };
            var r = await PostJsonAsync("image-generations", token, cuerpo);
            var job = r["job"] ?? throw new CanvaException("Respuesta inesperada de Canva al generar la imagen.");
            if (job["status"]?.GetValue<string>() != "success")
                job = await EsperarJobAsync($"image-generations/{job["id"]!.GetValue<string>()}", token, "generar la imagen de fondo");

            var imagen = job["result"]?["image"] ?? throw new CanvaException("Canva no devolvió la imagen generada.");
            var assetId = imagen["asset"]?["id"]?.GetValue<string>() ?? throw new CanvaException("Canva no guardó la imagen generada.");
            var url = imagen["url"]?.GetValue<string>() ?? throw new CanvaException("Canva no devolvió la imagen generada.");
            // URL firmada (24 h): se guarda una copia para reutilizarla al regenerar
            return (assetId, await _http.GetByteArrayAsync(url));
        }

        private async Task<string> SubirAssetAsync(string token, byte[] contenido, string nombre)
        {
            nombre = nombre.Length > 50 ? nombre[..50] : nombre;
            using var req = new HttpRequestMessage(HttpMethod.Post, UrlApi + "asset-uploads")
            {
                Content = new ByteArrayContent(contenido)
            };
            req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            req.Headers.Add("Asset-Upload-Metadata",
                JsonSerializer.Serialize(new { name_base64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(nombre)) }));

            using var resp = await _http.SendAsync(req);
            var job = await LeerJsonAsync(resp, "subir la imagen a Canva");
            var fin = await EsperarJobAsync($"asset-uploads/{job["job"]!["id"]!.GetValue<string>()}", token, "subir la imagen a Canva");
            return fin["asset"]?["id"]?.GetValue<string>() ?? throw new CanvaException("Canva no devolvió la imagen subida.");
        }

        private async Task<byte[]> ExportarPngAsync(string token, string designId)
        {
            var job = await PostJsonAsync("exports", token, new JsonObject
            {
                ["design_id"] = designId,
                ["format"] = new JsonObject { ["type"] = "png", ["pages"] = new JsonArray(1) }
            });
            var fin = await EsperarJobAsync($"exports/{job["job"]!["id"]!.GetValue<string>()}", token, "exportar el diseño");
            var url = fin["urls"]?.AsArray().FirstOrDefault()?.GetValue<string>()
                      ?? throw new CanvaException("Canva no devolvió la imagen exportada.");
            // URL firmada de Canva, sin cabecera de autorización
            return await _http.GetByteArrayAsync(url);
        }

        #endregion

        #region HTTP

        /// <summary>Espera a que termine un trabajo asíncrono de Canva (máx. ~75 s).</summary>
        private async Task<JsonNode> EsperarJobAsync(string ruta, string token, string accion)
        {
            for (int intento = 0; intento < 40; intento++)
            {
                var r = await GetAsync(ruta, token);
                var job = r?["job"] ?? throw new CanvaException($"Respuesta inesperada de Canva al {accion}.");
                var estado = job["status"]?.GetValue<string>();
                if (estado == "success") return job;
                if (estado == "failed")
                    throw new CanvaException($"Canva no pudo {accion}: {job["error"]?["message"]?.GetValue<string>() ?? job["error"]?["code"]?.GetValue<string>()}");
                await Task.Delay(intento < 5 ? 1000 : 2000);
            }
            throw new CanvaException($"Canva está tardando demasiado en {accion}. Inténtalo de nuevo en unos minutos.");
        }

        private async Task<JsonNode?> GetAsync(string ruta, string token)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, UrlApi + ruta);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var resp = await _http.SendAsync(req);
            return await LeerJsonAsync(resp, "consultar Canva");
        }

        private async Task<JsonNode> PostJsonAsync(string ruta, string token, JsonObject cuerpo)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, UrlApi + ruta)
            {
                Content = new StringContent(cuerpo.ToJsonString(), Encoding.UTF8, "application/json")
            };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var resp = await _http.SendAsync(req);
            return await LeerJsonAsync(resp, "llamar a Canva");
        }

        private static async Task<JsonNode> LeerJsonAsync(HttpResponseMessage resp, string accion)
        {
            var texto = await resp.Content.ReadAsStringAsync();
            if (!resp.IsSuccessStatusCode)
            {
                string? detalle = null, codigo = null;
                try
                {
                    var error = JsonNode.Parse(texto);
                    detalle = error?["message"]?.GetValue<string>();
                    codigo = error?["code"]?.GetValue<string>();
                }
                catch { }
                throw new CanvaException((int)resp.StatusCode switch
                {
                    401 => "Canva ha rechazado la conexión. Vuelve a conectar la cuenta.",
                    // Conexión hecha antes de añadir un scope nuevo (p. ej. folder:read)
                    403 when codigo == "missing_scope" =>
                        "La conexión con Canva necesita permisos nuevos. Pulsa \"Conectar\" en la pestaña Canva para renovarla.",
                    403 => $"La cuenta de Canva no tiene permiso para {accion}. Autofill y plantillas de marca necesitan Canva Pro, Teams, Enterprise o Nonprofits. {detalle}",
                    429 => "Demasiadas peticiones a Canva. Espera un minuto y vuelve a intentarlo.",
                    _ => $"Error al {accion} ({(int)resp.StatusCode}). {detalle}"
                });
            }
            return JsonNode.Parse(texto) ?? new JsonObject();
        }

        private static string Base64Url(byte[] datos) =>
            Convert.ToBase64String(datos).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        #endregion
    }

    /// <summary>Error de Canva con un mensaje que se puede enseñar al usuario.</summary>
    public class CanvaException : Exception
    {
        public CanvaException(string mensaje) : base(mensaje) { }
    }
}
