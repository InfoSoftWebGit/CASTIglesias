using CapaDatos;
using CapaEntidad;

namespace CapaNegocio
{
    public class CN_Gasto
    {
        private readonly CD_Gasto _cd;
        private readonly CN_CuentasBancarias _cuentas;

        public CN_Gasto(CD_Gasto cd, CN_CuentasBancarias cuentas)
        {
            _cd = cd;
            _cuentas = cuentas;
        }

        // ── GASTOS (cabecera) ──────────────────────────────────────────────

        public List<GastoDTO> ListarGastos(int sedeID)
        {
            var lista = _cd.ListarGastos(sedeID);
            var cuentas = _cuentas.ObtenerVarias(lista.Where(g => g.id_cuenta_bancaria.HasValue)
                                                      .Select(g => g.id_cuenta_bancaria!.Value));
            foreach (var g in lista)
            {
                if (g.id_cuenta_bancaria.HasValue && cuentas.TryGetValue(g.id_cuenta_bancaria.Value, out var c))
                {
                    g.cuenta_descripcion = c.Descripcion;
                    g.cuenta_iban = c.IBAN_formateado;
                }
            }
            return lista;
        }

        /// <param name="ibanMiembro">
        /// Con "Cuenta Propia", IBAN del miembro al que hay que devolver el dinero.
        /// Se guarda en su cuenta propia para los siguientes gastos.
        /// </param>
        public int IngresarGasto(Gasto obj, string? ibanMiembro, int sedeID, out string mensaje)
        {
            mensaje = string.Empty;

            if (obj.cantidad <= 0) { mensaje = "La cantidad debe ser mayor que cero."; return 0; }
            if (string.IsNullOrWhiteSpace(obj.razon)) { mensaje = "La razón del gasto no puede estar vacía."; return 0; }
            if (obj.id_miembro <= 0) { mensaje = "Debes seleccionar el miembro que registra el gasto."; return 0; }
            if (obj.fecha_gasto == null) { mensaje = "La fecha del gasto es obligatoria."; return 0; }

            var cuenta = ResolverCuenta(obj.tipo_cuenta, obj.id_miembro, obj.id_cuenta_bancaria, ibanMiembro, sedeID, out mensaje);
            if (cuenta.error) return 0;
            obj.tipo_cuenta = cuenta.tipo;
            obj.id_cuenta_bancaria = cuenta.id;
            if (obj.tipo_cuenta != TiposCuentaGasto.Propia) obj.devuelto = "No";

            obj.id_sede = sedeID;
            return _cd.IngresarGasto(obj, out mensaje);
        }

        public bool EditarGasto(Gasto obj, string? ibanMiembro, int sedeID, out string mensaje)
        {
            mensaje = string.Empty;

            if (obj.cantidad <= 0) { mensaje = "La cantidad debe ser mayor que cero."; return false; }
            if (string.IsNullOrWhiteSpace(obj.razon)) { mensaje = "La razón del gasto no puede estar vacía."; return false; }
            if (obj.id_miembro <= 0) { mensaje = "Debes seleccionar el miembro que registra el gasto."; return false; }

            var cuenta = ResolverCuenta(obj.tipo_cuenta, obj.id_miembro, obj.id_cuenta_bancaria, ibanMiembro, sedeID, out mensaje);
            if (cuenta.error) return false;
            obj.tipo_cuenta = cuenta.tipo;
            obj.id_cuenta_bancaria = cuenta.id;
            if (obj.tipo_cuenta != TiposCuentaGasto.Propia) obj.devuelto = "No";

            obj.id_sede = sedeID;
            return _cd.EditarGasto(obj, out mensaje);
        }

        public bool EliminarGasto(int id, int sedeID, out string mensaje) =>
            _cd.EliminarGasto(id, sedeID, out mensaje);

