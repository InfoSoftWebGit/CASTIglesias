using CapaDatos;
using CapaNegocio;
using CASTIglesias.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
//
// AddViewLocalization habilita la inyección de IHtmlLocalizer en las vistas
// (ver Views/_ViewImports.cshtml). AddDataAnnotationsLocalization traduce los
// mensajes de los atributos de validación de las entidades.
builder.Services.AddControllersWithViews()
    .AddViewLocalization()
    .AddDataAnnotationsLocalization();

// Localización: los .resx viven en la carpeta Resources del proyecto web.
// La clase marcadora SharedResource está en la raíz del proyecto a propósito;
// el porqué está documentado en SharedResource.cs.
builder.Services.AddLocalization(options => options.ResourcesPath = "Resources");

// Dependencias de negocio y datos
builder.Services.AddScoped<CD_Usuarios>();
builder.Services.AddScoped<CN_Usuarios>();

// Inscripciones al webinar de presentación (página pública, sin sesión)
builder.Services.AddScoped<CD_Webinar>();
builder.Services.AddScoped<CN_Webinar>();

// Blog público (/blog) y su panel para el administrador de plataforma (/BlogAdmin)
builder.Services.AddScoped<CD_Blog>();
builder.Services.AddScoped<CN_Blog>();
builder.Services.AddSingleton<CASTIglesias.Services.AlmacenImagenesBlog>();

builder.Services.AddScoped<CD_Miembros>();
builder.Services.AddScoped<CN_Miembros>();
builder.Services.AddScoped<CD_Zona>();
builder.Services.AddScoped<CN_Zonas>();

builder.Services.AddScoped<CD_Sedes>();
builder.Services.AddScoped<CN_Sedes>();

builder.Services.AddScoped<CD_Familia>();
builder.Services.AddScoped<CN_Familias>();

builder.Services.AddScoped<CD_Diezmo>();
builder.Services.AddScoped<CN_Diezmo>();

builder.Services.AddScoped<CN_Permisos>();

builder.Services.AddScoped<CD_Concepto>();
builder.Services.AddScoped<CN_Concepto>();

builder.Services.AddScoped<CD_Grupos>();
builder.Services.AddScoped<CN_Grupos>();

builder.Services.AddScoped<CD_Asistencia_Culto>();
builder.Services.AddScoped<CN_Asistencia_culto>();

builder.Services.AddScoped<CD_Provincia>();
builder.Services.AddScoped<CN_Provincia>();

builder.Services.AddScoped<CD_Municipio>();
builder.Services.AddScoped<CN_Municipio>();

builder.Services.AddScoped<CD_Ministerio>();
builder.Services.AddScoped<CN_Ministerio>();

builder.Services.AddScoped<CD_Paises>();
builder.Services.AddScoped<CN_Paises>();

builder.Services.AddScoped<CD_ConfigDiezmo>();
builder.Services.AddScoped<CN_ConfigDiezmo>();

builder.Services.AddScoped<CD_Seguimiento>();
builder.Services.AddScoped<CN_Seguimiento>();
builder.Services.AddScoped<CD_SeguimientoConfig>();
builder.Services.AddScoped<CN_SeguimientoConfig>();

builder.Services.AddScoped<CD_DetalleSeguimiento>();
builder.Services.AddScoped<CN_DetalleSeguimiento>();

// Módulo Redes: redes sociales, logos, flyers y Canva (credenciales en "Canva:*")
builder.Services.AddScoped<CD_Redes>();
builder.Services.AddScoped<CN_Redes>();
builder.Services.AddMemoryCache(); // galería de fondos de Canva (se cachea unos minutos por iglesia)
builder.Services.AddHttpClient<CASTIglesias.Services.CanvaApi>(c => c.Timeout = TimeSpan.FromSeconds(60));

builder.Services.AddScoped<CD_Lideres>();
builder.Services.AddScoped<CN_Lideres>();

builder.Services.AddScoped<CD_Matrimonio>();
builder.Services.AddScoped<CN_Matrimonio>();

builder.Services.AddScoped<CD_ConfigJovenes>();
builder.Services.AddScoped<CN_ConfigJovenes>();
builder.Services.AddScoped<CD_Jovenes>();
builder.Services.AddScoped<CN_Jovenes>();
builder.Services.AddScoped<CD_ZonaDiscipulado>();
builder.Services.AddScoped<CN_ZonaDiscipulado>();

