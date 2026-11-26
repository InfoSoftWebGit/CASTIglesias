using CapaEntidad;
using Microsoft.EntityFrameworkCore;

namespace CapaDatos
{
    /// <summary>
    /// Cuentas bancarias del módulo básico: las de la iglesia y las cuentas
    /// propias de los miembros (IBAN para devolverles un gasto).
    /// </summary>
    /// <remarks>
    /// El IBAN se guarda cifrado. Esta capa es la única que lo cifra y descifra,
    /// así que el resto del programa lo maneja como texto normal.
    /// </remarks>
    public class CD_CuentasBancarias
    {
        private readonly AppDbContext _context;
        private readonly ICifradoCampos _cifrado;

        public CD_CuentasBancarias(AppDbContext context, ICifradoCampos cifrado)
        {
            _context = context;
            _cifrado = cifrado;
        }

        private CuentaBancariaDTO ADto(CuentaBancaria c, string? nombreMiembro = null) => new()
        {
            ID = c.ID,
            ID_sede = c.ID_sede,
            ID_miembro = c.ID_miembro,
            nombre_miembro = nombreMiembro,
            Alias = c.Alias,
            Titular = c.Titular,
            Banco = c.Banco,
            IBAN = _cifrado.Descifrar(c.IBAN_cifrado),
            IBAN_final = c.IBAN_final,
            BIC = c.BIC,
            Observaciones = c.Observaciones,
            Activa = c.Activa
        };

        /// <summary>
        /// Cuentas de la iglesia visibles desde una sede: las comunes y las de
        /// esa sede (1000 = todas).
        /// </summary>
        public List<CuentaBancariaDTO> ListarDeIglesia(int sedeID, bool soloActivas)
        {
            return _context.CuentasBancarias.AsNoTracking()
                .Where(c => c.ID_miembro == null)
                .Where(c => sedeID == 1000 || c.ID_sede == null || c.ID_sede == sedeID)
                .Where(c => !soloActivas || c.Activa)
                .OrderBy(c => c.Alias)
                .AsEnumerable()
                .Select(c => ADto(c))
                .ToList();
        }

        /// <summary>Cuentas propias de miembros (de la sede indicada; 1000 = todas).</summary>
        public List<CuentaBancariaDTO> ListarDeMiembros(int sedeID)
        {
            var filas = (from c in _context.CuentasBancarias.AsNoTracking()
                         join m in _context.Miembros.AsNoTracking() on c.ID_miembro equals m.id_miembro
                         where sedeID == 1000 || m.id_sede == sedeID
                         orderby m.nombre_miembro, m.apellidos_miembro
                         select new { c, nombre = m.nombre_miembro + " " + m.apellidos_miembro })
                        .ToList();

            return filas.Select(f => ADto(f.c, f.nombre)).ToList();
        }

        public CuentaBancaria? Obtener(int id) =>
            _context.CuentasBancarias.AsNoTracking().FirstOrDefault(c => c.ID == id);

        public CuentaBancariaDTO? ObtenerDeMiembro(int idMiembro)
        {
            var c = _context.CuentasBancarias.AsNoTracking().FirstOrDefault(x => x.ID_miembro == idMiembro);
            return c == null ? null : ADto(c);
        }

        /// <summary>Cuentas por ID, ya descifradas, para pintar gastos y líneas de pago.</summary>
        public Dictionary<int, CuentaBancariaDTO> ObtenerVarias(IEnumerable<int> ids)
        {
            var lista = ids.Distinct().ToList();
            if (lista.Count == 0) return new();

            return _context.CuentasBancarias.AsNoTracking()
                .Where(c => lista.Contains(c.ID))
                .AsEnumerable()
                .ToDictionary(c => c.ID, c => ADto(c));
        }

        public bool EstaEnUso(int id) =>
            _context.Gastos.Any(g => g.id_cuenta_bancaria == id)
            || _context.DetallePagos.Any(d => d.id_cuenta_bancaria == id);

