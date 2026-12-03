using AIKidsStoryAutomation.Core.Enums;
using AIKidsStoryAutomation.Core.Interfaces;
using AIKidsStoryAutomation.Core.Options;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIKidsStoryAutomation.Worker.BackgroundJobs;

public class YouTubeUploadWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly WorkerOptions _options;
    private readonly ILogger<YouTubeUploadWorker> _logger;

    public YouTubeUploadWorker(
        IServiceScopeFactory scopeFactory,
        IOptions<WorkerOptions> options,
        ILogger<YouTubeUploadWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("YouTubeUploadWorker is disabled via appsettings (Worker:Enabled = false).");
            return;
        }

        _logger.LogInformation("YouTubeUploadWorker started. Polling every {Interval}s.", _options.UploadPollIntervalSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var repository = scope.ServiceProvider.GetRequiredService<IStoryRepository>();
                var youtubeService = scope.ServiceProvider.GetRequiredService<IYouTubeUploadService>();

                // 1. Sync any scheduled videos whose publish time has already passed
                await repository.SyncPublishedStatusAsync(stoppingToken);

                // 2. Pick next Admin-approved video for YouTube upload
                var approvedStory = await repository.GetNextApprovedForUploadAsync(stoppingToken);
                if (approvedStory != null)
                {
                    try
                    {
                        var channelConfig = await repository.GetActiveYouTubeConfigAsync(stoppingToken);
                        if (channelConfig == null)
                            throw new InvalidOperationException("No active YouTube channel connected. Please connect your channel in Settings.");

                        await repository.UpdateStatusAsync(
                            approvedStory.StoryId,
                            StoryStatus.UploadingToYouTube,
                            "YouTubeUpload",
                            $"Uploading video to YouTube channel '{channelConfig.ChannelName}'...",
                            ct: stoppingToken);

                        var uploadResult = await youtubeService.UploadScheduledVideoAsync(approvedStory, channelConfig, stoppingToken);

                        await repository.MarkYouTubeScheduledAsync(
                            approvedStory.StoryId,
                            uploadResult.VideoId,
                            uploadResult.VideoUrl,
                            stoppingToken);

                        _logger.LogInformation(
                            "Story {StoryId} uploaded & scheduled on YouTube: {Url}",
                            approvedStory.StoryId,
                            uploadResult.VideoUrl);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "YouTube upload failed for StoryId={StoryId}.", approvedStory.StoryId);
                        await repository.UpdateStatusAsync(
                            approvedStory.StoryId,
                            StoryStatus.Failed,
                            "YouTubeUpload",
                            $"YouTube upload failed: {ex.Message}",
                            logLevel: "Error",
                            errorMessage: ex.ToString(),
                            ct: CancellationToken.None);
                    }

                    continue;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in YouTubeUploadWorker polling loop.");
            }

            await Task.Delay(TimeSpan.FromSeconds(Math.Max(5, _options.UploadPollIntervalSeconds)), stoppingToken);
        }
    }
}
