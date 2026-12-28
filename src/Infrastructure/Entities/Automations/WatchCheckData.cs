using System.ComponentModel.DataAnnotations.Schema;
using BusinessLogic.Enums;

namespace Infrastructure;

[Table("watch_check")]
public sealed class WatchCheckData
{
    public int Id { get; set; }
    public int WatchId { get; set; }
    public UrlFileGettingData Watch { get; set; } = null!;
    public DateTime CheckedAtUtc { get; set; }
    public WatchCheckStatus Status { get; set; }
    public WatchCheckReason? Reason { get; set; }
    public string? FieldsJson { get; set; }
    public int? VersionId { get; set; }
    public bool Manual { get; set; }
}
