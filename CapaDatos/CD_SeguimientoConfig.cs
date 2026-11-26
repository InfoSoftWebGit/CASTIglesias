using CapaEntidad;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;

namespace CapaDatos
{
    /// <summary>
    /// Configuración de seguimiento por líder: de qué zonas puede hacer seguimiento y
    /// qué personas concretas tiene asignadas. También calcula el alcance del usuario
    /// de la sesión en las pantallas de Seguimiento y Detalle de seguimiento.
    /// </summary>
    public class CD_SeguimientoConfig
    {
        private readonly AppDbContext _context;

        public CD_SeguimientoConfig(AppDbContext context) => _context = context;

        #region Alcance del usuario de la sesión

        /// <summary>
        /// Miembro (líder) vinculado a un usuario.
        /// </summary>
        /// <remarks>
        /// Primero usuarios.ID_Miembro (lo fija el pastor desde Configuración →
        /// Seguimientos). Si no está, se busca un LÍDER con el mismo correo, porque los
        /// usuarios se crean a partir de un miembro y heredan su correo. Si el correo
        /// coincide con varios líderes no se elige ninguno: ante la duda, sin acceso.
        /// </remarks>
        public int? ObtenerMiembroDeUsuario(int idUsuario)
        {
            var usuario = _context.Usuarios.AsNoTracking()
                .Where(u => u.ID_usuario == idUsuario)
                .Select(u => new { u.ID_Miembro, u.correo_electronico })
                .FirstOrDefault();
            if (usuario == null) return null;

            if (usuario.ID_Miembro is int idMiembro && idMiembro > 0 &&
                _context.Miembros.Any(m => m.id_miembro == idMiembro))
                return idMiembro;

            var correo = usuario.correo_electronico?.Trim().ToLower();
            if (string.IsNullOrEmpty(correo)) return null;

            var candidatos = (from l in _context.Lideres
                              join m in _context.Miembros on l.ID_miembro equals m.id_miembro
                              where m.correo_electronico != null && m.correo_electronico.Trim().ToLower() == correo
                              select l.ID_miembro)
                             .Distinct()
                             .Take(2)
                             .ToList();

            return candidatos.Count == 1 ? candidatos[0] : null;
        }

        /// <summary>Alcance de un usuario sin acceso total (pastores y admins no pasan por aquí).</summary>
        public AlcanceSeguimiento ObtenerAlcanceLimitado(int idUsuario)
        {
            var idLider = ObtenerMiembroDeUsuario(idUsuario);
            if (idLider == null) return new AlcanceSeguimiento();
            return AlcanceDeLider(idLider.Value);
        }

        /// <summary>
        /// Alcance de un líder a partir de su ficha de miembro: personas a cargo (ficha),
        /// de sus grupos y ministerios activos, asignadas en Ajustes y zonas que supervisa.
        /// </summary>
        /// <remarks>
        /// Es la única definición de "a quién atiende un líder": la usan el seguimiento
        /// (vía ObtenerAlcanceLimitado) y el informe de encargados, para que cuenten lo mismo.
        /// </remarks>
        public AlcanceSeguimiento AlcanceDeLider(int idMiembroLider) =>
            AlcancesDeLideres(new[] { idMiembroLider })[idMiembroLider];

        /// <summary>
        /// Alcance de varios líderes a la vez, con un número fijo de consultas (5) sea
        /// cual sea el número de líderes. El informe de encargados lo pide para todos:
        /// hacerlo líder a líder eran ~8 consultas por líder y tardaba ~10 s.
        /// </summary>
        /// <returns>Un alcance por cada id pedido (vacío si no es líder).</returns>
        public Dictionary<int, AlcanceSeguimiento> AlcancesDeLideres(IEnumerable<int> idsMiembroLider) =>
            CalcularAlcances(idsMiembroLider, null);

        /// <summary>
        /// Las mismas personas que el alcance de cada líder (ver AlcancesDeLideres),
        /// pero diciendo en qué ÁREA las lleva, para el informe de encargados:
        /// - a cargo por ficha: la zona de esa fila de líder (o la de su grupo);
        /// - de un grupo que lidera: la zona del grupo;
        /// - de un ministerio que lidera: "Ministerio X";
        /// - asignada en Ajustes: la zona elegida al asignarla.
        /// Una persona puede salir en dos áreas del mismo líder.
        /// </summary>
        public Dictionary<int, List<(int miembro, string area)>> PersonasPorAreaDeLideres(IEnumerable<int> idsMiembroLider)
        {
            var areas = new Dictionary<int, List<(int miembro, string area)>>();
            CalcularAlcances(idsMiembroLider, areas);
            return areas;
        }

        public const string AreaSinZona = "Sin zona";

