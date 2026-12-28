using BusinessLogic.Enums;

namespace BusinessLogic.Models
{
    public class FieldMapping
    {
        public required string SourceField { get; set; }
        public FieldDataType? SourceType { get; set; }
        public required string TargetField { get; set; }
        public FieldDataType TargetType { get; set; }
        public string? DateFormat { get; set; }
        [System.Text.Json.Serialization.JsonIgnore]
        public Func<object?, object?>? CustomTransform { get; set; }
    }
}
