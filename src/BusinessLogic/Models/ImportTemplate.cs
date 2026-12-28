using BusinessLogic.Enums;

namespace BusinessLogic.Models
{
    public class ImportTemplate
    {
        public int Id { get; set; }
        public required string TemplateName { get; set; }
        public List<string> Columns => Fields.Select(f => f.Name).ToList();
        public List<TemplateField> Fields { get; set; } = new();
        public SourceType SourceType { get; set; }
    }
}
