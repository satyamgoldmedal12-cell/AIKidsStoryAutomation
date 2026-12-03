namespace AIKidsStoryAutomation.Core.DTOs;

public class CreateStoryRequest
{
    public string Topic { get; set; } = string.Empty;
    public string? Moral { get; set; }
    public string AgeGroup { get; set; } = "3-8 Years";
    public string VideoFormat { get; set; } = "Long"; // Long (16:9) or Shorts (9:16)
    public string CreatedBy { get; set; } = "Admin";
}

public class GeneratedStoryResult
{
    public string TitleHindi { get; set; } = string.Empty;
    public string StorySummary { get; set; } = string.Empty;
    public string CharacterSheet { get; set; } = string.Empty;
    public string ThumbnailPrompt { get; set; } = string.Empty;
    public string YouTubeTitle { get; set; } = string.Empty;
    public string YouTubeDescription { get; set; } = string.Empty;
    public string YouTubeTags { get; set; } = string.Empty;
    public List<GeneratedSceneDto> Scenes { get; set; } = new();
}

public class GeneratedSceneDto
{
    public int SceneOrder { get; set; }
    public string HindiNarration { get; set; } = string.Empty;
    public string SubtitleText { get; set; } = string.Empty;
    public string VisualPromptEnglish { get; set; } = string.Empty;
}

public class DashboardSummaryDto
{
    public int TotalStories { get; set; }
    public int InProgressCount { get; set; }
    public int ReadyForReviewCount { get; set; }
    public int ApprovedCount { get; set; }
    public int ScheduledCount { get; set; }
    public int PublishedCount { get; set; }
    public int FailedCount { get; set; }
}

public class StoryListItemDto
{
    public int StoryId { get; set; }
    public string Topic { get; set; } = string.Empty;
    public string? TitleHindi { get; set; }
    public string? YouTubeTitle { get; set; }
    public string VideoFormat { get; set; } = "Long";
    public int Status { get; set; }
    public int VersionNumber { get; set; }
    public string? ThumbnailPath { get; set; }
    public decimal? VideoDurationSeconds { get; set; }
    public DateTime? ScheduledPublishAt { get; set; }
    public string? YouTubeUrl { get; set; }
    public string? LastErrorMessage { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public int TotalCount { get; set; }
}

public class ApproveStoryRequest
{
    public int StoryId { get; set; }
    public string YouTubeTitle { get; set; } = string.Empty;
    public string YouTubeDescription { get; set; } = string.Empty;
    public string YouTubeTags { get; set; } = string.Empty;
    public bool MadeForKids { get; set; } = true;
    /// <summary>
    /// Scheduled publish time in Indian Standard Time (IST).
    /// </summary>
    public DateTime ScheduledPublishAt { get; set; }
    public string ActionBy { get; set; } = "Admin";
}

public class RejectStoryRequest
{
    public int StoryId { get; set; }
    public string RejectionReason { get; set; } = string.Empty;
    public int RegenerateFromStep { get; set; } = 1;
    public int? SpecificSceneId { get; set; }
    public string ActionBy { get; set; } = "Admin";
}

public class VoiceGenerationResult
{
    public string AudioPath { get; set; } = string.Empty;
    public decimal DurationSeconds { get; set; }
}

public class VideoRenderResult
{
    public string FinalVideoPath { get; set; } = string.Empty;
    public decimal VideoDurationSeconds { get; set; }
}

public class YouTubeUploadResult
{
    public string VideoId { get; set; } = string.Empty;
    public string VideoUrl { get; set; } = string.Empty;
}
