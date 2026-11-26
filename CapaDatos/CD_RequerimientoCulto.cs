using CapaEntidad;
using Microsoft.EntityFrameworkCore;

namespace CapaDatos
{
    public class CD_RequerimientoCulto
    {
        private readonly AppDbContext _context;
        private readonly CD_RolServicio _cdRoles;

        public CD_RequerimientoCulto(AppDbContext context, CD_RolServicio cdRoles)
        {
            _context = context;
            _cdRoles = cdRoles;
        }

        /// <summary>Roles que pide un culto, con su ámbito y cuántas personas los tienen.</summary>
        public List<RequerimientoCultoDTO> ListarPorCulto(int idCulto, int sedeId)
        {
            try
            {
                var reqs = _context.RequerimientosCulto.AsNoTracking()
                    .Where(r => r.id_culto == idCulto)
                    .ToList();

                var roles = _cdRoles.Listar(sedeId)
                    .ToDictionary(r => r.id);

                return reqs
                    .Select(q =>
                    {
                        // Un rol de otra sede o borrado cuenta como sin vincular.
                        RolServicioDTO? rol = q.id_rol.HasValue && roles.TryGetValue(q.id_rol.Value, out var r) ? r : null;
                        return new RequerimientoCultoDTO
                        {
                            id_req = q.id_req,
                            id_culto = q.id_culto,
                            id_bloque = q.id_bloque,
                            id_rol = rol?.id,
                            rol_nombre = rol?.nombre ?? q.rol_nombre ?? "",
                            nombre_ambito = rol?.nombre_ambito ?? "",
                            tipo_calendario = rol?.tipo_calendario,
                            cantidad = q.cantidad,
                            personas = rol?.personas ?? 0
                        };
                    })
                    .OrderBy(q => q.id_bloque)
                    .ThenBy(q => q.rol_nombre)
                    .ToList();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"CD_RequerimientoCulto.ListarPorCulto: {ErrorHelper.Mensaje(ex)}");
                return new List<RequerimientoCultoDTO>();
            }
        }

        public RequerimientoCulto? Obtener(int id) =>
            _context.RequerimientosCulto.AsNoTracking().FirstOrDefault(r => r.id_req == id);

        /// <summary>¿El culto ya pide este rol en ese bloque (o en general)?</summary>
        public bool Existe(int idCulto, int? idBloque, int idRol, int idExcluir) =>
            _context.RequerimientosCulto.Any(r => r.id_culto == idCulto && r.id_bloque == idBloque
                                                  && r.id_rol == idRol && r.id_req != idExcluir);

        public bool Registrar(RequerimientoCulto obj, out string mensaje)
        {
            mensaje = string.Empty;
            try
            {
                _context.RequerimientosCulto.Add(obj);
                _context.SaveChanges();
                mensaje = "Rol registrado correctamente.";
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"CD_RequerimientoCulto.Registrar: {ErrorHelper.Mensaje(ex)}");
                mensaje = $"Error al registrar: {ErrorHelper.Mensaje(ex)}";
                return false;
            }
        }

        public bool Editar(RequerimientoCulto obj, out string mensaje)
        {
            mensaje = string.Empty;
            try
            {
                var existente = _context.RequerimientosCulto.Find(obj.id_req);
                if (existente == null)
                {
                    mensaje = "Requerimiento no encontrado.";
                    return false;
                }
                existente.id_rol = obj.id_rol;
                existente.rol_nombre = obj.rol_nombre;
                existente.cantidad = obj.cantidad;
                existente.id_bloque = obj.id_bloque;
                _context.SaveChanges();
                mensaje = "Rol actualizado correctamente.";
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"CD_RequerimientoCulto.Editar: {ErrorHelper.Mensaje(ex)}");
                mensaje = $"Error al editar: {ErrorHelper.Mensaje(ex)}";
                return false;
            }
        }

        public bool Eliminar(int id, out string mensaje)
        {
            mensaje = string.Empty;
            try
            {
                var obj = _context.RequerimientosCulto.Find(id);
                if (obj == null) { mensaje = "Requerimiento no encontrado."; return false; }
                _context.RequerimientosCulto.Remove(obj);
                _context.SaveChanges();
                mensaje = "Rol eliminado correctamente.";
                return true;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"CD_RequerimientoCulto.Eliminar: {ErrorHelper.Mensaje(ex)}");
                mensaje = $"Error al eliminar: {ErrorHelper.Mensaje(ex)}";
                return false;
            }
        }
    }
}
