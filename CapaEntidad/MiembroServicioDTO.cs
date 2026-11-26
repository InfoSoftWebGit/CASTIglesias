namespace CapaEntidad
{
    /// <summary>
    /// Un miembro de un ministerio con los roles que tiene en él (puede tener varios).
    /// </summary>
    public class MiembroServicioDTO
    {
        public int id_miembro { get; set; }
        public int numero_miembro { get; set; }
        public string? nombre_miembro { get; set; }
        public string? apellidos_miembro { get; set; }
        public int id_ministerio { get; set; }
        public List<int> ids_roles { get; set; } = new();
        public List<string> roles { get; set; } = new();
    }
}
