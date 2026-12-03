namespace AIKidsStoryAutomation.Core.Enums;

public enum StoryStatus
{
    Queued = 1,
    GeneratingStory = 2,
    GeneratingScript = 3,
    GeneratingVisuals = 4,
    GeneratingVoice = 5,
    RenderingVideo = 6,
    GeneratingThumbnail = 7,
    ReadyForReview = 8,
    Rejected = 9,
    Approved = 10,
    UploadingToYouTube = 11,
    Scheduled = 12,
    Published = 13,
    Failed = 99
}
