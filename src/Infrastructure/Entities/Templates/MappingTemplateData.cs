using Infrastructure;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

[Table("template_mapping")]
public class MappingTemplateData
{
    [Key]
    [Column("id")]
    public int Id { get; set; }

    [Required, Column("name")]
    public required string Name { get; set; }

    [Required, Column("source_template_id")]
    public int SourceTemplateId { get; set; }

    [Required, Column("target_template_id")]
    public int TargetTemplateId { get; set; }

    [Column("nested_output")]
    public bool NestedOutput { get; set; }

    [ForeignKey(nameof(SourceTemplateId))]
    [InverseProperty(nameof(BasicTemplateData.AsSourceMappings))]
    public BasicTemplateData SourceTemplate { get; set; } = null!;

    [ForeignKey(nameof(TargetTemplateId))]
    [InverseProperty(nameof(BasicTemplateData.AsTargetMappings))]
    public BasicTemplateData TargetTemplate { get; set; } = null!;

    public ICollection<MappingFieldData> MappingFields { get; set; } = new List<MappingFieldData>();
    public ICollection<FileConversionHistoryData> FileConversions { get; set; } = new List<FileConversionHistoryData>();
    public ICollection<UrlConversionHistoryData> UrlConversions { get; set; } = new List<UrlConversionHistoryData>();
}
