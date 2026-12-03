using AIKidsStoryAutomation.Core.Enums;

namespace AIKidsStoryAutomation.Core.Entities;

public class StoryReviewHistory
{
    public int ReviewId { get; set; }
    public int StoryId { get; set; }
    public int VersionNumber { get; set; }
    public string Action { get; set; } = string.Empty;
    public string? RejectionReason { get; set; }
    public RegenerateStep? RegenerateFromStep { get; set; }
    public string ActionBy { get; set; } = "Admin";
    public DateTime ActionAt { get; set; }
}
