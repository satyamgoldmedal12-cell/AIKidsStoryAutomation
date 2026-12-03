using System.Diagnostics;
using AIKidsStoryAutomation.Core.Entities;
using AIKidsStoryAutomation.Core.Enums;
using AIKidsStoryAutomation.Core.Interfaces;
using AIKidsStoryAutomation.Core.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIKidsStoryAutomation.Worker.Services;

public interface IStoryPipelineOrchestrator
{
    Task ExecutePipelineAsync(StoryProject story, CancellationToken ct = default);
}

public class StoryPipelineOrchestrator : IStoryPipelineOrchestrator
{
    private readonly IStoryRepository _repository;
    private readonly IStoryAiService _storyAiService;
    private readonly IVisualGeneratorService _visualService;
    private readonly IHindiVoiceService _voiceService;
    private readonly IVideoEditorService _videoEditorService;
    private readonly IThumbnailGeneratorService _thumbnailService;
    private readonly MediaStorageOptions _mediaOptions;
    private readonly ILogger<StoryPipelineOrchestrator> _logger;

    public StoryPipelineOrchestrator(
        IStoryRepository repository,
        IStoryAiService storyAiService,
        IVisualGeneratorService visualService,
        IHindiVoiceService voiceService,
        IVideoEditorService videoEditorService,
        IThumbnailGeneratorService thumbnailService,
        IOptions<MediaStorageOptions> mediaOptions,
        ILogger<StoryPipelineOrchestrator> logger)
    {
        _repository = repository;
        _storyAiService = storyAiService;
        _visualService = visualService;
        _voiceService = voiceService;
        _videoEditorService = videoEditorService;
        _thumbnailService = thumbnailService;
        _mediaOptions = mediaOptions.Value;
        _logger = logger;
    }

