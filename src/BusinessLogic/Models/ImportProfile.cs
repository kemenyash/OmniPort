namespace BusinessLogic.Models
{
    public class ImportProfile
    {
        public int Id { get; set; }
        public string? ProfileName { get; set; }
        public ImportTemplate? Template { get; set; }
        public required List<FieldMapping> Mappings { get; set; }
        public bool NestedOutput { get; set; }
    }
}