        /// <param name="areas">Si no es null, se rellena con el área de cada persona.</param>
        private Dictionary<int, AlcanceSeguimiento> CalcularAlcances(
            IEnumerable<int> idsMiembroLider, Dictionary<int, List<(int miembro, string area)>>? areas)
        {
            var ids = idsMiembroLider.Distinct().ToList();

            // 1. Sus filas de lideres. Solo los líderes hacen seguimiento: si dejó de
            //    serlo, la configuración que quedara guardada deja de valer.
            var filas = _context.Lideres.AsNoTracking()
                .Where(l => ids.Contains(l.ID_miembro))
                .Select(l => new { l.ID, l.ID_miembro, l.ID_zona, l.ID_grupo, l.ID_ministerio })
                .ToList();
            var ambitosPorLider = AmbitosDeFilas(filas.Select(l => new FilaLider(l.ID_miembro, l.ID_zona, l.ID_grupo, l.ID_ministerio)));

            // 2. Lo que ha decidido el pastor para cada uno (sin fila = valor por defecto)
            var decisionesPorLider = _context.SeguimientoAmbitosLider.AsNoTracking()
                .Where(a => ids.Contains(a.ID_miembro_lider))
                .ToList()
                .GroupBy(a => a.ID_miembro_lider)
                .ToDictionary(g => g.Key, g => g.GroupBy(a => new Ambito(a.Tipo, a.ID_ambito))
                                               .ToDictionary(x => x.Key, x => x.First().Activo));

            // Solo ámbitos que lidera hoy y que están activos
            var activosPorLider = ambitosPorLider.ToDictionary(
                kv => kv.Key,
                kv => kv.Value.Where(a => EstaActivo(a, decisionesPorLider.GetValueOrDefault(kv.Key) ?? new())).ToHashSet());

            // 3. Asignados en Ajustes → Seguimientos
            var asignacionesPorLider = _context.SeguimientoAsignaciones.AsNoTracking()
                .Where(a => ids.Contains(a.ID_miembro_lider))
                .Select(a => new { a.ID_miembro_lider, a.ID_miembro, a.ID_zona })
                .ToList()
                .GroupBy(a => a.ID_miembro_lider)
                .ToDictionary(g => g.Key, g => g.ToList());
            var asignadosPorLider = asignacionesPorLider.ToDictionary(
                kv => kv.Key, kv => kv.Value.Select(a => a.ID_miembro).Distinct().ToList());

            // 4. Personas a cargo por ficha: miembros.id_responsable apunta a una FILA
            //    de lideres (un mismo miembro puede ser líder en varias filas)
            var idsFilas = filas.Select(f => f.ID).ToList();
            var filaPorId = filas.ToDictionary(f => f.ID);
            var aCargoPorFicha = _context.Miembros.AsNoTracking()
                .Where(m => m.id_responsable != null && idsFilas.Contains(m.id_responsable.Value))
                .Select(m => new { m.id_miembro, responsable = m.id_responsable!.Value })
                .ToList();
            var aCargoPorLider = aCargoPorFicha
                .GroupBy(m => filaPorId[m.responsable].ID_miembro)
                .ToDictionary(g => g.Key, g => g.Select(m => m.id_miembro).ToList());

            // 5. Miembros de todos los grupos y ministerios activos, de una vez
            var gruposTodos = activosPorLider.Values.SelectMany(a => IdsDeTipo(a, AmbitoSeguimiento.Grupo)).Distinct().ToList();
            var ministeriosTodos = activosPorLider.Values.SelectMany(a => IdsDeTipo(a, AmbitoSeguimiento.Ministerio)).Distinct().ToList();
            var pertenencias = gruposTodos.Count == 0 && ministeriosTodos.Count == 0
                ? new List<(int miembro, int grupo, int ministerio)>()
                : _context.Miembros_Zona_Grupo_Ministerio.AsNoTracking()
                    .Where(x => (x.ID_grupo > 0 && gruposTodos.Contains(x.ID_grupo)) ||
                                (x.ID_ministerio > 0 && ministeriosTodos.Contains(x.ID_ministerio)))
                    .Select(x => new { x.ID_miembro, x.ID_grupo, x.ID_ministerio })
                    .ToList()
                    .Select(x => (miembro: x.ID_miembro, grupo: x.ID_grupo, ministerio: x.ID_ministerio))
                    .ToList();

            var resultado = new Dictionary<int, AlcanceSeguimiento>();
            foreach (var id in ids)
            {
                if (!activosPorLider.TryGetValue(id, out var activos))
                {
                    resultado[id] = new AlcanceSeguimiento { IdMiembroLider = id };
                    continue;
                }
                var grupos = IdsDeTipo(activos, AmbitoSeguimiento.Grupo);
                var ministerios = IdsDeTipo(activos, AmbitoSeguimiento.Ministerio);

                // A cargo por ficha + personas de sus grupos y ministerios (sin él mismo)
                var aCargo = aCargoPorLider.GetValueOrDefault(id) ?? new List<int>();
                aCargo.AddRange(pertenencias
                    .Where(p => p.miembro != id &&
                                ((p.grupo > 0 && grupos.Contains(p.grupo)) || (p.ministerio > 0 && ministerios.Contains(p.ministerio))))
                    .Select(p => p.miembro));

                resultado[id] = new AlcanceSeguimiento
                {
                    IdMiembroLider = id,
                    Zonas = IdsDeTipo(activos, AmbitoSeguimiento.Zona),
                    Grupos = grupos,
                    Ministerios = ministerios,
                    MiembrosAsignados = asignadosPorLider.GetValueOrDefault(id) ?? new List<int>(),
                    MiembrosACargo = aCargo.Distinct().ToList()
                };
            }

            if (areas != null)
            {
                // Nombres para las áreas (3 consultas pequeñas, solo para el informe)
                var zonas = _context.Zona.AsNoTracking().ToDictionary(z => z.ID_zona, z => z.nombre_zona ?? "");
                var grupos = _context.Grupos.AsNoTracking()
                    .Select(g => new { g.ID_grupo, g.ID_zona, g.Descripcion }).ToList()
                    .ToDictionary(g => g.ID_grupo);
                var ministerios = _context.Ministerios.AsNoTracking().ToDictionary(m => m.ID, m => m.Descripcion ?? "");

                string Zona(int idZona) => idZona > 0 && zonas.TryGetValue(idZona, out var n) && n.Length > 0 ? n : AreaSinZona;
                string ZonaDeGrupo(int idGrupo) =>
                    grupos.TryGetValue(idGrupo, out var g)
                        ? (g.ID_zona > 0 ? Zona(g.ID_zona) : (g.Descripcion ?? AreaSinZona))
                        : AreaSinZona;

                foreach (var id in ids)
                {
                    var lista = new List<(int miembro, string area)>();
                    var alcance = resultado[id];

                    // A cargo por ficha: la zona de la fila de líder que figura en la ficha
                    foreach (var m in aCargoPorFicha.Where(m => filaPorId[m.responsable].ID_miembro == id))
                    {
                        var fila = filaPorId[m.responsable];
                        lista.Add((m.id_miembro, fila.ID_zona > 0 ? Zona(fila.ID_zona)
                                               : fila.ID_grupo > 0 ? ZonaDeGrupo(fila.ID_grupo) : AreaSinZona));
                    }

                    // De sus grupos y ministerios activos
                    foreach (var p in pertenencias.Where(p => p.miembro != id))
                    {
                        if (p.grupo > 0 && alcance.Grupos.Contains(p.grupo))
                            lista.Add((p.miembro, ZonaDeGrupo(p.grupo)));
                        if (p.ministerio > 0 && alcance.Ministerios.Contains(p.ministerio))
                            lista.Add((p.miembro, "Ministerio " + ministerios.GetValueOrDefault(p.ministerio)));
                    }

                    // Asignadas en Ajustes: la zona elegida al asignarlas
                    foreach (var a in asignacionesPorLider.GetValueOrDefault(id) ?? new())
                        lista.Add((a.ID_miembro, Zona(a.ID_zona ?? 0)));

                    areas[id] = lista.Distinct().ToList();
                }
            }

            return resultado;
        }

        /// <summary>
        /// Zonas en las que un líder puede llevar a una persona asignada: las que
        /// lidera y las de los grupos que lidera.
        /// </summary>
        public List<(int id, string nombre)> ZonasParaAsignar(int idMiembroLider)
        {
            var filas = _context.Lideres.AsNoTracking()
                .Where(l => l.ID_miembro == idMiembroLider)
                .Select(l => new { l.ID_zona, l.ID_grupo })
                .ToList();
            var idsGrupos = filas.Where(f => f.ID_grupo > 0).Select(f => f.ID_grupo).ToList();
            var idsZonas = filas.Where(f => f.ID_zona > 0).Select(f => f.ID_zona)
                .Concat(_context.Grupos.AsNoTracking().Where(g => idsGrupos.Contains(g.ID_grupo) && g.ID_zona > 0).Select(g => g.ID_zona).ToList())
                .Distinct()
                .ToList();
            return _context.Zona.AsNoTracking()
                .Where(z => idsZonas.Contains(z.ID_zona))
                .OrderBy(z => z.nombre_zona)
                .Select(z => new { z.ID_zona, z.nombre_zona })
                .ToList()
                .Select(z => (z.ID_zona, z.nombre_zona ?? ""))
                .ToList();
        }