builder.Services.AddScoped<CD_Gasto>();
builder.Services.AddScoped<CN_Gasto>();
builder.Services.AddScoped<CD_CuentasBancarias>();
builder.Services.AddScoped<CN_CuentasBancarias>();

builder.Services.AddScoped<CD_Culto>();
builder.Services.AddScoped<CD_BloqueCulto>();
builder.Services.AddScoped<CN_Culto>();
builder.Services.AddScoped<CD_RequerimientoCulto>();
builder.Services.AddScoped<CN_RequerimientoCulto>();
builder.Services.AddScoped<CD_RolServicio>();
builder.Services.AddScoped<CN_RolServicio>();

builder.Services.AddScoped<CD_Calendario>();
builder.Services.AddScoped<CN_Calendario>();
builder.Services.AddScoped<CD_Sala>();
builder.Services.AddScoped<CN_Sala>();
builder.Services.AddScoped<CD_EventoCalendario>();
builder.Services.AddScoped<CN_EventoCalendario>();

builder.Services.AddScoped<CD_Plataforma>();
builder.Services.AddScoped<CN_Plataforma>();
// Acceso de cada usuario a varias sedes (tabla usuario_sedes)
builder.Services.AddScoped<CD_UsuarioSedes>();
builder.Services.AddScoped<CN_UsuarioSedes>();

// Área financiera
builder.Services.AddScoped<CD_Ejercicios>();
builder.Services.AddScoped<CN_Ejercicios>();
builder.Services.AddScoped<CD_PlanCuentas>();
builder.Services.AddScoped<CN_PlanCuentas>();
builder.Services.AddScoped<CD_Fondos>();
builder.Services.AddScoped<CN_Fondos>();
builder.Services.AddScoped<CD_Tesoreria>();
builder.Services.AddScoped<CN_Tesoreria>();
// Cifrado de los campos sensibles (NIF del donante, IBAN). Va antes que las
// capas que lo usan. AVISO: sin la ruta de claves de DataProtection en disco,
// cada reinicio deja ilegible lo cifrado antes (ver Pendiente-en-Produccion).
builder.Services.AddScoped<CapaEntidad.ICifradoCampos, CASTIglesias.Services.CifradoCampos>();

