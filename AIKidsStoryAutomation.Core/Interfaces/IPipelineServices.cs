using AIKidsStoryAutomation.Core.DTOs;
using AIKidsStoryAutomation.Core.Entities;

namespace AIKidsStoryAutomation.Core.Interfaces;

public interface IStoryAiService
{
    Task<GeneratedStoryResult> GenerateHindiKidsStoryAsync(StoryProject story, CancellationToken ct = default);
}

public interface IVisualGeneratorService
{
    /// <summary>
    /// Generates a static 2D/3D cartoon image (used for thumbnails and non-animated scenes).
    /// </summary>
    Task<string> GenerateCartoonImageAsync(string promptEnglish, string outputImagePath, string videoFormat, CancellationToken ct = default);

    /// <summary>
    /// Generates a scene visual: returns .mp4 (Full 2D Animated Video clip via fal.ai) when animation is enabled, or .png otherwise.
    /// </summary>
    Task<string> GenerateSceneVisualAsync(string promptEnglish, string outputBasePathWithoutExt, string videoFormat, CancellationToken ct = default);
}

public interface IHindiVoiceService
{
    Task<VoiceGenerationResult> GenerateHindiVoiceAsync(string hindiText, string outputAudioPath, CancellationToken ct = default);
}

public interface IVideoEditorService
{
    Task<VideoRenderResult> RenderStoryVideoAsync(StoryProject story, List<StoryScene> scenes, string outputVideoPath, CancellationToken ct = default);
}

public interface IThumbnailGeneratorService
{
    Task<string> GenerateThumbnailAsync(StoryProject story, string outputThumbnailPath, CancellationToken ct = default);
}

public interface IYouTubeUploadService
{
    string BuildAuthorizationUrl(string state);
    Task<YouTubeChannelConfig> ExchangeCodeForTokensAsync(string code, CancellationToken ct = default);
    Task<YouTubeUploadResult> UploadScheduledVideoAsync(StoryProject story, YouTubeChannelConfig config, CancellationToken ct = default);
}