        /// <summary>Miembros de esos grupos o ministerios, sin contar al propio líder.</summary>
        private List<int> IdsMiembrosDeGruposYMinisterios(List<int> grupos, List<int> ministerios, int idLider)
        {
            if (grupos.Count == 0 && ministerios.Count == 0) return new List<int>();

            return _context.Miembros_Zona_Grupo_Ministerio.AsNoTracking()
                .Where(x => (x.ID_grupo > 0 && grupos.Contains(x.ID_grupo)) ||
                            (x.ID_ministerio > 0 && ministerios.Contains(x.ID_ministerio)))
                .Where(x => x.ID_miembro != idLider)
                .Select(x => x.ID_miembro)
                .Distinct()
                .ToList();
        }

        /// <summary>
        /// IDs de los miembros cuyos seguimientos puede VER el usuario (sus personas
        /// y, si es supervisor, las de sus zonas). null = todos (alcance total).
        /// </summary>
        public HashSet<int>? IdsMiembrosEnAlcance(AlcanceSeguimiento alcance)
        {
            if (alcance.Total) return null;

            var ids = new HashSet<int>(alcance.MiembrosAsignados);
            ids.UnionWith(alcance.MiembrosACargo);
            if (alcance.Zonas.Count > 0)
            {
                var zonas = alcance.Zonas.ToList();
                ids.UnionWith(_context.Miembros_Zona_Grupo_Ministerio.AsNoTracking()
                    .Where(x => zonas.Contains(x.ID_zona))
                    .Select(x => x.ID_miembro)
                    .Distinct()
                    .ToList());
            }
            return ids;
        }

        /// <summary>Puede VER los seguimientos de este miembro (para gestionar: AlcanceSeguimiento.PuedeGestionar).</summary>
        public bool MiembroEnAlcance(AlcanceSeguimiento alcance, int idMiembro)
        {
            if (alcance.PuedeGestionar(idMiembro)) return true;
            if (alcance.Zonas.Count == 0) return false;

            var zonas = alcance.Zonas.ToList();
            return _context.Miembros_Zona_Grupo_Ministerio
                .Any(x => x.ID_miembro == idMiembro && zonas.Contains(x.ID_zona));
        }

        /// <summary>IDs de los miembros que pertenecen a una zona.</summary>
        public HashSet<int> IdsMiembrosDeZona(int idZona) =>
            _context.Miembros_Zona_Grupo_Ministerio.AsNoTracking()
                .Where(x => x.ID_zona == idZona)
                .Select(x => x.ID_miembro)
                .Distinct()
                .ToHashSet();

        /// <summary>Buscador de miembros limitado al alcance (modal y detalle de seguimiento).</summary>
        /// <param name="soloGestionables">
        /// true en el modal de registrar: un supervisor no puede registrar seguimientos
        /// de personas de su zona que no son suyas, aunque pueda verlos.
        /// </param>
        public List<object> BuscarMiembrosEnAlcance(int sedeID, AlcanceSeguimiento alcance, string term, bool soloGestionables = false)
        {
            if (soloGestionables && !alcance.Total)
                alcance = new AlcanceSeguimiento
                {
                    IdMiembroLider = alcance.IdMiembroLider,
                    MiembrosAsignados = alcance.MiembrosAsignados,
                    MiembrosACargo = alcance.MiembrosACargo
                };

            if (string.IsNullOrWhiteSpace(term) || !alcance.TieneAlgo) return new List<object>();

            var termino = term.Trim().ToLower();
            var consulta = _context.Miembros.AsNoTracking()
                .Where(m => sedeID == Sedes.TodasLasSedes || m.id_sede == sedeID)
                .Where(m => (m.nombre_miembro != null && m.nombre_miembro.ToLower().Contains(termino)) ||
                            (m.apellidos_miembro != null && m.apellidos_miembro.ToLower().Contains(termino)));

            var ids = IdsMiembrosEnAlcance(alcance);
            if (ids != null)
            {
                var lista = ids.ToList();
                consulta = consulta.Where(m => lista.Contains(m.id_miembro));
            }

            // Mismos nombres de campo que BuscarMiembros, para no tocar el JS de las vistas
            return consulta.Take(10)
                .Select(m => (object)new
                {
                    id_miembro = m.id_miembro,
                    nombre_miembro = m.nombre_miembro ?? "",
                    apellidos_miembro = m.apellidos_miembro ?? ""
                })
                .ToList();
        }

        #endregion

        #region Consultas para la pantalla de Seguimiento

        /// <summary>
        /// Miembros activos a los que nunca se les ha registrado un seguimiento.
        /// </summary>
        public List<object> ListarSinSeguimiento(int sedeID, int? idZona)
        {
            var consulta = _context.Miembros.AsNoTracking()
                .Where(m => sedeID == Sedes.TodasLasSedes || m.id_sede == sedeID)
                .Where(m => m.miembro_activo == "Si")
                .Where(m => !_context.Seguimientos.Any(s => s.ID_miembro == m.id_miembro));

            if (idZona is int zona && zona > 0)
            {
                consulta = consulta.Where(m => _context.Miembros_Zona_Grupo_Ministerio
                    .Any(x => x.ID_miembro == m.id_miembro && x.ID_zona == zona));
            }

            var miembros = consulta
                .OrderBy(m => m.nombre_miembro).ThenBy(m => m.apellidos_miembro)
                .Select(m => new { m.id_miembro, m.nombre_miembro, m.apellidos_miembro, m.estado })
                .ToList();

            var zonasPorMiembro = NombresZonasPorMiembro(miembros.Select(m => m.id_miembro).ToList());

            return miembros.Select(m => (object)new
            {
                id_miembro = m.id_miembro,
                nombre_miembro = m.nombre_miembro ?? "",
                apellidos_miembro = m.apellidos_miembro ?? "",
                estado = m.estado ?? "",
                zonas = zonasPorMiembro.TryGetValue(m.id_miembro, out var z) ? z : new List<string>()
            }).ToList();
        }

