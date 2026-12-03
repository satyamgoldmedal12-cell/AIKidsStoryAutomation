using AIKidsStoryAutomation.Core.DTOs;
using AIKidsStoryAutomation.Core.Enums;
using AIKidsStoryAutomation.Core.Helpers;

namespace AIKidsStoryAutomation.Web.Models;

public class DashboardViewModel
{
    public DashboardSummaryDto Summary { get; set; } = new();
    public List<StoryListItemDto> Stories { get; set; } = new();
    public StoryStatus? SelectedStatus { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 15;
    public int TotalCount => Stories.FirstOrDefault()?.TotalCount ?? 0;
    public int TotalPages => (int)Math.Ceiling((double)TotalCount / PageSize);
}

public class ApproveStoryFormModel
{
    public int StoryId { get; set; }
    public string YouTubeTitle { get; set; } = string.Empty;
    public string YouTubeDescription { get; set; } = string.Empty;
    public string YouTubeTags { get; set; } = string.Empty;
    public bool MadeForKids { get; set; } = true;
    /// <summary>
    /// Indian Standard Time (IST) date-time from HTML datetime-local input.
    /// </summary>
    public DateTime ScheduledPublishAt { get; set; }
}

public static class StoryUiHelper
{
    public static DateTime NowIst => IstClock.Now;

    public static string FormatIst(DateTime? istDateTime, string format = "dd MMM yyyy, hh:mm tt")
    {
        return istDateTime.HasValue ? $"{istDateTime.Value.ToString(format)} IST" : "—";
    }

    public static (string Label, string BadgeClass) GetStatusBadge(int statusCode)
    {
        return (StoryStatus)statusCode switch
        {
            StoryStatus.Queued => ("Queued", "bg-secondary"),
            StoryStatus.GeneratingStory => ("Generating Story", "bg-info text-dark"),
            StoryStatus.GeneratingScript => ("Hindi Script", "bg-info text-dark"),
            StoryStatus.GeneratingVisuals => ("3D Visuals", "bg-primary"),
            StoryStatus.GeneratingVoice => ("Hindi Voice", "bg-primary"),
            StoryStatus.RenderingVideo => ("FFmpeg Video", "bg-warning text-dark"),
            StoryStatus.GeneratingThumbnail => ("Thumbnail", "bg-warning text-dark"),
            StoryStatus.ReadyForReview => ("Ready For Review", "bg-success"),
            StoryStatus.Rejected => ("Regenerating", "bg-orange text-dark"),
            StoryStatus.Approved => ("Approved (Queued Upload)", "bg-info text-dark"),
            StoryStatus.UploadingToYouTube => ("Uploading YouTube", "bg-primary"),
            StoryStatus.Scheduled => ("Scheduled", "bg-purple"),
            StoryStatus.Published => ("Published", "bg-dark"),
            StoryStatus.Failed => ("Failed", "bg-danger"),
            _ => ("Unknown", "bg-secondary")
        };
    }
}
