using System.Globalization;
using CapaDatos;
using CapaEntidad;

namespace CapaNegocio
{
    public class CN_Calendario
    {
        private readonly CD_Calendario _cd;
        private readonly CD_RolServicio _cdRoles;

        public CN_Calendario(CD_Calendario cd, CD_RolServicio cdRoles)
        {
            _cd = cd;
            _cdRoles = cdRoles;
        }

        /// <summary>Días hacia atrás que se miran para repartir el servicio con justicia.</summary>
        private const int DiasHistorial = 56;

        /// <summary>
        /// Quien sirvió en los últimos días pasa detrás en la cola: así no le toca
        /// dos fines de semana seguidos si hay otra persona disponible.
        /// </summary>
        private const int DiasDescanso = 7;

        private const string ZonaResponsable = "Zona Responsable";

        // ────────────────────────────────────────────────────────────
        // CONSTANTES de tipo de calendario
        // ────────────────────────────────────────────────────────────
        public const int TIPO_SEGURIDAD     = 1;
        public const int TIPO_ALABANZA      = 2;
        public const int TIPO_AUDIOVISUALES = 3;

        /// <summary>
        /// Días que un calendario sigue disponible después de terminar su periodo.
        /// Un calendario mensual vive un mes más estos días; uno trimestral, tres meses
        /// más estos días. Pasado ese plazo se borra solo.
        /// </summary>
        public const int DiasDeCortesia = 3;