        /// <summary>
        /// Decide la cuenta bancaria de un gasto o línea según cómo se pagó.
        /// </summary>
        /// <remarks>
        /// - Cuenta Congregacional: la cuenta de la iglesia elegida (opcional), que
        ///   debe ser de la iglesia y estar al alcance de la sede.
        /// - Cuenta Propia: la cuenta propia del miembro. Si llega un IBAN, se crea o
        ///   actualiza; si no, se usa la que ya tuviera (o ninguna).
        /// </remarks>
        private (bool error, string tipo, int? id) ResolverCuenta(
            string? tipoCuenta, int idMiembro, int? idCuenta, string? ibanMiembro, int sedeID, out string mensaje)
        {
            mensaje = string.Empty;

            if (tipoCuenta == TiposCuentaGasto.Propia)
            {
                if (!string.IsNullOrWhiteSpace(ibanMiembro))
                {
                    int id = _cuentas.GuardarDeMiembro(idMiembro, ibanMiembro, out mensaje);
                    return id == 0 ? (true, TiposCuentaGasto.Propia, null) : (false, TiposCuentaGasto.Propia, id);
                }
                return (false, TiposCuentaGasto.Propia, _cuentas.ObtenerDeMiembro(idMiembro)?.ID);
            }

            if (idCuenta is > 0)
            {
                if (!_cuentas.EsCuentaDeIglesiaValida(idCuenta.Value, sedeID))
                {
                    mensaje = "La cuenta bancaria elegida no existe o no pertenece a tu sede.";
                    return (true, TiposCuentaGasto.Congregacional, null);
                }
                return (false, TiposCuentaGasto.Congregacional, idCuenta);
            }
            return (false, TiposCuentaGasto.Congregacional, null);
        }

        // ── DETALLE DE PAGO ────────────────────────────────────────────────

        public List<DetallePagoDTO> ListarDetallePagos(int sedeID)
        {
            var lista = _cd.ListarDetallePagos(sedeID);
            var cuentas = _cuentas.ObtenerVarias(lista.Where(d => d.id_cuenta_bancaria.HasValue)
                                                      .Select(d => d.id_cuenta_bancaria!.Value));
            foreach (var d in lista)
            {
                if (d.id_cuenta_bancaria.HasValue && cuentas.TryGetValue(d.id_cuenta_bancaria.Value, out var c))
                {
                    d.cuenta_descripcion = c.Descripcion;
                    d.cuenta_iban = c.IBAN_formateado;
                }
            }
            return lista;
        }

        public int IngresarDetallePago(DetallePago obj, string? ibanMiembro, int sedeID, out string mensaje)
        {
            mensaje = string.Empty;

            if (obj.numero_pago <= 0) { mensaje = "El número de pago es obligatorio."; return 0; }
            if (obj.cantidad <= 0) { mensaje = "La cantidad debe ser mayor que cero."; return 0; }
            if (string.IsNullOrWhiteSpace(obj.razon)) { mensaje = "La razón no puede estar vacía."; return 0; }
            if (obj.id_miembro <= 0) { mensaje = "Debes seleccionar el miembro."; return 0; }
            if (obj.fecha == null) { mensaje = "La fecha es obligatoria."; return 0; }

            var cuenta = ResolverCuenta(obj.tipo_cuenta, obj.id_miembro, obj.id_cuenta_bancaria, ibanMiembro, sedeID, out mensaje);
            if (cuenta.error) return 0;
            obj.tipo_cuenta = cuenta.tipo;
            obj.id_cuenta_bancaria = cuenta.id;
            if (obj.tipo_cuenta != TiposCuentaGasto.Propia) obj.devuelto = "No";

            obj.id_sede = sedeID;
            return _cd.IngresarDetallePago(obj, out mensaje);
        }

        public bool EditarDetallePago(DetallePago obj, string? ibanMiembro, int sedeID, out string mensaje)
        {
            mensaje = string.Empty;

            if (obj.numero_pago <= 0) { mensaje = "El número de pago es obligatorio."; return false; }
            if (obj.cantidad <= 0) { mensaje = "La cantidad debe ser mayor que cero."; return false; }
            if (string.IsNullOrWhiteSpace(obj.razon)) { mensaje = "La razón no puede estar vacía."; return false; }
            if (obj.id_miembro <= 0) { mensaje = "Debes seleccionar el miembro."; return false; }

            var cuenta = ResolverCuenta(obj.tipo_cuenta, obj.id_miembro, obj.id_cuenta_bancaria, ibanMiembro, sedeID, out mensaje);
            if (cuenta.error) return false;
            obj.tipo_cuenta = cuenta.tipo;
            obj.id_cuenta_bancaria = cuenta.id;
            if (obj.tipo_cuenta != TiposCuentaGasto.Propia) obj.devuelto = "No";

            obj.id_sede = sedeID;
            return _cd.EditarDetallePago(obj, out mensaje);
        }

        public bool EliminarDetallePago(int id, int sedeID, out string mensaje) =>
            _cd.EliminarDetallePago(id, sedeID, out mensaje);
    }
}
