using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Infrastructure
{
    [Table("file_conversion_history")]
    public class FileConversionHistoryData
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Required, Column("converted_at")]
        public DateTime ConvertedAt { get; set; }

        [Required, Column("file_name")]
        public required string FileName { get; set; }

        [Required, Column("output_url")]
        public required string OutputUrl { get; set; }

        [Column("mapping_template_id")]
        public int? MappingTemplateId { get; set; }

        [ForeignKey(nameof(MappingTemplateId))]
        public MappingTemplateData? MappingTemplate { get; set; }

        [Column("mapping_template_name")]
        public string? MappingTemplateName { get; set; }

        [Column("mapping_version_id")]
        public int? MappingVersionId { get; set; }

        public MappingVersionData? MappingVersion { get; set; }
    }
}
