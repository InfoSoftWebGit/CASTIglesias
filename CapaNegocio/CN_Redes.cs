using CapaDatos;
using CapaEntidad;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace CapaNegocio
{
    /// <summary>Reglas del módulo Redes (redes sociales, accesos, logos y flyers).</summary>
    public class CN_Redes
    {
        private readonly CD_Redes _datos;

        public CN_Redes(CD_Redes datos) => _datos = datos;

        public CD_Redes Datos => _datos;

        public object Catalogos(int sedeID) => _datos.Catalogos(sedeID);
        public List<object> BuscarMiembros(int sedeID, string term) => _datos.BuscarMiembros(sedeID, term);

        #region Redes

        public List<object> ListarRedes(int sedeID) => _datos.ListarRedes(sedeID);

        public bool GuardarRed(RedSocial obj, int sedeID, out string mensaje)
        {
            if (obj == null) { mensaje = "Los datos son inválidos."; return false; }

            obj.ID_iglesia = 0; // la pone AppDbContext con la de la sesión
            obj.Plataforma = (obj.Plataforma ?? "").Trim().ToLowerInvariant();
            obj.Nombre_cuenta = (obj.Nombre_cuenta ?? "").Trim();
            obj.Url = string.IsNullOrWhiteSpace(obj.Url) ? null : obj.Url.Trim();
            obj.Descripcion = string.IsNullOrWhiteSpace(obj.Descripcion) ? null : obj.Descripcion.Trim();

            if (!RedSocial.Plataformas.Contains(obj.Plataforma)) { mensaje = "Plataforma no válida."; return false; }
            if (obj.Nombre_cuenta.Length == 0 || obj.Nombre_cuenta.Length > 100) { mensaje = "Indica el nombre de la cuenta (máx. 100 caracteres)."; return false; }
            if (obj.Url != null && (obj.Url.Length > 300 || !EsUrlSegura(obj.Url))) { mensaje = "La URL debe empezar por https:// o http://."; return false; }
            if (obj.Descripcion?.Length > 300) { mensaje = "La descripción no puede superar los 300 caracteres."; return false; }

            // Una cuenta es de la iglesia o de UNO de: grupo, ministerio, zona
            obj.ID_grupo = obj.ID_grupo > 0 ? obj.ID_grupo : null;
            obj.ID_ministerio = obj.ID_ministerio > 0 ? obj.ID_ministerio : null;
            obj.ID_zona = obj.ID_zona > 0 ? obj.ID_zona : null;
            int duenos = (obj.ID_grupo != null ? 1 : 0) + (obj.ID_ministerio != null ? 1 : 0) + (obj.ID_zona != null ? 1 : 0);
            if (duenos > 1) { mensaje = "Una cuenta pertenece a la iglesia o a un solo grupo, ministerio o zona."; return false; }

            return _datos.GuardarRed(obj, sedeID, out mensaje);
        }

        public bool EliminarRed(int id, int sedeID, out string mensaje) => _datos.EliminarRed(id, sedeID, out mensaje);

        public bool AgregarAcceso(int idRed, int idMiembro, string rol, int sedeID, out string mensaje)
        {
            rol = (rol ?? "").Trim().ToLowerInvariant();
            if (idRed <= 0 || idMiembro <= 0) { mensaje = "Selecciona una persona."; return false; }
            if (!RedSocialAcceso.Roles.Contains(rol)) { mensaje = "Rol no válido."; return false; }
            return _datos.AgregarAcceso(idRed, idMiembro, rol, sedeID, out mensaje);
        }

        public bool QuitarAcceso(int id, int sedeID, out string mensaje) => _datos.QuitarAcceso(id, sedeID, out mensaje);

        #endregion

        #region Logos

        public const int MaximoBytesImagen = 5 * 1024 * 1024;

        /// <summary>
        /// Comprueba que el fichero es de verdad una imagen PNG, JPG o WEBP mirando sus
        /// primeros bytes (no la extensión ni el tipo que dice el navegador). SVG no se
        /// admite: puede llevar scripts y Canva no lo acepta como asset de autofill.
        /// </summary>
        public static string? TipoImagen(byte[] c)
        {
            if (c.Length > 8 && c[0] == 0x89 && c[1] == 0x50 && c[2] == 0x4E && c[3] == 0x47) return "image/png";
            if (c.Length > 3 && c[0] == 0xFF && c[1] == 0xD8 && c[2] == 0xFF) return "image/jpeg";
            if (c.Length > 12 && c[0] == 'R' && c[1] == 'I' && c[2] == 'F' && c[3] == 'F' &&
                c[8] == 'W' && c[9] == 'E' && c[10] == 'B' && c[11] == 'P') return "image/webp";
            return null;
        }

        public static string Extension(string mime) => mime switch
        {
            "image/png" => ".png",
            "image/jpeg" => ".jpg",
            "image/webp" => ".webp",
            _ => ".bin"
        };

        public List<object> ListarLogos() => _datos.ListarLogos();

        public bool ValidarLogo(string nombre, string? posicion, out string mensaje)
        {
            if (string.IsNullOrWhiteSpace(nombre) || nombre.Trim().Length > 100) { mensaje = "Indica un nombre (máx. 100 caracteres)."; return false; }
            if (!string.IsNullOrEmpty(posicion) && !Flyer.Posiciones.Contains(posicion)) { mensaje = "Posición no válida."; return false; }
            mensaje = "";
            return true;
        }

        #endregion

        #region Flyers

        public List<object> ListarFlyers(int sedeID) => _datos.ListarFlyers(sedeID);

        public int GuardarFlyer(FlyerGuardarDTO dto, int sedeID, int idUsuario, out string mensaje)
        {
            var f = dto?.Flyer;
            if (f == null) { mensaje = "Los datos son inválidos."; return 0; }

            // Campos que solo escribe el servidor: si llegaran del navegador, alguien
            // podría apuntar Imagen_clave_almacen al fichero de otra iglesia y
            // descargarlo con ImagenFlyer.
            f.ID_iglesia = 0; // la pone AppDbContext con la de la sesión
            f.Fondo_clave_almacen = null;
            f.Fondo_canva_asset_id = null;
            f.Fondo_origen = null;
            f.Fondo_credito = null;
            f.Fondo_credito_url = null;
            f.Imagen_clave_almacen = null;
            f.Canva_design_id = null;
            f.Canva_edit_url = null;
            f.Canva_view_url = null;
            f.Error_mensaje = null;
            f.Fecha_generacion = null;

            static string? Limpio(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
            f.Titulo = (f.Titulo ?? "").Trim();
            f.Subtitulo = Limpio(f.Subtitulo);
            f.Tipo_evento = Limpio(f.Tipo_evento);
            f.Campana = Limpio(f.Campana);
            f.Nombre_iglesia = Limpio(f.Nombre_iglesia);
            f.Horario_texto = Limpio(f.Horario_texto);
            f.Lugar = Limpio(f.Lugar);
            f.Predicador = Limpio(f.Predicador);
            f.Frase = Limpio(f.Frase);
            f.Llamada_accion = Limpio(f.Llamada_accion);
            f.Fondo_descripcion = Limpio(f.Fondo_descripcion);
            f.ID_zona = f.ID_zona > 0 ? f.ID_zona : null;
            f.ID_grupo = f.ID_grupo > 0 ? f.ID_grupo : null;
            f.ID_ministerio = f.ID_ministerio > 0 ? f.ID_ministerio : null;
            f.ID_red = f.ID_red > 0 ? f.ID_red : null;
            f.ID_plantilla = f.ID_plantilla > 0 ? f.ID_plantilla : null;

            var largos = new (string? valor, int max, string campo)[]
            {
                (f.Titulo, 120, "El título"), (f.Subtitulo, 150, "El subtítulo"), (f.Tipo_evento, 100, "El tipo de evento"),
                (f.Campana, 120, "La campaña"), (f.Nombre_iglesia, 150, "El nombre de la iglesia"),
                (f.Horario_texto, 100, "El horario"), (f.Lugar, 200, "El lugar"), (f.Predicador, 120, "Quién predica"),
                (f.Frase, 300, "La frase"), (f.Llamada_accion, 100, "La llamada a la acción"),
                (f.Fondo_descripcion, 300, "La descripción del fondo")
            };
            if (f.Titulo.Length == 0) { mensaje = "El título es obligatorio."; return 0; }
            foreach (var (valor, max, campo) in largos)
                if (valor != null && valor.Length > max) { mensaje = $"{campo} no puede superar los {max} caracteres."; return 0; }
            if (f.Fecha_evento == default) { mensaje = "La fecha del evento es obligatoria."; return 0; }
            if (f.Hora_inicio != null && f.Hora_fin != null && f.Hora_fin < f.Hora_inicio) { mensaje = "La hora de fin es anterior a la de inicio."; return 0; }
            if (!Flyer.Formatos.Contains(f.Formato)) { mensaje = "Formato no válido."; return 0; }

            var logos = (dto!.Logos ?? new()).Where(l => l.Value > 0).ToDictionary(l => l.Key, l => l.Value);
            if (logos.Keys.Any(k => !Flyer.Posiciones.Contains(k))) { mensaje = "Posición de logo no válida."; return 0; }

            return _datos.GuardarFlyer(f, logos, sedeID, idUsuario, out mensaje);
        }

        /// <summary>
        /// Valores de texto para la plantilla de Canva. Las claves son los nombres de
        /// campo que deben tener las plantillas (ver Queries/README-Canva.md): así la
        /// misma plantilla sirve para cualquier evento.
        /// </summary>
        public Dictionary<string, string> CamposTexto(Flyer f)
        {
            var es = new CultureInfo("es-ES");
            var (zona, grupo, ministerio) = _datos.NombresOrganizador(f);

            string? Hora(TimeSpan? t) => t?.ToString(@"hh\:mm");
            string? horario = f.Horario_texto
                ?? (f.Hora_inicio != null && f.Hora_fin != null ? $"{Hora(f.Hora_inicio)} - {Hora(f.Hora_fin)} h"
                    : f.Hora_inicio != null ? $"{Hora(f.Hora_inicio)} h" : null);

            string Capital(string s) => s.Length == 0 ? s : char.ToUpper(s[0], es) + s[1..];

            var campos = new Dictionary<string, string?>
            {
                ["titulo"] = f.Titulo,
                ["subtitulo"] = f.Subtitulo,
                ["tipo_evento"] = f.Tipo_evento,
                ["campana"] = f.Campana,
                ["iglesia"] = f.Nombre_iglesia,
                ["fecha"] = Capital(f.Fecha_evento.ToString("dddd d 'de' MMMM", es)),   // Domingo 22 de noviembre
                ["fecha_corta"] = f.Fecha_evento.ToString("dd/MM", es),                  // 22/11
                ["dia"] = f.Fecha_evento.Day.ToString(es),                               // 21
                ["mes"] = Capital(f.Fecha_evento.ToString("MMMM", es)),                  // Noviembre
                ["dia_semana"] = Capital(f.Fecha_evento.ToString("dddd", es)),           // Domingo
                ["hora"] = horario,
                ["lugar"] = f.Lugar,
                ["zona"] = zona,
                ["grupo"] = grupo,
                ["ministerio"] = ministerio,
                ["organiza"] = grupo ?? ministerio ?? zona,
                ["predicador"] = f.Predicador,
                ["frase"] = f.Frase,
                ["llamada"] = f.Llamada_accion
            };
            return campos.Where(c => !string.IsNullOrWhiteSpace(c.Value)).ToDictionary(c => c.Key, c => c.Value!);
        }

        #endregion

        #region Fondo automático

        /// <summary>
        /// Instrucciones para la IA de Canva. Solo lleva el tema del evento (título,
        /// tipo, frase y la descripción que escriba el usuario): nunca nombres de
        /// personas, la dirección ni datos de miembros.
        /// </summary>
        public static string PromptFondo(Flyer f)
        {
            // Ni el título ni la frase van en el prompt: los modelos de imagen tienden a
            // escribir en la imagen cualquier texto que vean (sobre todo entre comillas)
            // y salen letras deformadas. Esos textos ya los pone la plantilla.
            // Tampoco se dice "flyer", "cartel" ni "evento": con esas palabras el modelo
            // diseña un póster con titulares inventados. Se pide solo una fotografía.
            var sb = new StringBuilder();
            sb.Append("A wordless photograph with absolutely no text, no letters and no typography. ");
            sb.Append($"The photo shows: {QuitarComillas(f.Fondo_descripcion) ?? EscenaPorDefecto(f)}.");
            sb.Append(" Style: inspiring, reverent and hopeful, cinematic soft light, rich warm colors, realistic high quality photography, shot on a DSLR camera.");
            // Iglesias evangélicas: nada de imaginería de otras confesiones
            sb.Append(" Evangelical, non-denominational Christian aesthetic: if a cross appears it must be a simple empty cross;" +
                      " no church buildings, no cathedrals, no statues, no saints, no icons, no crucifix, no rosary, no candles on altars.");
            sb.Append(" Composition: keep the center calm, slightly dark and uncluttered, with plenty of empty space.");
            sb.Append(" Strictly no text, no letters, no words, no numbers, no titles, no captions, no signs, no logos," +
                      " no watermarks, no faces looking at the camera. The image must contain zero written characters.");
            return sb.ToString();
        }

        /// <summary>Proporción para la IA de Canva según el formato del flyer.</summary>
        public static string AspectoCanva(string formato) => formato switch
        {
            "post_cuadrado" => "square",
            "story" => "portrait",          // 9:16
            "a4" => "portrait_2_3",
            _ => "portrait_4_5"
        };

        /// <summary>
        /// Quita las comillas de la descripción: lo que va entre comillas el modelo
        /// tiende a escribirlo en la imagen.
        /// </summary>
        private static string? QuitarComillas(string? s) =>
            s == null ? null : new string(s.Where(c => c is not ('"' or '\'' or '“' or '”' or '‘' or '’' or '«' or '»')).ToArray());

        private static string EscenaPorDefecto(Flyer f)
        {
            var t = Normalizar($"{f.Tipo_evento} {f.Titulo} {f.Subtitulo} {f.Campana}");
            if (t.Contains("navidad")) return "warm Christmas lights and a shining star over Bethlehem at night";
            if (t.Contains("pascua") || t.Contains("resurreccion")) return "empty tomb at sunrise with golden light";
            if (t.Contains("bautismo") || t.Contains("bautizo")) return "calm river with sunlight reflecting on the water";
            if (t.Contains("jovenes") || t.Contains("juvenil")) return "young people worshipping with raised hands, stage lights, seen from behind";
            if (t.Contains("oracion") || t.Contains("vigilia")) return "hands joined in prayer with soft light rays";
            return "a peaceful sunrise over hills with light rays breaking through the clouds, a subtle cross silhouette in the distance";
        }

        private static string Normalizar(string s)
        {
            var d = s.ToLowerInvariant().Normalize(NormalizationForm.FormD);
            return new string(d.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        }

        #endregion

        public static bool EsUrlSegura(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp);
    }
}
