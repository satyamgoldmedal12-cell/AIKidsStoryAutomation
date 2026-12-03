using AIKidsStoryAutomation.Core.Interfaces;
using AIKidsStoryAutomation.Core.Options;
using AIKidsStoryAutomation.Infrastructure.Data;
using AIKidsStoryAutomation.Infrastructure.Repositories;
using AIKidsStoryAutomation.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AIKidsStoryAutomation.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<MediaStorageOptions>(configuration.GetSection(MediaStorageOptions.SectionName));
        services.Configure<GeminiOptions>(configuration.GetSection(GeminiOptions.SectionName));
        services.Configure<VisualAiOptions>(configuration.GetSection(VisualAiOptions.SectionName));
        services.Configure<HindiTtsOptions>(configuration.GetSection(HindiTtsOptions.SectionName));
        services.Configure<YouTubeOptions>(configuration.GetSection(YouTubeOptions.SectionName));
        services.Configure<WorkerOptions>(configuration.GetSection(WorkerOptions.SectionName));

        services.AddSingleton<ISqlConnectionFactory, SqlConnectionFactory>();
        services.AddScoped<IStoryRepository, StoryRepository>();

        services.AddHttpClient<IStoryAiService, GeminiStoryAiService>(client =>
        {
            client.Timeout = TimeSpan.FromMinutes(3);
        });

        services.AddHttpClient<IVisualGeneratorService, CartoonVisualGeneratorService>(client =>
        {
            client.Timeout = TimeSpan.FromMinutes(6);
        });

        services.AddHttpClient<IHindiVoiceService, HindiVoiceGeneratorService>(client =>
        {
            client.Timeout = TimeSpan.FromMinutes(2);
        });

        services.AddScoped<IVideoEditorService, FfmpegVideoEditorService>();
        services.AddScoped<IThumbnailGeneratorService, ThumbnailGeneratorService>();
        services.AddScoped<IYouTubeUploadService, YouTubeUploadService>();

        return services;
    }
}