        /// <summary>
        /// "Mi lista de seguimiento" del líder: las personas que le ha asignado el
        /// pastor y las de los grupos y ministerios que lidera, con la fecha de su
        /// último seguimiento.
        /// </summary>
        /// <remarks>
        /// En "motivo" va el de la asignación o, si viene de un grupo o ministerio,
        /// su nombre. Si alguien está por varias vías aparece una vez, juntando motivos.
        /// </remarks>
        public List<object> ListarAsignadosConUltimoSeguimiento(int idMiembroLider, int sedeID)
        {
            // id_miembro → motivos
            var motivos = new Dictionary<int, List<string>>();
            void Anadir(int id, string? motivo)
            {
                if (!motivos.TryGetValue(id, out var lista)) motivos[id] = lista = new List<string>();
                if (!string.IsNullOrWhiteSpace(motivo) && !lista.Contains(motivo)) lista.Add(motivo);
            }

            foreach (var a in _context.SeguimientoAsignaciones.AsNoTracking()
                         .Where(a => a.ID_miembro_lider == idMiembroLider)
                         .Select(a => new { a.ID_miembro, a.Motivo })
                         .ToList())
                Anadir(a.ID_miembro, a.Motivo);

            var activos = AmbitosActivos(idMiembroLider);
            var grupos = IdsDeTipo(activos, AmbitoSeguimiento.Grupo);
            var ministerios = IdsDeTipo(activos, AmbitoSeguimiento.Ministerio);
            if (grupos.Count > 0 || ministerios.Count > 0)
            {
                var nombresGrupos = _context.Grupos.AsNoTracking()
                    .Where(g => grupos.Contains(g.ID_grupo))
                    .ToDictionary(g => g.ID_grupo, g => g.Descripcion ?? "");
                var nombresMinisterios = _context.Ministerios.AsNoTracking()
                    .Where(m => ministerios.Contains(m.ID))
                    .ToDictionary(m => m.ID, m => m.Descripcion ?? "");

                var pertenencias = _context.Miembros_Zona_Grupo_Ministerio.AsNoTracking()
                    .Where(x => (x.ID_grupo > 0 && grupos.Contains(x.ID_grupo)) ||
                                (x.ID_ministerio > 0 && ministerios.Contains(x.ID_ministerio)))
                    .Where(x => x.ID_miembro != idMiembroLider)
                    .Select(x => new { x.ID_miembro, x.ID_grupo, x.ID_ministerio })
                    .ToList();

                foreach (var p in pertenencias)
                {
                    if (p.ID_grupo > 0 && nombresGrupos.TryGetValue(p.ID_grupo, out var g))
                        Anadir(p.ID_miembro, g);
                    if (p.ID_ministerio > 0 && nombresMinisterios.TryGetValue(p.ID_ministerio, out var mi))
                        Anadir(p.ID_miembro, mi);
                }
            }

            if (motivos.Count == 0) return new List<object>();

            var ids = motivos.Keys.ToList();
            var filas = _context.Miembros.AsNoTracking()
                .Where(m => ids.Contains(m.id_miembro))
                .Where(m => sedeID == Sedes.TodasLasSedes || m.id_sede == sedeID)
                .OrderBy(m => m.nombre_miembro).ThenBy(m => m.apellidos_miembro)
                .Select(m => new
                {
                    m.id_miembro,
                    m.nombre_miembro,
                    m.apellidos_miembro,
                    ultimo = _context.Seguimientos
                        .Where(s => s.ID_miembro == m.id_miembro)
                        .Max(s => (DateTime?)s.Fecha_seguimiento)
                })
                .ToList();

            return filas.Select(f => (object)new
            {
                id_miembro = f.id_miembro,
                nombre_miembro = f.nombre_miembro ?? "",
                apellidos_miembro = f.apellidos_miembro ?? "",
                motivo = string.Join(", ", motivos[f.id_miembro]),
                ultimo_seguimiento = f.ultimo
            }).ToList();
        }

        /// <summary>
        /// Trayectoria de una persona: cómo ha avanzado desde que llegó.
        /// </summary>
        /// <remarks>
        /// Junta en una sola línea de tiempo lo que ya se guarda por separado:
        /// - cambios de estado (historial_estado_miembro: alta, Visitante →
        ///   Simpatizante → Proceso → Miembro, bajas...),
        /// - entradas y salidas de zonas, grupos y ministerios (historial_pertenencia),
        /// - los seguimientos que se le han hecho,
        /// - hitos de su ficha (llegada a la iglesia, bautismo).
        /// Más un resumen: estado y desde cuándo, dónde está ahora, quién lo lleva y
        /// cuánto hace del último seguimiento. Los textos los pone la vista: aquí
        /// solo van códigos y fechas. Fecha null = carga inicial ("desde antes").
        /// </remarks>
        public object? ObtenerTrayectoria(int idMiembro)
        {
            var m = _context.Miembros.AsNoTracking()
                .Where(x => x.id_miembro == idMiembro)
                .Select(x => new
                {
                    x.id_miembro, x.nombre_miembro, x.apellidos_miembro, x.estado, x.miembro_activo,
                    x.fecha_llegada_iglesia, x.fecha_bautismo, x.id_responsable
                })
                .FirstOrDefault();
            if (m == null) return null;

            var nombres = NombresAmbitos();
            string NombreDe(string tipo, int id) =>
                nombres.GetValueOrDefault(new Ambito(tipo, id)) ?? "";

            var eventos = new List<(DateTime? fecha, object dato)>();

            // Hitos de la ficha
            if (m.fecha_llegada_iglesia is DateTime llegada)
                eventos.Add((llegada, new { clase = "hito", codigo = "llegada", fecha = (DateTime?)llegada }));
            if (m.fecha_bautismo is DateTime bautismo)
                eventos.Add((bautismo, new { clase = "hito", codigo = "bautismo", fecha = (DateTime?)bautismo }));

            // Cambios de estado
            var estados = _context.HistorialEstadosMiembro.AsNoTracking()
                .Where(h => h.id_miembro == idMiembro)
                .OrderBy(h => h.fecha_cambio).ThenBy(h => h.id)
                .ToList();
            foreach (var h in estados)
                eventos.Add((h.fecha_cambio, new
                {
                    clase = "estado",
                    codigo = h.tipo_evento,
                    fecha = h.fecha_cambio,
                    de = h.estado_anterior ?? "",
                    a = h.estado_nuevo ?? "",
                    aproximada = h.origen != HistorialEstadoMiembro.OrigenApp
                }));

            // Entradas y salidas de zonas, grupos y ministerios (y como líder)
            foreach (var p in _context.HistorialPertenencias.AsNoTracking()
                         .Where(p => p.id_miembro == idMiembro)
                         .OrderBy(p => p.fecha).ThenBy(p => p.id)
                         .ToList())
                eventos.Add((p.fecha, new
                {
                    clase = "pertenencia",
                    codigo = p.evento,
                    fecha = p.fecha,
                    tipo = p.tipo,
                    nombre = p.tipo == HistorialPertenencia.TipoLider ? "" : NombreDe(p.tipo, p.id_destino),
                    aproximada = p.origen != HistorialEstadoMiembro.OrigenApp
                }));

            // Seguimientos
            var seguimientos = _context.Seguimientos.AsNoTracking()
                .Where(s => s.ID_miembro == idMiembro)
                .Select(s => new { s.Fecha_seguimiento, s.Tipo_seguimiento, s.Persona_cargo, s.Observaciones })
                .ToList();
            foreach (var s in seguimientos)
                eventos.Add((s.Fecha_seguimiento, new
                {
                    clase = "seguimiento",
                    codigo = s.Tipo_seguimiento,
                    fecha = (DateTime?)s.Fecha_seguimiento,
                    persona_cargo = s.Persona_cargo ?? "",
                    observaciones = s.Observaciones ?? ""
                }));

