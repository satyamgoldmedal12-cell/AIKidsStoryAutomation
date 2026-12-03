using AIKidsStoryAutomation.Core.Interfaces;
using AIKidsStoryAutomation.Core.Options;
using AIKidsStoryAutomation.Worker.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIKidsStoryAutomation.Worker.BackgroundJobs;

public class StoryGenerationWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly WorkerOptions _options;
    private readonly ILogger<StoryGenerationWorker> _logger;

    public StoryGenerationWorker(
        IServiceScopeFactory scopeFactory,
        IOptions<WorkerOptions> options,
        ILogger<StoryGenerationWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation("StoryGenerationWorker is disabled via appsettings (Worker:Enabled = false).");
            return;
        }

        _logger.LogInformation("StoryGenerationWorker started. Polling every {Interval}s.", _options.PollIntervalSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = _scopeFactory.CreateScope();
                var repository = scope.ServiceProvider.GetRequiredService<IStoryRepository>();
                var orchestrator = scope.ServiceProvider.GetRequiredService<IStoryPipelineOrchestrator>();

                var nextStory = await repository.GetNextPendingForWorkerAsync(stoppingToken);
                if (nextStory != null)
                {
                    _logger.LogInformation("Picked StoryId={StoryId} (Topic: {Topic}) for pipeline execution.", nextStory.StoryId, nextStory.Topic);
                    await orchestrator.ExecutePipelineAsync(nextStory, stoppingToken);
                    continue; // Immediately check if more stories are queued
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in StoryGenerationWorker polling loop.");
            }

            await Task.Delay(TimeSpan.FromSeconds(Math.Max(3, _options.PollIntervalSeconds)), stoppingToken);
        }
    }
}