builder.Services.AddScoped<CD_Terceros>();
builder.Services.AddScoped<CN_Terceros>();
builder.Services.AddScoped<CD_ConceptosFinancieros>();
builder.Services.AddScoped<CN_ConceptosFinancieros>();
builder.Services.AddScoped<CD_Operaciones>();
builder.Services.AddScoped<CN_Operaciones>();
// Motor contable: convierte las operaciones en asientos de partida doble
builder.Services.AddScoped<CD_Asientos>();
builder.Services.AddScoped<CN_Asientos>();
// Informes contables: Mayor, Sumas y saldos, Balance y Cuenta de Resultados
builder.Services.AddScoped<CD_Informes>();
builder.Services.AddScoped<CN_Informes>();
// Puesta en marcha (D5), transferencias entre sedes (D2), presupuestos (D7)
// y certificados de aportaciones (D8)
builder.Services.AddScoped<CN_Apertura>();
builder.Services.AddScoped<CN_Transferencias>();
builder.Services.AddScoped<CD_Presupuestos>();
builder.Services.AddScoped<CN_Presupuestos>();
builder.Services.AddScoped<CD_Certificados>();
builder.Services.AddScoped<CN_Certificados>();
// Reglas de contabilización: la configuración que traduce operación en asiento
builder.Services.AddScoped<CD_ReglasContabilizacion>();
builder.Services.AddScoped<CN_ReglasContabilizacion>();
// Panel financiero: resume lo que ya calculan los informes y la tesorería
builder.Services.AddScoped<CD_Panel>();
builder.Services.AddScoped<CN_Panel>();
// Informes evolutivos de congregantes (historial de estados + motor de resumen)
builder.Services.AddScoped<CD_AnaliticaCongregantes>();
builder.Services.AddScoped<CN_AnaliticaCongregantes>();
builder.Services.AddScoped<CD_AnaliticaAsistencia>();
builder.Services.AddScoped<CN_AnaliticaAsistencia>();
builder.Services.AddScoped<CD_AnaliticaEconomia>();
builder.Services.AddScoped<CN_AnaliticaEconomia>();
builder.Services.AddScoped<CD_AnaliticaGrupos>();
builder.Services.AddScoped<CN_AnaliticaSeguimiento>();
builder.Services.AddScoped<CN_AnaliticaPertenencia>();
builder.Services.AddScoped<CN_AnaliticaJovenes>();
// Panel de salud, objetivos anuales, quién ve los informes e informe mensual
builder.Services.AddScoped<CD_ConfigInformes>();
builder.Services.AddScoped<CN_PanelSalud>();
builder.Services.AddScoped<CASTIglesias.Models.FormateadorAnalitica>();
builder.Services.AddScoped<CASTIglesias.Models.InformeMensualCorreo>();
// Envío automático del informe mensual (solo a iglesias que lo activen)
builder.Services.AddHostedService<CASTIglesias.Models.InformeMensualServicio>();
// Auditoría (solo lectura) y numeración de documentos
builder.Services.AddScoped<CD_Auditoria>();
builder.Services.AddScoped<CN_Auditoria>();
builder.Services.AddScoped<CD_Numeraciones>();
builder.Services.AddScoped<CN_Numeraciones>();
// Plantillas del plan contable: guardar un plan para reutilizarlo (estilo Business Central)
builder.Services.AddScoped<CD_PlantillasPlan>();
builder.Services.AddScoped<CN_PlantillasPlan>();
// Circuito de aprobación de operaciones (opcional: no existe hasta que se crea)
builder.Services.AddScoped<CD_Aprobaciones>();
builder.Services.AddScoped<CN_Aprobaciones>();
// Proyectos y actividades: las dos dimensiones que faltaban
builder.Services.AddScoped<CD_ProyectosActividades>();
builder.Services.AddScoped<CN_ProyectosActividades>();
// Justificantes adjuntos. El almacén es Singleton porque solo resuelve rutas:
// no guarda estado de la petición y leer la configuración una vez basta.
builder.Services.AddScoped<CD_Documentos>();
builder.Services.AddScoped<CN_Documentos>();
builder.Services.AddSingleton<CASTIglesias.Services.AlmacenDocumentos>();
// Anti-duplicado: evita que un doble clic cree dos veces el mismo gasto
builder.Services.AddScoped<CD_Idempotencia>();
// Arqueos de caja: contar el efectivo y justificar la diferencia
builder.Services.AddScoped<CD_Arqueos>();
builder.Services.AddScoped<CN_Arqueos>();
// Facturas pendientes y pagos: gastar y pagar son dos momentos distintos
builder.Services.AddScoped<CD_Pagos>();
builder.Services.AddScoped<CN_Pagos>();
// Compromisos: lo aprobado y aún no gastado deja de estar disponible
builder.Services.AddScoped<CD_Compromisos>();
builder.Services.AddScoped<CN_Compromisos>();
// Conciliación bancaria: importar el extracto (Norma 43 o CSV) y cruzarlo
builder.Services.AddScoped<CD_Conciliacion>();
builder.Services.AddScoped<CN_Conciliacion>();
// Reparto de una operación entre varios fondos o conceptos
builder.Services.AddScoped<CD_RepartoOperacion>();
// Bandeja de salida de eventos, para futuras integraciones
builder.Services.AddScoped<CD_Outbox>();

// Iglesia activa de la petición: AppDbContext la usa para el filtro global por iglesia
// y para rellenar ID_iglesia al guardar. Ver CapaDatos/IContextoIglesia.cs.
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IContextoIglesia, ContextoIglesiaHttp>();

