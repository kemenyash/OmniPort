using System.ComponentModel.DataAnnotations.Schema;

namespace Infrastructure;

[Table("mapping_version")]
public sealed class MappingVersionData
{
    [Column("id")]
    public int Id { get; set; }

    [Column("mapping_template_id")]
    public int MappingTemplateId { get; set; }

    public MappingTemplateData MappingTemplate { get; set; } = null!;

    [Column("version_number")]
    public int VersionNumber { get; set; }

    [Column("definition_json")]
    public required string DefinitionJson { get; set; }

    [Column("created_at_utc")]
    public DateTime CreatedAtUtc { get; set; }
}