            // ── Resumen ──
            // Desde cuándo está en su estado actual: último evento que lo dejó en él
            var ultimoEstado = estados
                .Where(h => h.estado_nuevo == m.estado && h.tipo_evento != HistorialEstadoMiembro.TipoBaja)
                .LastOrDefault();

            // Dónde está ahora
            var actuales = _context.Miembros_Zona_Grupo_Ministerio.AsNoTracking()
                .Where(x => x.ID_miembro == idMiembro)
                .Select(x => new { x.ID_zona, x.ID_grupo, x.ID_ministerio })
                .ToList();
            var pertenencias = new List<object>();
            var vistos = new HashSet<Ambito>();
            void AnadirPertenencia(string tipo, int id)
            {
                if (id <= 0 || !vistos.Add(new Ambito(tipo, id))) return;
                pertenencias.Add(new { tipo, nombre = NombreDe(tipo, id) });
            }
            foreach (var x in actuales)
            {
                AnadirPertenencia(AmbitoSeguimiento.Zona, x.ID_zona);
                AnadirPertenencia(AmbitoSeguimiento.Grupo, x.ID_grupo);
                AnadirPertenencia(AmbitoSeguimiento.Ministerio, x.ID_ministerio);
            }

            // Quién lo lleva: su responsable y los líderes de sus grupos y ministerios
            // (los que no tengan ese grupo o ministerio desactivado en Configuración)
            var grupos = actuales.Where(x => x.ID_grupo > 0).Select(x => x.ID_grupo).Distinct().ToList();
            var ministerios = actuales.Where(x => x.ID_ministerio > 0).Select(x => x.ID_ministerio).Distinct().ToList();
            var filasLider = _context.Lideres.AsNoTracking()
                .Where(l => (m.id_responsable != null && l.ID == m.id_responsable) ||
                            (l.ID_grupo > 0 && grupos.Contains(l.ID_grupo)) ||
                            (l.ID_ministerio > 0 && ministerios.Contains(l.ID_ministerio)))
                .Where(l => l.ID_miembro != idMiembro)
                .Select(l => new { l.ID, l.ID_miembro, l.Nombre_miembro, l.Apellidos_miembro, l.ID_grupo, l.ID_ministerio })
                .ToList();
            var idsLideres = filasLider.Select(l => l.ID_miembro).Distinct().ToList();
            var desactivados = _context.SeguimientoAmbitosLider.AsNoTracking()
                .Where(a => idsLideres.Contains(a.ID_miembro_lider) && !a.Activo)
                .Select(a => new { a.ID_miembro_lider, a.Tipo, a.ID_ambito })
                .ToList();
            bool Desactivado(int lider, string tipo, int id) =>
                desactivados.Any(d => d.ID_miembro_lider == lider && d.Tipo == tipo && d.ID_ambito == id);

            var encargados = new List<object>();
            foreach (var g in filasLider.GroupBy(l => l.ID_miembro))
            {
                var motivos = new List<string>();
                foreach (var l in g)
                {
                    if (m.id_responsable == l.ID) motivos.Add("responsable");
                    if (l.ID_grupo > 0 && grupos.Contains(l.ID_grupo) && !Desactivado(l.ID_miembro, AmbitoSeguimiento.Grupo, l.ID_grupo))
                        motivos.Add(NombreDe(AmbitoSeguimiento.Grupo, l.ID_grupo));
                    if (l.ID_ministerio > 0 && ministerios.Contains(l.ID_ministerio) && !Desactivado(l.ID_miembro, AmbitoSeguimiento.Ministerio, l.ID_ministerio))
                        motivos.Add(NombreDe(AmbitoSeguimiento.Ministerio, l.ID_ministerio));
                }
                if (motivos.Count == 0) continue;
                var primero = g.First();
                encargados.Add(new
                {
                    nombre = ((primero.Nombre_miembro ?? "") + " " + (primero.Apellidos_miembro ?? "")).Trim(),
                    responsable = motivos.Remove("responsable"),
                    por = motivos.Distinct().ToList()
                });
            }
            // Personas que el pastor le ha puesto en la lista a algún líder
            var porLista = (from a in _context.SeguimientoAsignaciones.AsNoTracking()
                            join l in _context.Lideres on a.ID_miembro_lider equals l.ID_miembro
                            where a.ID_miembro == idMiembro
                            select new { l.ID_miembro, l.Nombre_miembro, l.Apellidos_miembro, a.Motivo })
                           .ToList()
                           .GroupBy(x => x.ID_miembro)
                           .Select(g => g.First());
            foreach (var a in porLista)
                encargados.Add(new
                {
                    nombre = ((a.Nombre_miembro ?? "") + " " + (a.Apellidos_miembro ?? "")).Trim(),
                    responsable = false,
                    por = new List<string> { string.IsNullOrWhiteSpace(a.Motivo) ? "lista" : a.Motivo! }
                });

            var hoy = DateTime.Today;
            var ultimo = seguimientos.Count > 0 ? seguimientos.Max(s => s.Fecha_seguimiento) : (DateTime?)null;

            return new
            {
                id_miembro = m.id_miembro,
                nombre = ((m.nombre_miembro ?? "") + " " + (m.apellidos_miembro ?? "")).Trim(),
                resumen = new
                {
                    estado = m.estado ?? "",
                    activo = m.miembro_activo == "Si",
                    en_estado_desde = ultimoEstado?.fecha_cambio,
                    llegada = m.fecha_llegada_iglesia ?? estados.FirstOrDefault(h => h.fecha_cambio != null)?.fecha_cambio,
                    total_seguimientos = seguimientos.Count,
                    seguimientos_90_dias = seguimientos.Count(s => s.Fecha_seguimiento >= hoy.AddDays(-90)),
                    ultimo_seguimiento = ultimo,
                    dias_sin_seguimiento = ultimo is DateTime u ? (int)(hoy - u.Date).TotalDays : (int?)null,
                    pertenencias,
                    encargados
                },
                // Del más reciente al más antiguo; los de fecha desconocida, al final
                eventos = eventos
                    .OrderByDescending(e => e.fecha.HasValue)
                    .ThenByDescending(e => e.fecha)
                    .Select(e => e.dato)
                    .ToList()
            };
        }

        #endregion

        #region Configuración (pantalla del pastor)

        /// <summary>Zona, grupo o ministerio (AmbitoSeguimiento) y su ID.</summary>
        public readonly record struct Ambito(string Tipo, int Id);