// ✅ Configurar EF Core
//
// La versión va escrita aquí a propósito. Se probó ServerVersion.AutoDetect y se
// descartó el 21/09/2026: abre una conexión a la base de datos al construir el
// DbContext, así que un corte de red deja TODAS las páginas en error 500 en lugar
// de fallar solo las que leen datos. No compensa.
//
// Aviso para quien toque esto: los entornos NO usan el mismo motor. Producción es
// MySQL 8.0.46 y la NAS (desarrollo y QA) es MariaDB 10.3.32. Este valor declara
// una versión de MariaDB como si fuera de MySQL; al ser mayor que 8, Pomelo activa
// las funciones de MySQL 8, que es lo que producción entiende. Funciona en ambos
// sitios, pero si algún día aparece SQL generado que un motor no acepta, es aquí
// donde hay que mirar: lo correcto sería leer la versión de appsettings y declarar
// MariaDbServerVersion o MySqlServerVersion según el entorno.
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseMySql(
        builder.Configuration.GetConnectionString("DefaultConnection"),
        new MySqlServerVersion(new Version(10, 3, 32))
    )
);


// Correo saliente: la cuenta y su contraseña están en la sección "Correo" de
// appsettings (fuera del repositorio), no en el código.
CN_Recursos.ConfigurarCorreo(builder.Configuration.GetSection("Correo").Get<CN_Recursos.ConfiguracionCorreo>());

// Claves con las que ASP.NET cifra la cookie de sesión y los tokens antifalsificación.
// Sin guardarlas en disco, en IIS (App Pool sin perfil de usuario) viven en memoria:
// cada reinicio del App Pool o cada publicación cerraba la sesión de todo el mundo.
// La carpeta se indica en "DataProtection:RutaClaves" (appsettings o variable de
// entorno DataProtection__RutaClaves) y debe ser distinta en producción y en QA.
var proteccionDatos = builder.Services.AddDataProtection()
    .SetApplicationName("Congrega-" + builder.Environment.EnvironmentName);
var rutaClaves = builder.Configuration["DataProtection:RutaClaves"];
if (!string.IsNullOrWhiteSpace(rutaClaves))
{
    proteccionDatos.PersistKeysToFileSystem(new DirectoryInfo(rutaClaves));
    // En Windows las claves se guardan cifradas con DPAPI de la máquina: un fichero
    // copiado a otro servidor no sirve para descifrar las cookies.
    if (OperatingSystem.IsWindows())
        proteccionDatos.ProtectKeysWithDpapi(protectToLocalMachine: true);
}

// Las llamadas AJAX envían el token antifalsificación en esta cabecera (ver _Layout)
builder.Services.AddAntiforgery(options => options.HeaderName = "RequestVerificationToken");

// ✅ Agregar autenticación con cookies
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath  = "/Login";
        options.LogoutPath = "/Login";

        // Una sesión solo vale en el subdominio de su iglesia. Cada subdominio tiene
        // su propia cookie (no se fija Cookie.Domain a propósito), así que esto no
        // debería ocurrir nunca: es una segunda barrera por si algún día se comparte
        // la cookie entre subdominios. El administrador de plataforma se salta la
        // regla porque cambia de iglesia desde /Plataforma (pendiente de ajustar).
        options.Events.OnValidatePrincipal = async contexto =>
        {
            var iglesiaHost = CASTIglesias.Services.SubdominioIglesia.Obtener(contexto.HttpContext);
            var usuario = contexto.Principal;
            if (iglesiaHost == null || usuario == null || SesionClaims.EsAdminPlataforma(usuario)) return;

            if (SesionClaims.ObtenerIdIglesia(usuario) != iglesiaHost.Id)
            {
                contexto.RejectPrincipal();
                await contexto.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        };
    });

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();

// Página "No se ha encontrado" (404). Cuando una petición termina en un código
// de error sin cuerpo, se vuelve a ejecutar contra /estado/{código}. Solo el 404
// tiene página propia (EstadoController); el resto sigue respondiendo vacío
// como hasta ahora. Va antes de UseStaticFiles para cubrir también ficheros que
// no existen.
app.UseStatusCodePagesWithReExecute("/estado/{0}");

app.UseStaticFiles();

// Iglesia del subdominio (vyfillescas.congrega.es). Va después de los ficheros
// estáticos (no les hace falta saber la iglesia) y antes de todo lo demás.
// Un subdominio que no es de ninguna iglesia termina en 404. Detalle en
// Services/IglesiaPorSubdominio.cs.
app.UseMiddleware<CASTIglesias.Services.IglesiaPorSubdominioMiddleware>();