    public async Task ExecutePipelineAsync(StoryProject story, CancellationToken ct = default)
    {
        var storyRootDir = Path.Combine(_mediaOptions.RootPath, $"Story_{story.StoryId}_v{story.VersionNumber}");
        var scenesDir = Path.Combine(storyRootDir, "scenes");
        var audioDir = Path.Combine(storyRootDir, "audio");
        var outputDir = Path.Combine(storyRootDir, "output");

        Directory.CreateDirectory(scenesDir);
        Directory.CreateDirectory(audioDir);
        Directory.CreateDirectory(outputDir);

        var startStep = story.RegenerateFromStep ?? RegenerateStep.Story;
        var currentStepName = "Initialization";

        try
        {
            // =========================================================
            // STEP 1 & 2: AI Story Generation + Hindi Script Creation
            // =========================================================
            if (startStep <= RegenerateStep.Script || story.Scenes.Count == 0)
            {
                currentStepName = "AIStoryAndHindiScript";
                var sw = Stopwatch.StartNew();

                await _repository.UpdateStatusAsync(
                    story.StoryId,
                    StoryStatus.GeneratingScript,
                    currentStepName,
                    $"Generating AI kids story & Hindi script (Version {story.VersionNumber})...",
                    ct: ct);

                var generated = await _storyAiService.GenerateHindiKidsStoryAsync(story, ct);
                story.TitleHindi = generated.TitleHindi;
                story.StorySummary = generated.StorySummary;
                story.CharacterSheet = generated.CharacterSheet;
                story.ThumbnailPrompt = generated.ThumbnailPrompt;
                story.YouTubeTitle = generated.YouTubeTitle;
                story.YouTubeDescription = generated.YouTubeDescription;
                story.YouTubeTags = generated.YouTubeTags;

                story.Scenes = await _repository.SaveGeneratedScriptAsync(story.StoryId, generated, ct);

                sw.Stop();
                await _repository.UpdateStatusAsync(
                    story.StoryId,
                    StoryStatus.GeneratingVisuals,
                    currentStepName,
                    $"Generated '{story.TitleHindi}' with {story.Scenes.Count} scenes.",
                    durationMs: (int)sw.ElapsedMilliseconds,
                    ct: ct);
            }

            // =========================================================
            // STEP 3: 2D/3D Cartoon Visuals / Animated Clips (Scene by Scene)
            // =========================================================
            var pendingVisualScenes = story.Scenes
                .Where(s => !s.IsVisualGenerated || string.IsNullOrWhiteSpace(s.VisualAssetPath) || !File.Exists(s.VisualAssetPath))
                .OrderBy(s => s.SceneOrder)
                .ToList();

            if (pendingVisualScenes.Count > 0)
            {
                currentStepName = "CartoonVisualGeneration";
                var sw = Stopwatch.StartNew();

                await _repository.UpdateStatusAsync(
                    story.StoryId,
                    StoryStatus.GeneratingVisuals,
                    currentStepName,
                    $"Generating animated cartoon visuals for {pendingVisualScenes.Count} scene(s)...",
                    ct: ct);

                foreach (var scene in pendingVisualScenes)
                {
                    var basePath = Path.Combine(scenesDir, $"scene_{scene.SceneOrder:D2}");
                    var generatedAssetPath = await _visualService.GenerateSceneVisualAsync(scene.VisualPromptEnglish, basePath, story.VideoFormat, ct);
                    scene.VisualAssetPath = generatedAssetPath;
                    scene.IsVisualGenerated = true;
                    await _repository.UpdateSceneVisualAsync(scene.SceneId, generatedAssetPath, ct);
                }

                sw.Stop();
                await _repository.UpdateStatusAsync(
                    story.StoryId,
                    StoryStatus.GeneratingVoice,
                    currentStepName,
                    $"Completed cartoon visuals for {pendingVisualScenes.Count} scene(s).",
                    durationMs: (int)sw.ElapsedMilliseconds,
                    ct: ct);
            }

            // =========================================================
            // STEP 4: Hindi Voice Generation (Scene by Scene)
            // =========================================================
            var pendingAudioScenes = story.Scenes
                .Where(s => !s.IsAudioGenerated || string.IsNullOrWhiteSpace(s.AudioPath) || !File.Exists(s.AudioPath))
                .OrderBy(s => s.SceneOrder)
                .ToList();

            if (pendingAudioScenes.Count > 0)
            {
                currentStepName = "HindiVoiceGeneration";
                var sw = Stopwatch.StartNew();

                await _repository.UpdateStatusAsync(
                    story.StoryId,
                    StoryStatus.GeneratingVoice,
                    currentStepName,
                    $"Generating Hindi voice narration for {pendingAudioScenes.Count} scene(s)...",
                    ct: ct);

                foreach (var scene in pendingAudioScenes)
                {
                    var audioPath = Path.Combine(audioDir, $"scene_{scene.SceneOrder:D2}.mp3");
                    var voiceResult = await _voiceService.GenerateHindiVoiceAsync(scene.HindiNarration, audioPath, ct);
                    scene.AudioPath = voiceResult.AudioPath;
                    scene.DurationSeconds = voiceResult.DurationSeconds;
                    scene.IsAudioGenerated = true;
                    await _repository.UpdateSceneAudioAsync(scene.SceneId, voiceResult.AudioPath, voiceResult.DurationSeconds, ct);
                }

                sw.Stop();
                await _repository.UpdateStatusAsync(
                    story.StoryId,
                    StoryStatus.RenderingVideo,
                    currentStepName,
                    $"Completed Hindi voiceovers for {pendingAudioScenes.Count} scene(s).",
                    durationMs: (int)sw.ElapsedMilliseconds,
                    ct: ct);
            }

            // =========================================================
            // STEP 5: Video Editing (FFmpeg)
            // =========================================================
            string? finalVideoPath = story.FinalVideoPath;
            decimal? finalDuration = story.VideoDurationSeconds;

            if (startStep <= RegenerateStep.Video || string.IsNullOrWhiteSpace(finalVideoPath) || !File.Exists(finalVideoPath))
            {
                currentStepName = "VideoEditingFFmpeg";
                var sw = Stopwatch.StartNew();

                await _repository.UpdateStatusAsync(
                    story.StoryId,
                    StoryStatus.RenderingVideo,
                    currentStepName,
                    "Rendering final video with FFmpeg (zoom/pan motion + Hindi audio + BGM)...",
                    ct: ct);

                var targetVideoPath = Path.Combine(outputDir, $"story_{story.StoryId}_v{story.VersionNumber}.mp4");
                var renderResult = await _videoEditorService.RenderStoryVideoAsync(story, story.Scenes, targetVideoPath, ct);

                finalVideoPath = renderResult.FinalVideoPath;
                finalDuration = renderResult.VideoDurationSeconds;

                sw.Stop();
                await _repository.UpdateStatusAsync(
                    story.StoryId,
                    StoryStatus.GeneratingThumbnail,
                    currentStepName,
                    $"Rendered video successfully ({finalDuration}s).",
                    durationMs: (int)sw.ElapsedMilliseconds,
                    ct: ct);
            }

            // =========================================================
            // STEP 6: Thumbnail Generation
            // =========================================================
            string? thumbnailPath = story.ThumbnailPath;

            if (startStep == RegenerateStep.Story || startStep == RegenerateStep.Thumbnail || string.IsNullOrWhiteSpace(thumbnailPath) || !File.Exists(thumbnailPath))
            {
                currentStepName = "ThumbnailGeneration";
                var sw = Stopwatch.StartNew();

                await _repository.UpdateStatusAsync(
                    story.StoryId,
                    StoryStatus.GeneratingThumbnail,
                    currentStepName,
                    "Generating 3D cartoon thumbnail with Hindi title overlay...",
                    ct: ct);

                var targetThumbPath = Path.Combine(outputDir, $"thumbnail_{story.StoryId}_v{story.VersionNumber}.jpg");
                thumbnailPath = await _thumbnailService.GenerateThumbnailAsync(story, targetThumbPath, ct);

                sw.Stop();
                await _repository.UpdateStatusAsync(
                    story.StoryId,
                    StoryStatus.GeneratingThumbnail,
                    currentStepName,
                    "Thumbnail generated successfully.",
                    durationMs: (int)sw.ElapsedMilliseconds,
                    ct: ct);
            }

            // =========================================================
            // STEP 7: Mark ReadyForReview (Admin Preview)
            // =========================================================
            await _repository.SaveFinalMediaAsync(story.StoryId, finalVideoPath, finalDuration, thumbnailPath, ct);
            _logger.LogInformation("Story {StoryId} (v{Version}) is now ReadyForReview.", story.StoryId, story.VersionNumber);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Pipeline failed for Story {StoryId} at step {Step}.", story.StoryId, currentStepName);
            await _repository.UpdateStatusAsync(
                story.StoryId,
                StoryStatus.Failed,
                currentStepName,
                $"Pipeline failed at {currentStepName}: {ex.Message}",
                logLevel: "Error",
                errorMessage: ex.ToString(),
                ct: CancellationToken.None);
        }
    }
}