        /// <summary>
        /// Zonas, grupos y ministerios que LIDERA un líder según sus filas de lideres.
        /// </summary>
        /// <remarks>
        /// Una fila puede llevar a la vez zona, grupo y ministerio: cuenta cada uno
        /// que tenga puesto. Pertenecer a una zona (ficha de miembro) no basta; solo
        /// lo que figura en lideres.
        /// </remarks>
        public HashSet<Ambito> AmbitosDelLider(int idMiembro) =>
            AmbitosDeFilas(_context.Lideres.AsNoTracking()
                .Where(l => l.ID_miembro == idMiembro)
                .Select(l => new FilaLider(l.ID_miembro, l.ID_zona, l.ID_grupo, l.ID_ministerio))
                .ToList())
            .GetValueOrDefault(idMiembro) ?? new HashSet<Ambito>();

        private sealed record FilaLider(int IdMiembro, int IdZona, int IdGrupo, int IdMinisterio);

        private static Dictionary<int, HashSet<Ambito>> AmbitosDeFilas(IEnumerable<FilaLider> filas)
        {
            var resultado = new Dictionary<int, HashSet<Ambito>>();
            foreach (var f in filas)
            {
                if (!resultado.TryGetValue(f.IdMiembro, out var set)) resultado[f.IdMiembro] = set = new HashSet<Ambito>();
                if (f.IdZona > 0) set.Add(new Ambito(AmbitoSeguimiento.Zona, f.IdZona));
                if (f.IdGrupo > 0) set.Add(new Ambito(AmbitoSeguimiento.Grupo, f.IdGrupo));
                if (f.IdMinisterio > 0) set.Add(new Ambito(AmbitoSeguimiento.Ministerio, f.IdMinisterio));
            }
            return resultado;
        }

        /// <summary>Lo que ha decidido el pastor para este líder (sin fila = valor por defecto).</summary>
        private Dictionary<Ambito, bool> Decisiones(int idMiembro) =>
            _context.SeguimientoAmbitosLider.AsNoTracking()
                .Where(a => a.ID_miembro_lider == idMiembro)
                .ToList()
                .GroupBy(a => new Ambito(a.Tipo, a.ID_ambito))
                .ToDictionary(g => g.Key, g => g.First().Activo);

        private static bool EstaActivo(Ambito a, Dictionary<Ambito, bool> decisiones) =>
            decisiones.TryGetValue(a, out var activo) ? activo : AmbitoSeguimiento.ActivoPorDefecto(a.Tipo);

        /// <summary>Ámbitos que lidera y que cuentan para su seguimiento.</summary>
        public HashSet<Ambito> AmbitosActivos(int idMiembro)
        {
            var decisiones = Decisiones(idMiembro);
            return AmbitosDelLider(idMiembro).Where(a => EstaActivo(a, decisiones)).ToHashSet();
        }

        private static List<int> IdsDeTipo(IEnumerable<Ambito> ambitos, string tipo) =>
            ambitos.Where(a => a.Tipo == tipo).Select(a => a.Id).Distinct().ToList();

        public bool EsLider(int idMiembro) => _context.Lideres.Any(l => l.ID_miembro == idMiembro);

        /// <summary>Nombres de zonas, grupos y ministerios, para mostrarlos.</summary>
        private Dictionary<Ambito, string> NombresAmbitos()
        {
            var nombres = new Dictionary<Ambito, string>();
            foreach (var z in _context.Zona.AsNoTracking().Select(z => new { z.ID_zona, z.nombre_zona }).ToList())
                nombres[new Ambito(AmbitoSeguimiento.Zona, z.ID_zona)] = z.nombre_zona ?? "";
            foreach (var g in _context.Grupos.AsNoTracking().Select(g => new { g.ID_grupo, g.Descripcion }).ToList())
                nombres[new Ambito(AmbitoSeguimiento.Grupo, g.ID_grupo)] = g.Descripcion ?? "";
            foreach (var m in _context.Ministerios.AsNoTracking().Select(m => new { m.ID, m.Descripcion }).ToList())
                nombres[new Ambito(AmbitoSeguimiento.Ministerio, m.ID)] = m.Descripcion ?? "";
            return nombres;
        }

        private static int OrdenTipo(string tipo) =>
            tipo == AmbitoSeguimiento.Zona ? 0 : tipo == AmbitoSeguimiento.Grupo ? 1 : 2;

        /// <summary>
        /// Líderes con algo que cuenta para su seguimiento (zonas que supervisa,
        /// grupos o ministerios a cargo, o personas asignadas), para la tabla resumen.
        /// </summary>
        public List<object> ListarLideresConfigurados(int sedeID)
        {
            var filas = _context.Lideres.AsNoTracking()
                .Where(l => sedeID == Sedes.TodasLasSedes || l.ID_sede == sedeID)
                .Select(l => new { l.ID_miembro, l.Nombre_miembro, l.Apellidos_miembro, l.ID_zona, l.ID_grupo, l.ID_ministerio })
                .ToList();

            var ambitosPorLider = AmbitosDeFilas(filas.Select(l => new FilaLider(l.ID_miembro, l.ID_zona, l.ID_grupo, l.ID_ministerio)));
            var idsLideres = ambitosPorLider.Keys.ToList();

            var decisiones = _context.SeguimientoAmbitosLider.AsNoTracking()
                .Where(a => idsLideres.Contains(a.ID_miembro_lider))
                .ToList()
                .GroupBy(a => a.ID_miembro_lider)
                .ToDictionary(g => g.Key, g => g
                    .GroupBy(a => new Ambito(a.Tipo, a.ID_ambito))
                    .ToDictionary(x => x.Key, x => x.First().Activo));

            var asignadosPorLider = _context.SeguimientoAsignaciones.AsNoTracking()
                .Where(a => idsLideres.Contains(a.ID_miembro_lider))
                .GroupBy(a => a.ID_miembro_lider)
                .Select(g => new { g.Key, total = g.Count() })
                .ToDictionary(x => x.Key, x => x.total);

            var nombres = NombresAmbitos();
            var sinDecisiones = new Dictionary<Ambito, bool>();

            return filas
                .GroupBy(l => l.ID_miembro)
                .Select(g =>
                {
                    var l = g.First();
                    var dec = decisiones.GetValueOrDefault(l.ID_miembro) ?? sinDecisiones;
                    var activos = ambitosPorLider[l.ID_miembro]
                        .Where(a => EstaActivo(a, dec))
                        .OrderBy(a => OrdenTipo(a.Tipo))
                        .ThenBy(a => nombres.GetValueOrDefault(a) ?? "")
                        .Select(a => new { tipo = a.Tipo, nombre = nombres.GetValueOrDefault(a) ?? "" })
                        .ToList();
                    return new
                    {
                        id_miembro = l.ID_miembro,
                        nombre_miembro = l.Nombre_miembro ?? "",
                        apellidos_miembro = l.Apellidos_miembro ?? "",
                        ambitos = activos,
                        total_asignados = asignadosPorLider.GetValueOrDefault(l.ID_miembro)
                    };
                })
                .Where(x => x.ambitos.Count > 0 || x.total_asignados > 0)
                .OrderBy(x => x.nombre_miembro).ThenBy(x => x.apellidos_miembro)
                .Select(x => (object)x)
                .ToList();
        }