// ── Localización de las peticiones (multi-idioma ES/EN) ────────────────────
//
// Aquí conviven dos culturas que hacen cosas distintas y NO deben igualarse:
//
//   Culture   -> formato de números y fechas al enlazar formularios.
//                Se fuerza a InvariantCulture. Si se dejase variar, en un
//                sistema con cultura es-ES el punto se interpretaría como
//                separador de miles y un diezmo de 10.50 se guardaría como 1050.
//
//   UICulture -> idioma con el que el .resx resuelve los textos.
//                Es la única que cambia entre "es" y "en".
//
// El mecanismo que lo hace posible: "en" no figura en SupportedCultures, así
// que el middleware lo descarta como cultura de formato y cae al valor por
// defecto (invariante), pero sí lo acepta como UICulture porque está en
// SupportedUICultures. Resultado: cambia el idioma sin tocar el formato numérico.
var opcionesLocalizacion = new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(
        culture:   CultureInfo.InvariantCulture,
        uiCulture: new CultureInfo(IdiomasSoportados.PorDefecto)),
    SupportedCultures   = new[] { CultureInfo.InvariantCulture },
    SupportedUICultures = IdiomasSoportados.Culturas
};

// Se retira el proveedor que lee la cabecera Accept-Language del navegador.
//
// Durante la migración solo una parte de las vistas está traducida, así que un
// usuario español con el navegador configurado en inglés vería la aplicación a
// medio traducir sin haber pedido nada. Con este proveedor fuera, el idioma solo
// cambia cuando se elige explícitamente en el selector.
//
// Si en el futuro se quiere autodetección, basta con eliminar este bloque.
var proveedorNavegador = opcionesLocalizacion.RequestCultureProviders
    .OfType<AcceptLanguageHeaderRequestCultureProvider>()
    .FirstOrDefault();

if (proveedorNavegador != null)
{
    opcionesLocalizacion.RequestCultureProviders.Remove(proveedorNavegador);
}

// Quedan activos, por orden de prioridad:
//   1. QueryStringRequestCultureProvider -> ?culture=&ui-culture=, útil para probar.
//   2. CookieRequestCultureProvider      -> la cookie que escribe AccesoController.CambiarIdioma.
app.UseRequestLocalization(opcionesLocalizacion);

app.UseRouting();

// ✅ Muy importante: primero autenticación, después autorización
app.UseAuthentication();

// El administrador de plataforma, en el subdominio de una iglesia, solo trabaja con
// esa iglesia. Hasta que entra en ella desde /Plataforma (con su motivo, que queda
// registrado) sigue en la iglesia interna de soporte, así que cualquier otra página
// lo devuelve a /Plataforma: si no, vería datos de soporte bajo la dirección de otra
// iglesia. En www no aplica: allí elige cualquier iglesia, como siempre.
app.Use(async (http, siguiente) =>
{
    var iglesiaHost = CASTIglesias.Services.SubdominioIglesia.Obtener(http);
    if (iglesiaHost != null
        && http.User.Identity?.IsAuthenticated == true
        && SesionClaims.EsAdminPlataforma(http.User)
        && SesionClaims.ObtenerIdIglesia(http.User) != iglesiaHost.Id)
    {
        var ruta = http.Request.Path;
        bool permitida = ruta.StartsWithSegments("/Plataforma", StringComparison.OrdinalIgnoreCase)
                      || ruta.StartsWithSegments("/Acceso", StringComparison.OrdinalIgnoreCase)
                      || ruta.StartsWithSegments("/Login", StringComparison.OrdinalIgnoreCase)
                      || ruta.StartsWithSegments("/estado", StringComparison.OrdinalIgnoreCase)
                      || ruta.StartsWithSegments("/Home/Error", StringComparison.OrdinalIgnoreCase);
        if (!permitida)
        {
            http.Response.Redirect("/Plataforma");
            return;
        }
    }
    await siguiente(http);
});

app.UseAuthorization();

// Ruta explícita: /Login → Acceso/Login
app.MapControllerRoute(
    name: "login",
    pattern: "Login",
    defaults: new { controller = "Acceso", action = "Login" });

// Ruta por defecto: raíz → Landing/Index
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Landing}/{action=Index}/{id?}");

app.Run();
