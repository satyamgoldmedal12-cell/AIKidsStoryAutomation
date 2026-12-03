using AIKidsStoryAutomation.Core.DTOs;
using AIKidsStoryAutomation.Core.Entities;
using AIKidsStoryAutomation.Core.Enums;

namespace AIKidsStoryAutomation.Core.Interfaces;

public interface IStoryRepository
{
    Task<int> CreateStoryAsync(CreateStoryRequest request, CancellationToken ct = default);
    Task<StoryProject?> GetNextPendingForWorkerAsync(CancellationToken ct = default);
    Task UpdateStatusAsync(int storyId, StoryStatus status, string stepName, string message, string logLevel = "Info", int? durationMs = null, string? errorMessage = null, CancellationToken ct = default);
    Task<List<StoryScene>> SaveGeneratedScriptAsync(int storyId, GeneratedStoryResult result, CancellationToken ct = default);
    Task UpdateSceneVisualAsync(int sceneId, string visualAssetPath, CancellationToken ct = default);
    Task UpdateSceneAudioAsync(int sceneId, string audioPath, decimal durationSeconds, CancellationToken ct = default);
    Task SaveFinalMediaAsync(int storyId, string? finalVideoPath, decimal? videoDurationSeconds, string? thumbnailPath, CancellationToken ct = default);
    Task<DashboardSummaryDto> GetDashboardSummaryAsync(CancellationToken ct = default);
    Task<List<StoryListItemDto>> GetListForDashboardAsync(StoryStatus? status = null, int pageNumber = 1, int pageSize = 20, CancellationToken ct = default);
    Task<StoryPreviewDto?> GetPreviewDetailsAsync(int storyId, CancellationToken ct = default);
    Task RejectStoryAsync(RejectStoryRequest request, CancellationToken ct = default);
    Task ApproveStoryAsync(ApproveStoryRequest request, CancellationToken ct = default);
    Task<StoryProject?> GetNextApprovedForUploadAsync(CancellationToken ct = default);
    Task MarkYouTubeScheduledAsync(int storyId, string videoId, string videoUrl, CancellationToken ct = default);
    Task<int> SyncPublishedStatusAsync(CancellationToken ct = default);
    Task UpsertYouTubeConfigAsync(YouTubeChannelConfig config, CancellationToken ct = default);
    Task<YouTubeChannelConfig?> GetActiveYouTubeConfigAsync(CancellationToken ct = default);
}
