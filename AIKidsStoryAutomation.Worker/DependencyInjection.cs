using AIKidsStoryAutomation.Worker.BackgroundJobs;
using AIKidsStoryAutomation.Worker.Services;
using Microsoft.Extensions.DependencyInjection;

namespace AIKidsStoryAutomation.Worker;

public static class DependencyInjection
{
    public static IServiceCollection AddAutomationWorkers(this IServiceCollection services)
    {
        services.AddScoped<IStoryPipelineOrchestrator, StoryPipelineOrchestrator>();
        services.AddHostedService<StoryGenerationWorker>();
        services.AddHostedService<YouTubeUploadWorker>();
        return services;
    }
}