        // ────────────────────────────────────────────────────────────
        // GENERACIÓN
        // ────────────────────────────────────────────────────────────
        public CalendarioServicioDTO Generar(CalendarioRequest req, int sedeId, out string error)
        {
            error = string.Empty;
            var resultado = new CalendarioServicioDTO();

            var culto = _cd.ObtenerCulto(req.IdCulto, sedeId);
            if (culto == null)
            {
                error = "Culto no encontrado.";
                return resultado;
            }

            var requerimientos = _cd.ObtenerRequerimientos(req.IdCulto, sedeId);
            if (!requerimientos.Any())
            {
                error = "El culto no tiene roles configurados en Ajustes → Servicios.";
                return resultado;
            }

            // Roles escritos a mano antes del catálogo que no se pudieron vincular:
            // no se sabe a quién buscar, así que no salen hasta que se elija el rol.
            var sinVincular = requerimientos
                .Where(r => r.id_rol == null && !string.IsNullOrWhiteSpace(r.rol_nombre))
                .Select(r => r.rol_nombre!.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (sinVincular.Any())
                resultado.Avisos.Add("Roles del culto sin vincular (no salen en el calendario hasta que elijas el rol en Ajustes → Servicios): "
                                     + string.Join(", ", sinVincular) + ".");

            var roles = _cdRoles.Obtener(requerimientos.Where(r => r.id_rol.HasValue).Select(r => r.id_rol!.Value))
                                .ToDictionary(r => r.ID);

            // Un rol por columna, con la cantidad más alta que pida cualquier bloque.
            // El tipo de calendario lo dice el propio rol (Ajustes → Roles).
            var pedidos = requerimientos
                .Where(r => r.id_rol.HasValue && roles.TryGetValue(r.id_rol.Value, out var rol)
                            && rol.Activo && rol.Tipo_calendario == req.TipoCalendario)
                .GroupBy(r => r.id_rol!.Value)
                .Select(g => (Rol: roles[g.Key], Cantidad: g.Max(r => r.cantidad)))
                .OrderBy(p => p.Rol.Orden)
                .ThenBy(p => p.Rol.Nombre)
                .ToList();

            if (!pedidos.Any())
            {
                error = $"El culto no pide ningún rol del calendario de {TipoTexto(req.TipoCalendario)}. "
                      + "Revisa los roles del culto en Ajustes → Servicios y el calendario de cada rol en Ajustes → Roles.";
                if (sinVincular.Any())
                    error += " Hay roles sin vincular: " + string.Join(", ", sinVincular) + ".";
                return resultado;
            }

            // Nombre de cada columna. Dos roles con el mismo nombre (Sonidista de
            // Alabanza y de Audiovisuales) se distinguen por su ámbito.
            var ambitos = _cdRoles.NombresDeAmbitos(pedidos.Select(p => p.Rol));
            var repetidos = pedidos.GroupBy(p => p.Rol.Nombre, StringComparer.OrdinalIgnoreCase)
                                   .Where(g => g.Count() > 1).Select(g => g.Key)
                                   .ToHashSet(StringComparer.OrdinalIgnoreCase);
            string Etiqueta(RolServicio r) =>
                repetidos.Contains(r.Nombre) && ambitos.TryGetValue((r.Tipo_ambito, r.ID_ambito), out var a)
                    ? $"{r.Nombre} ({a})"
                    : r.Nombre;

            var columnas = pedidos.Select(p => (p.Rol, p.Cantidad, Nombre: Etiqueta(p.Rol))).ToList();
            var candidatos = _cd.ObtenerCandidatosPorRoles(pedidos.Select(p => p.Rol.ID));

            foreach (var c in columnas)
            {
                int hay = candidatos.TryGetValue(c.Rol.ID, out var l) ? l.Count : 0;
                if (hay == 0)
                    resultado.Avisos.Add($"Nadie tiene el rol \"{c.Nombre}\": su columna sale vacía.");
                else if (hay < c.Cantidad)
                    resultado.Avisos.Add($"El culto pide {c.Cantidad} de \"{c.Nombre}\" y solo {hay} personas tienen ese rol.");
            }

            bool esAlabanza = req.TipoCalendario == TIPO_ALABANZA;
            bool esViernes  = culto.dia_semana == 5;

            // Viernes de Alabanza: fila "Zona Responsable" (rota cada 2 semanas)
            var zonas = esAlabanza && esViernes ? _cd.ObtenerNombresZonas(sedeId) : new List<string>();

            var fechas = CalcularFechas(culto.dia_semana, req.FechaInicio, req.Periodicidad);
            if (!fechas.Any())
            {
                error = "No se pudieron calcular fechas para el período indicado.";
                return resultado;
            }

            resultado.NombreCulto   = culto.nombre ?? "";
            resultado.TipoCalendario = req.TipoCalendario;
            resultado.Periodicidad  = req.Periodicidad;
            resultado.FechaInicio   = fechas.First();
            resultado.FechaFin      = fechas.Last();
            resultado.Roles         = columnas.Select(c => c.Nombre).ToList();
            foreach (var c in columnas) resultado.IdsRol[c.Nombre] = c.Rol.ID;
            if (zonas.Any()) resultado.Roles.Add(ZonaResponsable);

            // Quién ha servido: en otros calendarios guardados (este culto en fechas
            // anteriores, otros cultos, otros tipos) y en lo que se va generando.
            var servido = new Dictionary<int, List<DateTime>>();
            void Apuntar(int idMiembro, DateTime dia)
            {
                if (!servido.TryGetValue(idMiembro, out var dias)) servido[idMiembro] = dias = new List<DateTime>();
                dias.Add(dia.Date);
            }
            foreach (var (dia, idMiembro) in _cd.ObtenerServidos(sedeId, fechas.First().AddDays(-DiasHistorial), fechas.Last(),
                                                                 req.IdCulto, req.TipoCalendario, fechas.First(), fechas.Last()))
                Apuntar(idMiembro, dia);

            // Se reparten primero los roles con menos gente: si Ana es la única
            // ministra, que no se la lleve antes la columna de voces.
            var ordenReparto = columnas
                .OrderBy(c => candidatos.TryGetValue(c.Rol.ID, out var l) ? l.Count : 0)
                .ThenBy(c => c.Rol.Orden)
                .ToList();

            int zonaServiceIdx = 0;
            var cultura = new CultureInfo("es-ES");

            for (int serviceIdx = 0; serviceIdx < fechas.Count; serviceIdx++)
            {
                var fecha = fechas[serviceIdx].Date;
                var entrada = new EntradaCalendario
                {
                    Fecha    = fecha,
                    DiaSemana = cultura.DateTimeFormat.GetDayName(fecha.DayOfWeek)
                };

                // Nadie sirve dos veces el mismo día, ni en dos roles ni en dos calendarios.
                var ocupados = servido.Where(kv => kv.Value.Contains(fecha)).Select(kv => kv.Key).ToHashSet();

                foreach (var c in ordenReparto)
                {
                    var lista = candidatos.TryGetValue(c.Rol.ID, out var l) ? l : new();

                    var elegidos = lista
                        .Select((p, indice) => (p, indice))
                        .Where(x => !ocupados.Contains(x.p.Id))
                        .OrderBy(x => SirvioHace(servido, x.p.Id, fecha, DiasDescanso) ? 1 : 0)
                        .ThenBy(x => VecesServidas(servido, x.p.Id, fecha))
                        .ThenBy(x => UltimoServicio(servido, x.p.Id, fecha))
                        .ThenBy(x => x.indice)
                        .Take(c.Cantidad)
                        .Select(x => x.p)
                        .ToList();

                    foreach (var p in elegidos)
                    {
                        ocupados.Add(p.Id);
                        Apuntar(p.Id, fecha);
                    }

                    entrada.Asignaciones[c.Nombre] = elegidos.Select(p => p.Nombre).ToList();
                    entrada.IdsMiembro[c.Nombre]   = elegidos.Select(p => p.Id).ToList();
                }

                if (zonas.Any())
                {
                    entrada.Asignaciones[ZonaResponsable] = serviceIdx % 2 == 0
                        ? new List<string> { zonas[zonaServiceIdx++ % zonas.Count] }
                        : new List<string> { "—" };
                }

                resultado.Entradas.Add(entrada);
            }

            return resultado;
        }

        private static bool SirvioHace(Dictionary<int, List<DateTime>> servido, int idMiembro, DateTime fecha, int dias) =>
            servido.TryGetValue(idMiembro, out var l) && l.Any(d => d < fecha && d >= fecha.AddDays(-dias));

        private static int VecesServidas(Dictionary<int, List<DateTime>> servido, int idMiembro, DateTime fecha) =>
            servido.TryGetValue(idMiembro, out var l) ? l.Count(d => d < fecha && d >= fecha.AddDays(-DiasHistorial)) : 0;

        private static DateTime UltimoServicio(Dictionary<int, List<DateTime>> servido, int idMiembro, DateTime fecha) =>
            servido.TryGetValue(idMiembro, out var l) && l.Any(d => d < fecha) ? l.Where(d => d < fecha).Max() : DateTime.MinValue;

        public static string TipoTexto(int tipo) => tipo switch
        {
            TIPO_ALABANZA      => "Alabanza",
            TIPO_AUDIOVISUALES => "Audiovisuales",
            _                  => "Seguridad y Bienvenida"
        };

        #region Calendarios guardados

        /// <summary>
        /// Genera el calendario y lo guarda. Devuelve el ID guardado, o 0 si no se pudo.
        /// </summary>
        /// <remarks>
        /// Se vuelve a generar en el servidor en lugar de guardar lo que manda el
        /// navegador: el resultado es el mismo (la rotación es determinista) y así no
        /// se guarda nada que venga del cliente.
        /// </remarks>
        public int Guardar(CalendarioRequest req, int sedeId, int? idUsuario, out string mensaje)
        {
            mensaje = string.Empty;

            if (sedeId == Sedes.TodasLasSedes)
            {
                mensaje = "Elige una sede concreta para guardar el calendario.";
                return 0;
            }

            var cal = Generar(req, sedeId, out string error);
            if (!string.IsNullOrEmpty(error))
            {
                mensaje = error;
                return 0;
            }
            if (!cal.Entradas.Any())
            {
                mensaje = "El calendario no tiene fechas.";
                return 0;
            }

            var calendario = new CalendarioServicio
            {
                ID_sede         = sedeId,
                id_culto        = req.IdCulto,
                nombre_culto    = cal.NombreCulto,
                tipo_calendario = req.TipoCalendario,
                periodicidad    = req.Periodicidad,
                fecha_inicio    = cal.FechaInicio,
                fecha_fin       = cal.FechaFin,
                fecha_caducidad = cal.FechaFin.AddDays(DiasDeCortesia),
                creado_en       = DateTime.Now,
                creado_por      = idUsuario
            };

            var asignaciones = new List<CalendarioServicioAsignacion>();
            foreach (var entrada in cal.Entradas)
            {
                foreach (var rol in cal.Roles)
                {
                    var personas = entrada.Asignaciones.TryGetValue(rol, out var lista) ? lista : new List<string>();
                    var ids = entrada.IdsMiembro.TryGetValue(rol, out var l) ? l : new List<int>();
                    int? idRol = cal.IdsRol.TryGetValue(rol, out var r) ? r : null;

                    // Un rol sin nadie se guarda igual, con el nombre vacío: así el hueco
                    // existe, se ve en la tabla y se puede cubrir después.
                    if (!personas.Any())
                        personas = new List<string> { string.Empty };

                    for (int i = 0; i < personas.Count; i++)
                    {
                        asignaciones.Add(new CalendarioServicioAsignacion
                        {
                            fecha          = entrada.Fecha,
                            rol_nombre     = rol,
                            ID_rol         = idRol,
                            orden          = (short)(i + 1),
                            ID_miembro     = i < ids.Count && ids[i] > 0 ? ids[i] : null,
                            nombre_miembro = personas[i]
                        });
                    }
                }
            }

            _cd.BorrarCaducados();
            return _cd.Guardar(calendario, asignaciones, out mensaje);
        }

        /// <summary>Calendarios guardados de la sede, ya sin los caducados.</summary>
        public List<CalendarioServicio> ListarGuardados(int sedeId)
        {
            _cd.BorrarCaducados();
            return _cd.ListarGuardados(sedeId);
        }

        /// <summary>Reconstruye un calendario guardado con el mismo formato que uno recién generado.</summary>
        public CalendarioServicioDTO? ObtenerGuardado(int id, int sedeId, out string error)
        {
            error = string.Empty;
            var calendario = _cd.ObtenerGuardado(id);
            if (calendario == null)
            {
                error = "Calendario no encontrado.";
                return null;
            }
            if (sedeId != Sedes.TodasLasSedes && calendario.ID_sede != sedeId)
            {
                error = "Ese calendario es de otra sede.";
                return null;
            }

            var asignaciones = _cd.ObtenerAsignaciones(id);
            var cultura = new CultureInfo("es-ES");

            var dto = new CalendarioServicioDTO
            {
                Id             = calendario.ID,
                IdCulto        = calendario.id_culto,
                NombreCulto    = calendario.nombre_culto ?? "",
                TipoCalendario = calendario.tipo_calendario,
                Periodicidad   = calendario.periodicidad,
                FechaInicio    = calendario.fecha_inicio,
                FechaFin       = calendario.fecha_fin,
                // El orden de los roles es el de guardado, que es el de los requerimientos
                Roles          = asignaciones.Select(a => a.rol_nombre).Distinct().ToList()
            };
            foreach (var a in asignaciones.Where(a => a.ID_rol.HasValue))
                dto.IdsRol[a.rol_nombre] = a.ID_rol!.Value;

            foreach (var grupo in asignaciones.GroupBy(a => a.fecha).OrderBy(g => g.Key))
            {
                var entrada = new EntradaCalendario
                {
                    Fecha     = grupo.Key,
                    DiaSemana = cultura.DateTimeFormat.GetDayName(grupo.Key.DayOfWeek)
                };

                foreach (var porRol in grupo.GroupBy(a => a.rol_nombre))
                {
                    var ordenadas = porRol.OrderBy(a => a.orden).ToList();
                    entrada.Asignaciones[porRol.Key] = ordenadas.Select(a => a.nombre_miembro).ToList();
                    entrada.IdsAsignacion[porRol.Key] = ordenadas.Select(a => a.ID).ToList();
                }

                dto.Entradas.Add(entrada);
            }

            return dto;
        }

        /// <summary>Personas que pueden cubrir el rol de una asignación concreta.</summary>
        public List<(int Id, string Nombre)> ObtenerCandidatos(int idAsignacion, int sedeId, out string error)
        {
            error = string.Empty;
            var asignacion = _cd.ObtenerAsignacion(idAsignacion);
            if (asignacion == null)
            {
                error = "Esa asignación ya no existe.";
                return new List<(int, string)>();
            }
            return Candidatos(asignacion, sedeId);
        }

        // Los huecos guardados antes del catálogo de roles no tienen ID_rol: se
        // busca el rol por su nombre.
        private List<(int Id, string Nombre)> Candidatos(CalendarioServicioAsignacion asignacion, int sedeId) =>
            asignacion.ID_rol.HasValue
                ? _cd.ObtenerCandidatosPorRol(asignacion.ID_rol.Value)
                : _cd.ObtenerCandidatosPorNombreRol(sedeId, asignacion.rol_nombre);

        /// <summary>
        /// Sustituye a quien sirve en una asignación. idMiembro 0 deja el hueco libre.
        /// </summary>
        public bool CambiarServidor(int idAsignacion, int idMiembro, int sedeId, int? idUsuario,
                                    out string mensaje)
        {
            mensaje = string.Empty;
            var asignacion = _cd.ObtenerAsignacion(idAsignacion);
            if (asignacion == null)
            {
                mensaje = "Esa asignación ya no existe.";
                return false;
            }

            var calendario = _cd.ObtenerGuardado(asignacion.ID_calendario);
            if (calendario == null || (sedeId != Sedes.TodasLasSedes && calendario.ID_sede != sedeId))
            {
                mensaje = "Ese calendario es de otra sede.";
                return false;
            }

            if (idMiembro <= 0)
                return _cd.CambiarServidor(idAsignacion, null, string.Empty, idUsuario, out mensaje);

            // El nombre sale de la lista de candidatos del rol: así no se puede colocar
            // a alguien que no sirve en ese ministerio ni escribir un nombre cualquiera.
            var candidato = Candidatos(asignacion, sedeId).FirstOrDefault(c => c.Id == idMiembro);
            if (candidato.Id == 0)
            {
                mensaje = "Esa persona no sirve en ese rol.";
                return false;
            }

            return _cd.CambiarServidor(idAsignacion, candidato.Id, candidato.Nombre, idUsuario, out mensaje);
        }

        public bool Eliminar(int id, int sedeId, out string mensaje)
        {
            mensaje = string.Empty;
            var calendario = _cd.ObtenerGuardado(id);
            if (calendario == null)
            {
                mensaje = "Calendario no encontrado.";
                return false;
            }
            if (sedeId != Sedes.TodasLasSedes && calendario.ID_sede != sedeId)
            {
                mensaje = "Ese calendario es de otra sede.";
                return false;
            }
            return _cd.Eliminar(id, out mensaje);
        }

        #endregion Calendarios guardados

        // ────────────────────────────────────────────────────────────
        private static List<DateTime> CalcularFechas(int diaSemana, DateTime fechaInicio, string periodicidad)
        {
            DayOfWeek[] map =
            {
                DayOfWeek.Sunday,    // índice 0 (no usado)
                DayOfWeek.Monday,    // 1
                DayOfWeek.Tuesday,   // 2
                DayOfWeek.Wednesday, // 3
                DayOfWeek.Thursday,  // 4
                DayOfWeek.Friday,    // 5
                DayOfWeek.Saturday,  // 6
                DayOfWeek.Sunday     // 7
            };

            var targetDow = (diaSemana >= 1 && diaSemana <= 7)
                ? map[diaSemana]
                : DayOfWeek.Sunday;

            var start = fechaInicio.Date;
            while (start.DayOfWeek != targetDow)
                start = start.AddDays(1);

            // Semanal es UNA semana: antes cubría cuatro, que es justo lo que ya hace
            // el mensual, y no servía para cubrir una sola semana suelta.
            DateTime end = periodicidad.ToLowerInvariant() switch
            {
                "semanal"    => start.AddDays(6),
                "trimestral" => start.AddMonths(3).AddDays(-1),
                _            => start.AddMonths(1).AddDays(-1) // mensual
            };

            var fechas = new List<DateTime>();
            var current = start;
            while (current <= end)
            {
                fechas.Add(current);
                current = current.AddDays(7);
            }
            return fechas;
        }
    }
}
