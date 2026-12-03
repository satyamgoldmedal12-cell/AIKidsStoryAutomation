using System.Data;
using AIKidsStoryAutomation.Core.DTOs;
using AIKidsStoryAutomation.Core.Entities;
using AIKidsStoryAutomation.Core.Enums;
using AIKidsStoryAutomation.Core.Interfaces;
using AIKidsStoryAutomation.Infrastructure.Data;
using Dapper;

namespace AIKidsStoryAutomation.Infrastructure.Repositories;

public class StoryRepository : IStoryRepository
{
    private readonly ISqlConnectionFactory _connectionFactory;

    public StoryRepository(ISqlConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<int> CreateStoryAsync(CreateStoryRequest request, CancellationToken ct = default)
    {
        using var conn = _connectionFactory.CreateConnection();
        var parameters = new DynamicParameters();
        parameters.Add("@Topic", request.Topic);
        parameters.Add("@Moral", request.Moral);
        parameters.Add("@AgeGroup", request.AgeGroup);
        parameters.Add("@VideoFormat", request.VideoFormat);
        parameters.Add("@CreatedBy", request.CreatedBy);

        return await conn.QuerySingleAsync<int>(
            new CommandDefinition("dbo.sp_Story_Create", parameters, commandType: CommandType.StoredProcedure, cancellationToken: ct));
    }

    public async Task<StoryProject?> GetNextPendingForWorkerAsync(CancellationToken ct = default)
    {
        using var conn = _connectionFactory.CreateConnection();
        using var multi = await conn.QueryMultipleAsync(
            new CommandDefinition("dbo.sp_Story_GetNextPendingForWorker", commandType: CommandType.StoredProcedure, cancellationToken: ct));

        if (multi.IsConsumed)
            return null;

        var story = await multi.ReadFirstOrDefaultAsync<StoryProject>();
        if (story == null)
            return null;

        if (!multi.IsConsumed)
        {
            story.Scenes = (await multi.ReadAsync<StoryScene>()).ToList();
        }

        return story;
    }

    public async Task UpdateStatusAsync(
        int storyId,
        StoryStatus status,
        string stepName,
        string message,
        string logLevel = "Info",
        int? durationMs = null,
        string? errorMessage = null,
        CancellationToken ct = default)
    {
        using var conn = _connectionFactory.CreateConnection();
        var parameters = new DynamicParameters();
        parameters.Add("@StoryId", storyId);
        parameters.Add("@Status", (int)status);
        parameters.Add("@StepName", stepName);
        parameters.Add("@LogLevel", logLevel);
        parameters.Add("@Message", message);
        parameters.Add("@DurationMs", durationMs);
        parameters.Add("@ErrorMessage", errorMessage);

        await conn.ExecuteAsync(
            new CommandDefinition("dbo.sp_Story_UpdateStatus", parameters, commandType: CommandType.StoredProcedure, cancellationToken: ct));
    }

    public async Task<List<StoryScene>> SaveGeneratedScriptAsync(int storyId, GeneratedStoryResult result, CancellationToken ct = default)
    {
        using var conn = _connectionFactory.CreateConnection();

        var scenesTable = new DataTable();
        scenesTable.Columns.Add("SceneOrder", typeof(int));
        scenesTable.Columns.Add("HindiNarration", typeof(string));
        scenesTable.Columns.Add("SubtitleText", typeof(string));
        scenesTable.Columns.Add("VisualPromptEnglish", typeof(string));

        foreach (var scene in result.Scenes.OrderBy(s => s.SceneOrder))
        {
            scenesTable.Rows.Add(
                scene.SceneOrder,
                scene.HindiNarration,
                scene.SubtitleText,
                scene.VisualPromptEnglish);
        }

        var parameters = new DynamicParameters();
        parameters.Add("@StoryId", storyId);
        parameters.Add("@TitleHindi", result.TitleHindi);
        parameters.Add("@StorySummary", result.StorySummary);
        parameters.Add("@CharacterSheet", result.CharacterSheet);
        parameters.Add("@ThumbnailPrompt", result.ThumbnailPrompt);
        parameters.Add("@YouTubeTitle", result.YouTubeTitle);
        parameters.Add("@YouTubeDescription", result.YouTubeDescription);
        parameters.Add("@YouTubeTags", result.YouTubeTags);
        parameters.Add("@Scenes", scenesTable.AsTableValuedParameter("dbo.StorySceneTableType"));

        var savedScenes = await conn.QueryAsync<StoryScene>(
            new CommandDefinition("dbo.sp_Story_SaveGeneratedScript", parameters, commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return savedScenes.ToList();
    }

    public async Task UpdateSceneVisualAsync(int sceneId, string visualAssetPath, CancellationToken ct = default)
    {
        using var conn = _connectionFactory.CreateConnection();
        await conn.ExecuteAsync(
            new CommandDefinition(
                "dbo.sp_Scene_UpdateVisual",
                new { SceneId = sceneId, VisualAssetPath = visualAssetPath },
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));
    }

    public async Task UpdateSceneAudioAsync(int sceneId, string audioPath, decimal durationSeconds, CancellationToken ct = default)
    {
        using var conn = _connectionFactory.CreateConnection();
        await conn.ExecuteAsync(
            new CommandDefinition(
                "dbo.sp_Scene_UpdateAudio",
                new { SceneId = sceneId, AudioPath = audioPath, DurationSeconds = durationSeconds },
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));
    }

    public async Task SaveFinalMediaAsync(int storyId, string? finalVideoPath, decimal? videoDurationSeconds, string? thumbnailPath, CancellationToken ct = default)
    {
        using var conn = _connectionFactory.CreateConnection();
        await conn.ExecuteAsync(
            new CommandDefinition(
                "dbo.sp_Story_SaveFinalMedia",
                new
                {
                    StoryId = storyId,
                    FinalVideoPath = finalVideoPath,
                    VideoDurationSeconds = videoDurationSeconds,
                    ThumbnailPath = thumbnailPath
                },
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));
    }

    public async Task<DashboardSummaryDto> GetDashboardSummaryAsync(CancellationToken ct = default)
    {
        using var conn = _connectionFactory.CreateConnection();
        var summary = await conn.QueryFirstOrDefaultAsync<DashboardSummaryDto>(
            new CommandDefinition("dbo.sp_Story_GetDashboardSummary", commandType: CommandType.StoredProcedure, cancellationToken: ct));

        return summary ?? new DashboardSummaryDto();
    }

    public async Task<List<StoryListItemDto>> GetListForDashboardAsync(StoryStatus? status = null, int pageNumber = 1, int pageSize = 20, CancellationToken ct = default)
    {
        using var conn = _connectionFactory.CreateConnection();
        var items = await conn.QueryAsync<StoryListItemDto>(
            new CommandDefinition(
                "dbo.sp_Story_GetListForDashboard",
                new { Status = status.HasValue ? (int?)status.Value : null, PageNumber = pageNumber, PageSize = pageSize },
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));

        return items.ToList();
    }

    public async Task<StoryPreviewDto?> GetPreviewDetailsAsync(int storyId, CancellationToken ct = default)
    {
        using var conn = _connectionFactory.CreateConnection();
        using var multi = await conn.QueryMultipleAsync(
            new CommandDefinition(
                "dbo.sp_Story_GetPreviewDetails",
                new { StoryId = storyId },
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));

        var story = await multi.ReadFirstOrDefaultAsync<StoryProject>();
        if (story == null)
            return null;

        var scenes = (await multi.ReadAsync<StoryScene>()).ToList();
        var logs = (await multi.ReadAsync<StoryPipelineLog>()).ToList();
        var reviewHistory = (await multi.ReadAsync<StoryReviewHistory>()).ToList();

        story.Scenes = scenes;

        return new StoryPreviewDto
        {
            Story = story,
            Scenes = scenes,
            Logs = logs,
            ReviewHistory = reviewHistory
        };
    }

    public async Task RejectStoryAsync(RejectStoryRequest request, CancellationToken ct = default)
    {
        using var conn = _connectionFactory.CreateConnection();
        await conn.ExecuteAsync(
            new CommandDefinition(
                "dbo.sp_Story_Reject",
                new
                {
                    request.StoryId,
                    request.RejectionReason,
                    request.RegenerateFromStep,
                    request.SpecificSceneId,
                    request.ActionBy
                },
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));
    }

    public async Task ApproveStoryAsync(ApproveStoryRequest request, CancellationToken ct = default)
    {
        using var conn = _connectionFactory.CreateConnection();
        await conn.ExecuteAsync(
            new CommandDefinition(
                "dbo.sp_Story_Approve",
                new
                {
                    request.StoryId,
                    request.YouTubeTitle,
                    request.YouTubeDescription,
                    request.YouTubeTags,
                    request.MadeForKids,
                    request.ScheduledPublishAt,
                    request.ActionBy
                },
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));
    }

    public async Task<StoryProject?> GetNextApprovedForUploadAsync(CancellationToken ct = default)
    {
        using var conn = _connectionFactory.CreateConnection();
        return await conn.QueryFirstOrDefaultAsync<StoryProject>(
            new CommandDefinition("dbo.sp_Story_GetNextApprovedForUpload", commandType: CommandType.StoredProcedure, cancellationToken: ct));
    }

    public async Task MarkYouTubeScheduledAsync(int storyId, string videoId, string videoUrl, CancellationToken ct = default)
    {
        using var conn = _connectionFactory.CreateConnection();
        await conn.ExecuteAsync(
            new CommandDefinition(
                "dbo.sp_Story_MarkYouTubeScheduled",
                new { StoryId = storyId, YouTubeVideoId = videoId, YouTubeUrl = videoUrl },
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));
    }

    public async Task<int> SyncPublishedStatusAsync(CancellationToken ct = default)
    {
        using var conn = _connectionFactory.CreateConnection();
        return await conn.QuerySingleAsync<int>(
            new CommandDefinition("dbo.sp_Story_SyncPublishedStatus", commandType: CommandType.StoredProcedure, cancellationToken: ct));
    }

    public async Task UpsertYouTubeConfigAsync(YouTubeChannelConfig config, CancellationToken ct = default)
    {
        using var conn = _connectionFactory.CreateConnection();
        await conn.ExecuteAsync(
            new CommandDefinition(
                "dbo.sp_YouTubeConfig_Upsert",
                new
                {
                    config.ChannelId,
                    config.ChannelName,
                    config.AccessToken,
                    config.RefreshToken,
                    config.TokenExpiry,
                    config.DefaultMadeForKids
                },
                commandType: CommandType.StoredProcedure,
                cancellationToken: ct));
    }

    public async Task<YouTubeChannelConfig?> GetActiveYouTubeConfigAsync(CancellationToken ct = default)
    {
        using var conn = _connectionFactory.CreateConnection();
        return await conn.QueryFirstOrDefaultAsync<YouTubeChannelConfig>(
            new CommandDefinition("dbo.sp_YouTubeConfig_GetActive", commandType: CommandType.StoredProcedure, cancellationToken: ct));
    }
}