        /// <summary>Todo lo que necesita el panel de un líder en la pantalla de configuración.</summary>
        public object? ObtenerConfigLider(int idMiembroLider)
        {
            var lider = _context.Lideres.AsNoTracking()
                .Where(l => l.ID_miembro == idMiembroLider)
                .Select(l => new { l.ID_miembro, l.Nombre_miembro, l.Apellidos_miembro })
                .FirstOrDefault();
            if (lider == null) return null;

            // Zonas, grupos y ministerios que lidera, con lo decidido por el pastor y
            // cuántas personas tiene cada uno (sin contarle a él)
            var liderados = AmbitosDelLider(idMiembroLider);
            var decisiones = Decisiones(idMiembroLider);
            var nombres = NombresAmbitos();

            var zonasIds = IdsDeTipo(liderados, AmbitoSeguimiento.Zona);
            var gruposIds = IdsDeTipo(liderados, AmbitoSeguimiento.Grupo);
            var ministeriosIds = IdsDeTipo(liderados, AmbitoSeguimiento.Ministerio);
            var pertenencias = _context.Miembros_Zona_Grupo_Ministerio.AsNoTracking()
                .Where(x => x.ID_miembro != idMiembroLider)
                .Where(x => (x.ID_zona > 0 && zonasIds.Contains(x.ID_zona)) ||
                            (x.ID_grupo > 0 && gruposIds.Contains(x.ID_grupo)) ||
                            (x.ID_ministerio > 0 && ministeriosIds.Contains(x.ID_ministerio)))
                .Select(x => new { x.ID_miembro, x.ID_zona, x.ID_grupo, x.ID_ministerio })
                .ToList();
            int Personas(Ambito a) => pertenencias
                .Where(x => a.Tipo == AmbitoSeguimiento.Zona ? x.ID_zona == a.Id
                          : a.Tipo == AmbitoSeguimiento.Grupo ? x.ID_grupo == a.Id
                          : x.ID_ministerio == a.Id)
                .Select(x => x.ID_miembro)
                .Distinct()
                .Count();

            var ambitos = liderados
                .Where(nombres.ContainsKey) // descarta zonas, grupos o ministerios borrados
                .OrderBy(a => OrdenTipo(a.Tipo))
                .ThenBy(a => nombres[a])
                .Select(a => new
                {
                    tipo = a.Tipo,
                    id = a.Id,
                    nombre = nombres[a],
                    activo = EstaActivo(a, decisiones),
                    personas = Personas(a)
                })
                .ToList();

            var zonasAsignacion = ZonasParaAsignar(idMiembroLider);
            var nombreZona = zonasAsignacion.ToDictionary(z => z.id, z => z.nombre);

            var asignados = (from a in _context.SeguimientoAsignaciones.AsNoTracking()
                             join m in _context.Miembros on a.ID_miembro equals m.id_miembro
                             where a.ID_miembro_lider == idMiembroLider
                             orderby m.nombre_miembro, m.apellidos_miembro
                             select new
                             {
                                 id = a.ID,
                                 id_miembro = a.ID_miembro,
                                 nombre_miembro = m.nombre_miembro ?? "",
                                 apellidos_miembro = m.apellidos_miembro ?? "",
                                 // Para comprobar por qué alguien no sale en el informe (bajas)
                                 activo = m.miembro_activo != "No",
                                 id_zona = a.ID_zona,
                                 motivo = a.Motivo ?? "",
                                 fecha_asignacion = a.Fecha_asignacion
                             })
                            .ToList()
                            .Select(a => new
                            {
                                a.id, a.id_miembro, a.nombre_miembro, a.apellidos_miembro, a.activo, a.motivo, a.fecha_asignacion,
                                zona = a.id_zona is int z && nombreZona.TryGetValue(z, out var n) ? n : ""
                            })
                            .ToList();

            // Usuario con el que entra el líder: sin él no verá nada en Seguimiento
            var usuario = _context.Usuarios.AsNoTracking()
                .Where(u => u.ID_Miembro == idMiembroLider)
                .Select(u => new { id = u.ID_usuario, correo = u.correo_electronico ?? "", vinculado = true })
                .FirstOrDefault();

            if (usuario == null)
            {
                // Mismo criterio que ObtenerMiembroDeUsuario: por correo, sin vincular aún
                var correo = _context.Miembros.AsNoTracking()
                    .Where(m => m.id_miembro == idMiembroLider)
                    .Select(m => m.correo_electronico)
                    .FirstOrDefault()?.Trim().ToLower();
                if (!string.IsNullOrEmpty(correo))
                {
                    usuario = _context.Usuarios.AsNoTracking()
                        .Where(u => u.correo_electronico != null && u.correo_electronico.Trim().ToLower() == correo)
                        .Select(u => new { id = u.ID_usuario, correo = u.correo_electronico ?? "", vinculado = false })
                        .FirstOrDefault();
                }
            }

            return new
            {
                id_miembro = lider.ID_miembro,
                nombre_miembro = lider.Nombre_miembro ?? "",
                apellidos_miembro = lider.Apellidos_miembro ?? "",
                ambitos,
                asignados,
                zonas_asignacion = zonasAsignacion.Select(z => new { id = z.id, nombre = z.nombre }),
                usuario
            };
        }

        /// <summary>Usuarios de la iglesia que se pueden vincular a un líder.</summary>
        public List<object> ListarUsuariosVinculables(int sedeID)
        {
            return _context.Usuarios.AsNoTracking()
                .Where(u => !u.es_admin_plataforma)
                .Where(u => sedeID == Sedes.TodasLasSedes || u.ID_sede == sedeID)
                .OrderBy(u => u.nombre_usuario).ThenBy(u => u.apellido_usuario)
                .Select(u => (object)new
                {
                    id = u.ID_usuario,
                    nombre = ((u.nombre_usuario ?? "") + " " + (u.apellido_usuario ?? "")).Trim(),
                    correo = u.correo_electronico ?? "",
                    rol = u.Rol ?? ""
                })
                .ToList();
        }

