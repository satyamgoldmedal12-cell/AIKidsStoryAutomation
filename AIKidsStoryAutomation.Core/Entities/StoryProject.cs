using AIKidsStoryAutomation.Core.Enums;

namespace AIKidsStoryAutomation.Core.Entities;

public class StoryProject
{
    public int StoryId { get; set; }
    public string Topic { get; set; } = string.Empty;
    public string? Moral { get; set; }
    public string AgeGroup { get; set; } = "3-8 Years";
    public string VideoFormat { get; set; } = "Long";

    public string? TitleHindi { get; set; }
    public string? StorySummary { get; set; }
    public string? CharacterSheet { get; set; }
    public string? ThumbnailPrompt { get; set; }

    public string? YouTubeTitle { get; set; }
    public string? YouTubeDescription { get; set; }
    public string? YouTubeTags { get; set; }
    public bool MadeForKids { get; set; } = true;

    public string? FinalVideoPath { get; set; }
    public string? ThumbnailPath { get; set; }
    public decimal? VideoDurationSeconds { get; set; }

    public StoryStatus Status { get; set; } = StoryStatus.Queued;
    public RegenerateStep? RegenerateFromStep { get; set; }
    public string? RejectionReason { get; set; }
    public int VersionNumber { get; set; } = 1;
    public int RetryCount { get; set; }
    public string? LastErrorMessage { get; set; }

    // All timestamps stored & displayed in Indian Standard Time (IST)
    public DateTime? ScheduledPublishAt { get; set; }
    public string? YouTubeVideoId { get; set; }
    public string? YouTubeUrl { get; set; }
    public DateTime? UploadedAt { get; set; }
    public DateTime? PublishedAt { get; set; }

    public string CreatedBy { get; set; } = "Admin";
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public List<StoryScene> Scenes { get; set; } = new();
}
