using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CapaEntidad
{
    /// <summary>
    /// Cuenta bancaria del módulo básico de Finanzas (tabla <c>cuentas_bancarias</c>).
    /// </summary>
    /// <remarks>
    /// Sirve para dos cosas:
    /// - Cuenta de la iglesia (<see cref="ID_miembro"/> nulo): de dónde sale el
    ///   dinero de un gasto pagado con "Cuenta Congregacional".
    /// - Cuenta propia de un miembro: el IBAN al que se le devuelve lo que
    ///   adelantó en un gasto pagado con "Cuenta Propia". Solo hace falta el IBAN.
    ///
    /// No confundir con las cuentas de tesorería del área financiera
    /// (<c>treasury_accounts</c>), que van ligadas a la contabilidad.
    ///
    /// El IBAN se guarda cifrado; solo CD_CuentasBancarias lo cifra y descifra.
    /// </remarks>
    [Table("cuentas_bancarias")]
    public class CuentaBancaria : ITieneIglesia
    {
        // Iglesia dueña del registro. La rellena AppDbContext al guardar y alimenta
        // el filtro global por iglesia (ver ITieneIglesia).
        public int ID_iglesia { get; set; }

        [Key]
        public int ID { get; set; }

        /// <summary>Sede de la cuenta; nulo = común a todas las sedes.</summary>
        public int? ID_sede { get; set; }

        /// <summary>Nulo = cuenta de la iglesia; si no, cuenta propia de ese miembro.</summary>
        public int? ID_miembro { get; set; }

        public string? Alias { get; set; }
        public string? Titular { get; set; }
        public string? Banco { get; set; }
        public byte[]? IBAN_cifrado { get; set; }

        /// <summary>Últimos 4 caracteres del IBAN en claro, por si el cifrado deja de leerse.</summary>
        public string? IBAN_final { get; set; }

        public string? BIC { get; set; }
        public string? Observaciones { get; set; }
        public bool Activa { get; set; } = true;
        public DateTime Fecha_alta { get; set; }
    }

    /// <summary>Cuenta bancaria con el IBAN ya descifrado, para pantallas y formularios.</summary>
    public class CuentaBancariaDTO
    {
        public int ID { get; set; }
        public int? ID_sede { get; set; }
        public string? nombre_sede { get; set; }
        public int? ID_miembro { get; set; }
        public string? nombre_miembro { get; set; }
        public string? Alias { get; set; }
        public string? Titular { get; set; }
        public string? Banco { get; set; }

        /// <summary>IBAN sin espacios. Vacío si no se pudo descifrar.</summary>
        public string? IBAN { get; set; }

        public string? IBAN_final { get; set; }
        public string? BIC { get; set; }
        public string? Observaciones { get; set; }
        public bool Activa { get; set; }

        /// <summary>IBAN en grupos de cuatro, o "···· 1234" si no se pudo descifrar.</summary>
        public string IBAN_formateado => Iban.Mostrar(IBAN, IBAN_final);

        /// <summary>Texto corto para listas y desplegables: "Alias · ES12 ···· 1234".</summary>
        public string Descripcion => string.IsNullOrWhiteSpace(Alias)
            ? Iban.Abreviado(IBAN, IBAN_final)
            : $"{Alias} · {Iban.Abreviado(IBAN, IBAN_final)}";
    }

    /// <summary>Utilidades de IBAN: normalizar, validar (ISO 13616, módulo 97) y mostrar.</summary>
    public static class Iban
    {
        /// <summary>Quita espacios y guiones y pasa a mayúsculas.</summary>
        public static string Normalizar(string? iban) =>
            new string((iban ?? string.Empty).Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

        /// <summary>Comprueba formato y dígitos de control de un IBAN ya normalizado.</summary>
        public static bool EsValido(string iban)
        {
            if (iban.Length < 15 || iban.Length > 34) return false;
            if (!char.IsLetter(iban[0]) || !char.IsLetter(iban[1])) return false;
            if (!char.IsDigit(iban[2]) || !char.IsDigit(iban[3])) return false;
            if (iban.StartsWith("ES") && iban.Length != 24) return false;

            // Los 4 primeros al final, letras a números (A=10 … Z=35) y resto de dividir entre 97
            var reordenado = iban[4..] + iban[..4];
            int resto = 0;
            foreach (var c in reordenado)
            {
                int valor;
                if (char.IsDigit(c)) valor = c - '0';
                else if (c >= 'A' && c <= 'Z') valor = c - 'A' + 10;
                else return false;

                resto = valor >= 10 ? (resto * 100 + valor) % 97 : (resto * 10 + valor) % 97;
            }
            return resto == 1;
        }

        public static string? Final(string iban) => iban.Length >= 4 ? iban[^4..] : null;

        /// <summary>"ES12 3456 7890 …" o "···· 1234" si solo se conoce el final.</summary>
        public static string Mostrar(string? iban, string? final)
        {
            if (!string.IsNullOrEmpty(iban))
                return string.Join(" ", Enumerable.Range(0, (iban.Length + 3) / 4)
                    .Select(i => iban.Substring(i * 4, Math.Min(4, iban.Length - i * 4))));
            return string.IsNullOrEmpty(final) ? string.Empty : "···· " + final;
        }

        /// <summary>"ES12 ···· 1234": suficiente para reconocer la cuenta en una lista.</summary>
        public static string Abreviado(string? iban, string? final)
        {
            if (!string.IsNullOrEmpty(iban) && iban.Length >= 8)
                return $"{iban[..4]} ···· {iban[^4..]}";
            return string.IsNullOrEmpty(final) ? string.Empty : "···· " + final;
        }
    }
}
