using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CapaEntidad
{
    [Table("gastos")]
    public class Gasto : ITieneIglesia
    {
        // Iglesia dueña del registro. La rellena AppDbContext al guardar y alimenta
        // el filtro global por iglesia (ver ITieneIglesia).
        public int ID_iglesia { get; set; }

        [Key] public int id_gasto { get; set; }
        public int id_sede { get; set; }
        public int? numero_pago { get; set; }
        public decimal cantidad { get; set; }
        public int? id_zona { get; set; }
        public string? razon { get; set; }
        public int id_miembro { get; set; }
        public string tipo_cuenta { get; set; } = TiposCuentaGasto.Congregacional;

        /// <summary>
        /// cuentas_bancarias.ID. Con "Cuenta Congregacional", la cuenta de la iglesia
        /// de la que sale el dinero; con "Cuenta Propia", la del miembro al que se le
        /// devuelve. Nulo = sin indicar.
        /// </summary>
        public int? id_cuenta_bancaria { get; set; }

        public string devuelto { get; set; } = "No";
        public DateTime? fecha_gasto { get; set; }

        public string FechaFormateada =>
            fecha_gasto.HasValue ? fecha_gasto.Value.ToString("yyyy-MM-dd") : string.Empty;
    }

    /// <summary>Valores de la columna tipo_cuenta de gastos y detalle_pago.</summary>
    public static class TiposCuentaGasto
    {
        public const string Congregacional = "Cuenta Congregacional";

        /// <summary>El miembro pagó con su dinero y hay que devolvérselo.</summary>
        public const string Propia = "Cuenta Propia";
    }

    [Table("detalle_pago")]
    public class DetallePago : ITieneIglesia
    {
        // Iglesia dueña del registro. La rellena AppDbContext al guardar y alimenta
        // el filtro global por iglesia (ver ITieneIglesia).
        public int ID_iglesia { get; set; }

        [Key] public int id_detalle { get; set; }
        public int numero_pago { get; set; }
        public int id_sede { get; set; }
        public decimal cantidad { get; set; }
        public string? razon { get; set; }
        public string tipo_cuenta { get; set; } = TiposCuentaGasto.Congregacional;

        /// <summary>cuentas_bancarias.ID (ver Gasto.id_cuenta_bancaria).</summary>
        public int? id_cuenta_bancaria { get; set; }

        public string devuelto { get; set; } = "No";
        public DateTime? fecha { get; set; }
        public int id_miembro { get; set; }

        public string FechaFormateada =>
            fecha.HasValue ? fecha.Value.ToString("yyyy-MM-dd") : string.Empty;
    }

    public class GastoDTO
    {
        public int id_gasto { get; set; }
        public int? numero_pago { get; set; }
        public decimal cantidad { get; set; }
        public int? id_zona { get; set; }
        public string? nombre_zona { get; set; }
        public string? razon { get; set; }
        public int id_miembro { get; set; }
        public string? nombre_miembro_completo { get; set; }
        public string? tipo_cuenta { get; set; }
        public int? id_cuenta_bancaria { get; set; }

        /// <summary>"Alias · ES12 ···· 1234" de la cuenta, para listados.</summary>
        public string? cuenta_descripcion { get; set; }

        /// <summary>IBAN completo en grupos de 4 (para hacer la transferencia).</summary>
        public string? cuenta_iban { get; set; }

        public string? devuelto { get; set; }
        public DateTime? fecha_gasto { get; set; }

        public string FechaFormateada =>
            fecha_gasto.HasValue ? fecha_gasto.Value.ToString("yyyy-MM-dd") : string.Empty;
    }

    public class DetallePagoDTO
    {
        public int id_detalle { get; set; }
        public int numero_pago { get; set; }
        public decimal cantidad { get; set; }
        public string? razon { get; set; }
        public string? tipo_cuenta { get; set; }
        public int? id_cuenta_bancaria { get; set; }
        public string? cuenta_descripcion { get; set; }
        public string? cuenta_iban { get; set; }
        public string? devuelto { get; set; }
        public DateTime? fecha { get; set; }
        public int id_miembro { get; set; }
        public string? nombre_miembro_completo { get; set; }

        public string FechaFormateada =>
            fecha.HasValue ? fecha.Value.ToString("yyyy-MM-dd") : string.Empty;
    }
}
