using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Infrastructure
{
    [Table("url_file_getting")]
    public class UrlFileGettingData
    {
        [Key]
        [Column("id")]
        public int Id { get; set; }

        [Required, Column("url")]
        public required string Url { get; set; }

        [Required, Column("check_interval_min")]
        public int CheckIntervalMinutes { get; set; }

        [Required, Column("mapping_template_id")]
        public int MappingTemplateId { get; set; }

        [ForeignKey(nameof(MappingTemplateId))]
        public MappingTemplateData MappingTemplate { get; set; } = null!;

        [Column("mapping_version_id")]
        public int? MappingVersionId { get; set; }

        public MappingVersionData? MappingVersion { get; set; }

        [Column("last_checked_at_utc")]
        public DateTime? LastCheckedAtUtc { get; set; }

        [Column("last_check_status")]
        public string? LastCheckStatus { get; set; }

        [Column("is_paused")]
        public bool IsPaused { get; set; }
    }
}