        /// <summary>
        /// Guarda qué zonas, grupos y ministerios de los que lidera cuentan para el
        /// seguimiento del líder: activos los indicados, desactivados el resto.
        /// </summary>
        /// <remarks>
        /// Se guarda una fila por cada ámbito que lidera (también los desactivados),
        /// porque sin fila los grupos y ministerios cuentan por defecto. Las filas de
        /// ámbitos que ya no lidera se borran.
        /// </remarks>
        public bool GuardarAmbitos(int idMiembroLider, List<Ambito> activos, out string mensaje)
        {
            try
            {
                if (!EsLider(idMiembroLider))
                {
                    mensaje = "Solo los líderes pueden hacer seguimiento.";
                    return false;
                }

                var liderados = AmbitosDelLider(idMiembroLider);
                var pedidos = (activos ?? new List<Ambito>()).ToHashSet();
                if (pedidos.Any(a => !liderados.Contains(a)))
                {
                    mensaje = "Solo se pueden activar zonas, grupos o ministerios que el líder lidera.";
                    return false;
                }

                var actuales = _context.SeguimientoAmbitosLider
                    .Where(a => a.ID_miembro_lider == idMiembroLider)
                    .ToList();

                // Filas de ámbitos que ya no lidera, o repetidas
                var vistas = new HashSet<Ambito>();
                foreach (var fila in actuales)
                {
                    var a = new Ambito(fila.Tipo, fila.ID_ambito);
                    if (!liderados.Contains(a) || !vistas.Add(a))
                        _context.SeguimientoAmbitosLider.Remove(fila);
                }

                foreach (var a in liderados)
                {
                    var fila = actuales.FirstOrDefault(x => x.Tipo == a.Tipo && x.ID_ambito == a.Id);
                    if (fila == null)
                        _context.SeguimientoAmbitosLider.Add(new SeguimientoAmbitoLider
                        {
                            ID_miembro_lider = idMiembroLider,
                            Tipo = a.Tipo,
                            ID_ambito = a.Id,
                            Activo = pedidos.Contains(a)
                        });
                    else
                        fila.Activo = pedidos.Contains(a);
                }

                _context.SaveChanges();
                mensaje = "Configuración de seguimiento guardada correctamente.";
                return true;
            }
            catch (Exception ex)
            {
                mensaje = "Error al guardar la configuración: " + ErrorHelper.Mensaje(ex);
                return false;
            }
        }

        public bool AgregarAsignacion(int idMiembroLider, int idMiembro, int? idZona, string? motivo, out string mensaje)
        {
            try
            {
                if (!EsLider(idMiembroLider))
                {
                    mensaje = "Solo los líderes pueden hacer seguimiento.";
                    return false;
                }

                // La zona tiene que ser una de las del líder. Con una sola, se pone
                // sola; con varias, hay que elegir; sin ninguna, va sin zona.
                var zonasLider = ZonasParaAsignar(idMiembroLider);
                if (idZona is > 0)
                {
                    if (!zonasLider.Any(z => z.id == idZona))
                    {
                        mensaje = "Esa zona no es de las que lleva el líder.";
                        return false;
                    }
                }
                else if (zonasLider.Count == 1) idZona = zonasLider[0].id;
                else if (zonasLider.Count > 1)
                {
                    mensaje = "Elige en qué zona hará el seguimiento.";
                    return false;
                }
                else idZona = null;
                if (!_context.Miembros.Any(m => m.id_miembro == idMiembro))
                {
                    mensaje = "El miembro no existe.";
                    return false;
                }
                if (idMiembro == idMiembroLider)
                {
                    mensaje = "Un líder no puede tenerse asignado a sí mismo.";
                    return false;
                }
                if (_context.SeguimientoAsignaciones.Any(a => a.ID_miembro_lider == idMiembroLider && a.ID_miembro == idMiembro))
                {
                    mensaje = "Esta persona ya está en la lista del líder.";
                    return false;
                }

                _context.SeguimientoAsignaciones.Add(new SeguimientoAsignacion
                {
                    ID_miembro_lider = idMiembroLider,
                    ID_miembro = idMiembro,
                    ID_zona = idZona,
                    Motivo = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim(),
                    Fecha_asignacion = DateTime.Now
                });
                _context.SaveChanges();
                mensaje = "Persona añadida a la lista de seguimiento.";
                return true;
            }
            catch (Exception ex)
            {
                mensaje = "Error al asignar: " + ErrorHelper.Mensaje(ex);
                return false;
            }
        }

        public bool EliminarAsignacion(int id, out string mensaje)
        {
            try
            {
                var fila = _context.SeguimientoAsignaciones.FirstOrDefault(a => a.ID == id);
                if (fila == null)
                {
                    mensaje = "Asignación no encontrada.";
                    return false;
                }
                _context.SeguimientoAsignaciones.Remove(fila);
                _context.SaveChanges();
                mensaje = "Persona quitada de la lista.";
                return true;
            }
            catch (Exception ex)
            {
                mensaje = "Error al quitar la asignación: " + ErrorHelper.Mensaje(ex);
                return false;
            }
        }

        /// <summary>
        /// Vincula un usuario al líder (usuarios.ID_Miembro). idUsuario 0 = desvincular.
        /// </summary>
        /// <remarks>
        /// Un líder solo tiene un usuario: se desvincula cualquier otro que lo tuviera.
        /// </remarks>
        public bool VincularUsuario(int idMiembroLider, int idUsuario, out string mensaje)
        {
            try
            {
                if (!EsLider(idMiembroLider))
                {
                    mensaje = "Solo los líderes pueden hacer seguimiento.";
                    return false;
                }

                foreach (var u in _context.Usuarios.Where(u => u.ID_Miembro == idMiembroLider && u.ID_usuario != idUsuario))
                    u.ID_Miembro = null;

                if (idUsuario > 0)
                {
                    var usuario = _context.Usuarios.FirstOrDefault(u => u.ID_usuario == idUsuario && !u.es_admin_plataforma);
                    if (usuario == null)
                    {
                        mensaje = "Usuario no encontrado.";
                        return false;
                    }
                    usuario.ID_Miembro = idMiembroLider;
                }

                _context.SaveChanges();
                mensaje = idUsuario > 0 ? "Usuario vinculado al líder." : "Usuario desvinculado.";
                return true;
            }
            catch (Exception ex)
            {
                mensaje = "Error al vincular el usuario: " + ErrorHelper.Mensaje(ex);
                return false;
            }
        }

        #endregion

        public List<object> ListarZonas(int sedeID) =>
            _context.Zona.AsNoTracking()
                .Where(z => sedeID == Sedes.TodasLasSedes || z.ID_sede == sedeID)
                .OrderBy(z => z.nombre_zona)
                .Select(z => (object)new { id = z.ID_zona, nombre = z.nombre_zona ?? "" })
                .ToList();

        private Dictionary<int, List<string>> NombresZonasPorMiembro(List<int> idsMiembros)
        {
            if (idsMiembros.Count == 0) return new Dictionary<int, List<string>>();

            return (from x in _context.Miembros_Zona_Grupo_Ministerio.AsNoTracking()
                    join z in _context.Zona on x.ID_zona equals z.ID_zona
                    where idsMiembros.Contains(x.ID_miembro)
                    select new { x.ID_miembro, z.nombre_zona })
                   .ToList()
                   .GroupBy(x => x.ID_miembro)
                   .ToDictionary(g => g.Key, g => g.Select(x => x.nombre_zona ?? "").Distinct().ToList());
        }
    }
}
