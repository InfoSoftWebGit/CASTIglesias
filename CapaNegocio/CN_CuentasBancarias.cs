using CapaDatos;
using CapaEntidad;

namespace CapaNegocio
{
    /// <summary>
    /// Reglas de las cuentas bancarias del módulo básico (ver CuentaBancaria).
    /// </summary>
    public class CN_CuentasBancarias
    {
        private readonly CD_CuentasBancarias _cd;

        public CN_CuentasBancarias(CD_CuentasBancarias cd) { _cd = cd; }

        public List<CuentaBancariaDTO> ListarDeIglesia(int sedeID, bool soloActivas = false) =>
            _cd.ListarDeIglesia(sedeID, soloActivas);

        public List<CuentaBancariaDTO> ListarDeMiembros(int sedeID) => _cd.ListarDeMiembros(sedeID);

        public CuentaBancariaDTO? ObtenerDeMiembro(int idMiembro) => _cd.ObtenerDeMiembro(idMiembro);

        public Dictionary<int, CuentaBancariaDTO> ObtenerVarias(IEnumerable<int> ids) => _cd.ObtenerVarias(ids);

        /// <summary>
        /// Normaliza y valida un IBAN. Devuelve null y el mensaje si no es válido.
        /// </summary>
        public static string? ValidarIban(string? iban, out string mensaje)
        {
            mensaje = string.Empty;
            var normalizado = Iban.Normalizar(iban);
            if (normalizado.Length == 0) { mensaje = "El IBAN es obligatorio."; return null; }
            if (!Iban.EsValido(normalizado))
            {
                mensaje = "El IBAN no es válido. Revisa que esté completo y bien escrito.";
                return null;
            }
            return normalizado;
        }

        /// <summary>Si la sede del usuario puede tocar la cuenta (las comunes las puede cualquier sede).</summary>
        private static bool PuedeGestionar(CuentaBancaria cuenta, int sedeID) =>
            sedeID == 1000 || cuenta.ID_sede == null || cuenta.ID_sede == sedeID;

        /// <summary>Crea o edita una cuenta de la iglesia.</summary>
        /// <param name="soloEstaSede">true = solo para la sede del usuario; false = común a todas.</param>
        public int Guardar(CuentaBancaria cuenta, string? iban, bool soloEstaSede, int sedeID, out string mensaje)
        {
            cuenta.Alias = cuenta.Alias?.Trim();
            cuenta.Titular = cuenta.Titular?.Trim();
            cuenta.Banco = string.IsNullOrWhiteSpace(cuenta.Banco) ? null : cuenta.Banco.Trim();
            cuenta.Observaciones = string.IsNullOrWhiteSpace(cuenta.Observaciones) ? null : cuenta.Observaciones.Trim();
            cuenta.BIC = Iban.Normalizar(cuenta.BIC);
            if (cuenta.BIC.Length == 0) cuenta.BIC = null;

            if (string.IsNullOrWhiteSpace(cuenta.Alias)) { mensaje = "Pon un nombre a la cuenta (por ejemplo, Cuenta principal)."; return 0; }
            if (string.IsNullOrWhiteSpace(cuenta.Titular)) { mensaje = "El titular de la cuenta es obligatorio."; return 0; }
            if (cuenta.BIC != null && cuenta.BIC.Length != 8 && cuenta.BIC.Length != 11)
            {
                mensaje = "El BIC/SWIFT debe tener 8 u 11 caracteres.";
                return 0;
            }

            var ibanValido = ValidarIban(iban, out mensaje);
            if (ibanValido == null) return 0;

            // El administrador global no tiene sede propia: sus cuentas son comunes
            cuenta.ID_sede = soloEstaSede && sedeID != 1000 ? sedeID : null;
            cuenta.ID_miembro = null;

            if (cuenta.ID == 0)
                return _cd.Registrar(cuenta, ibanValido, out mensaje);

            var actual = _cd.Obtener(cuenta.ID);
            if (actual == null || actual.ID_miembro != null) { mensaje = "Cuenta bancaria no encontrada."; return 0; }
            if (!PuedeGestionar(actual, sedeID)) { mensaje = "Acción denegada. La cuenta pertenece a otra sede."; return 0; }

            return _cd.Editar(cuenta, ibanValido, out mensaje) ? cuenta.ID : 0;
        }

        /// <summary>Guarda (crea o cambia) el IBAN de la cuenta propia de un miembro.</summary>
        public int GuardarDeMiembro(int idMiembro, string? iban, out string mensaje)
        {
            if (idMiembro <= 0) { mensaje = "Debes seleccionar el miembro."; return 0; }

            var ibanValido = ValidarIban(iban, out mensaje);
            if (ibanValido == null) return 0;

            return _cd.GuardarDeMiembro(idMiembro, ibanValido, out mensaje);
        }

        public bool Eliminar(int id, int sedeID, out string mensaje)
        {
            var cuenta = _cd.Obtener(id);
            if (cuenta == null) { mensaje = "Cuenta bancaria no encontrada."; return false; }
            if (!PuedeGestionar(cuenta, sedeID)) { mensaje = "Acción denegada. La cuenta pertenece a otra sede."; return false; }

            if (_cd.EstaEnUso(id))
            {
                mensaje = cuenta.ID_miembro == null
                    ? "La cuenta tiene gastos asociados y no se puede eliminar. Desactívala para que no se pueda elegir en gastos nuevos."
                    : "Este IBAN tiene gastos asociados y no se puede eliminar. Puedes cambiarlo por otro.";
                return false;
            }

            return _cd.Eliminar(id, out mensaje);
        }

        /// <summary>
        /// Comprueba que una cuenta elegida para un gasto pagado con la cuenta de la
        /// iglesia existe, es de la iglesia y está al alcance de la sede.
        /// </summary>
        public bool EsCuentaDeIglesiaValida(int id, int sedeID)
        {
            var cuenta = _cd.Obtener(id);
            return cuenta != null && cuenta.ID_miembro == null && PuedeGestionar(cuenta, sedeID);
        }
    }
}
