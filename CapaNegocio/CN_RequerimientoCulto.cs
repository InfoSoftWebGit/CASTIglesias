using CapaDatos;
using CapaEntidad;

namespace CapaNegocio
{
    public class CN_RequerimientoCulto
    {
        private readonly CD_RequerimientoCulto _capaDatos;
        private readonly CD_RolServicio _cdRoles;

        public CN_RequerimientoCulto(CD_RequerimientoCulto capaDatos, CD_RolServicio cdRoles)
        {
            _capaDatos = capaDatos;
            _cdRoles = cdRoles;
        }

        public List<RequerimientoCultoDTO> ListarPorCulto(int idCulto, int sedeID)
            => _capaDatos.ListarPorCulto(idCulto, sedeID);

        public bool Registrar(RequerimientoCulto obj, int sedeID, out string mensaje)
        {
            obj.id_sede = sedeID;
            if (!Validar(obj, sedeID, out mensaje)) return false;
            return _capaDatos.Registrar(obj, out mensaje);
        }

        public bool Editar(RequerimientoCulto obj, int sedeID, out string mensaje)
        {
            obj.id_sede = sedeID;
            if (!Validar(obj, sedeID, out mensaje)) return false;
            return _capaDatos.Editar(obj, out mensaje);
        }

        private bool Validar(RequerimientoCulto obj, int sedeID, out string mensaje)
        {
            mensaje = string.Empty;

            if (obj.id_rol is not > 0)
            {
                mensaje = "Elige un rol de la lista.";
                return false;
            }
            var rol = _cdRoles.Obtener(obj.id_rol.Value);
            if (rol == null || (sedeID != Sedes.TodasLasSedes && rol.ID_sede != sedeID))
            {
                mensaje = "Ese rol no existe.";
                return false;
            }
            if (!rol.Activo)
            {
                mensaje = "Ese rol está desactivado. Actívalo en Ajustes → Roles.";
                return false;
            }
            if (obj.cantidad < 1)
            {
                mensaje = "La cantidad debe ser al menos 1.";
                return false;
            }
            if (_capaDatos.Existe(obj.id_culto, obj.id_bloque, rol.ID, obj.id_req))
            {
                mensaje = $"El culto ya pide \"{rol.Nombre}\" aquí. Cambia la cantidad de esa fila.";
                return false;
            }

            // Copia del nombre: sirve para volver atrás y para el calendario guardado.
            obj.rol_nombre = rol.Nombre;
            return true;
        }

        public bool Eliminar(int id, out string mensaje)
            => _capaDatos.Eliminar(id, out mensaje);
    }
}