        /// <param name="iban">IBAN ya normalizado y validado (CN_CuentasBancarias).</param>
        public int Registrar(CuentaBancaria cuenta, string iban, out string mensaje)
        {
            mensaje = string.Empty;
            try
            {
                cuenta.IBAN_cifrado = _cifrado.Cifrar(iban);
                cuenta.IBAN_final = Iban.Final(iban);
                cuenta.Fecha_alta = DateTime.Now;

                _context.CuentasBancarias.Add(cuenta);
                _context.SaveChanges();
                mensaje = "Cuenta bancaria creada correctamente.";
                return cuenta.ID;
            }
            catch (Exception ex)
            {
                mensaje = "Error al crear la cuenta bancaria: " + ErrorHelper.Mensaje(ex);
                return 0;
            }
        }

        /// <param name="iban">IBAN ya normalizado y validado (CN_CuentasBancarias).</param>
        public bool Editar(CuentaBancaria cuenta, string iban, out string mensaje)
        {
            mensaje = string.Empty;
            try
            {
                var actual = _context.CuentasBancarias.FirstOrDefault(c => c.ID == cuenta.ID);
                if (actual == null) { mensaje = "Cuenta bancaria no encontrada."; return false; }

                actual.ID_sede = cuenta.ID_sede;
                actual.Alias = cuenta.Alias;
                actual.Titular = cuenta.Titular;
                actual.Banco = cuenta.Banco;
                actual.BIC = cuenta.BIC;
                actual.Observaciones = cuenta.Observaciones;
                actual.Activa = cuenta.Activa;
                actual.IBAN_cifrado = _cifrado.Cifrar(iban);
                actual.IBAN_final = Iban.Final(iban);

                _context.SaveChanges();
                mensaje = "Cuenta bancaria actualizada correctamente.";
                return true;
            }
            catch (Exception ex)
            {
                mensaje = "Error al actualizar la cuenta bancaria: " + ErrorHelper.Mensaje(ex);
                return false;
            }
        }

        /// <summary>
        /// Crea o actualiza la cuenta propia de un miembro (solo IBAN) y devuelve su ID.
        /// </summary>
        /// <param name="iban">IBAN ya normalizado y validado (CN_CuentasBancarias).</param>
        public int GuardarDeMiembro(int idMiembro, string iban, out string mensaje)
        {
            mensaje = string.Empty;
            try
            {
                var actual = _context.CuentasBancarias.FirstOrDefault(c => c.ID_miembro == idMiembro);
                if (actual == null)
                {
                    actual = new CuentaBancaria
                    {
                        ID_miembro = idMiembro,
                        Activa = true,
                        Fecha_alta = DateTime.Now
                    };
                    _context.CuentasBancarias.Add(actual);
                }
                else if (_cifrado.Descifrar(actual.IBAN_cifrado) == iban)
                {
                    return actual.ID; // Sin cambios: no se vuelve a cifrar ni a guardar
                }

                actual.IBAN_cifrado = _cifrado.Cifrar(iban);
                actual.IBAN_final = Iban.Final(iban);
                _context.SaveChanges();

                mensaje = "IBAN del miembro guardado correctamente.";
                return actual.ID;
            }
            catch (Exception ex)
            {
                mensaje = "Error al guardar el IBAN del miembro: " + ErrorHelper.Mensaje(ex);
                return 0;
            }
        }

        public bool Eliminar(int id, out string mensaje)
        {
            mensaje = string.Empty;
            try
            {
                var cuenta = _context.CuentasBancarias.FirstOrDefault(c => c.ID == id);
                if (cuenta == null) { mensaje = "Cuenta bancaria no encontrada."; return false; }

                _context.CuentasBancarias.Remove(cuenta);
                _context.SaveChanges();
                mensaje = "Cuenta bancaria eliminada correctamente.";
                return true;
            }
            catch (Exception ex)
            {
                mensaje = "Error al eliminar la cuenta bancaria: " + ErrorHelper.Mensaje(ex);
                return false;
            }
        }
    }
}
