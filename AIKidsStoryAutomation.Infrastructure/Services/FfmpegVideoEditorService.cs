using System.Globalization;
using System.Text;
using AIKidsStoryAutomation.Core.DTOs;
using AIKidsStoryAutomation.Core.Entities;
using AIKidsStoryAutomation.Core.Interfaces;
using AIKidsStoryAutomation.Core.Options;
using Microsoft.Extensions.Options;

namespace AIKidsStoryAutomation.Infrastructure.Services;

public class FfmpegVideoEditorService : IVideoEditorService
{
    private readonly MediaStorageOptions _options;

    public FfmpegVideoEditorService(IOptions<MediaStorageOptions> options)
    {
        _options = options.Value;
    }

    public async Task<VideoRenderResult> RenderStoryVideoAsync(
        StoryProject story,
        List<StoryScene> scenes,
        string outputVideoPath,
        CancellationToken ct = default)
    {
        var orderedScenes = scenes.OrderBy(s => s.SceneOrder).ToList();
        if (orderedScenes.Count == 0)
            throw new InvalidOperationException("Cannot render video: story has no scenes.");

        var outputDir = Path.GetDirectoryName(outputVideoPath)!;
        var storyRootDir = Directory.GetParent(outputDir)?.FullName ?? outputDir;
        var clipsDir = Path.Combine(storyRootDir, "clips");

        Directory.CreateDirectory(outputDir);
        Directory.CreateDirectory(clipsDir);

        var isShorts = story.VideoFormat.Equals("Shorts", StringComparison.OrdinalIgnoreCase);
        var width = isShorts ? 1080 : 1920;
        var height = isShorts ? 1920 : 1080;
        const int fps = 25;

        var clipPaths = new List<string>();
        var srtBuilder = new StringBuilder();
        decimal runningTime = 0m;

        // 1. Render each scene clip (Supports BOTH Full 2D Animated .mp4 clips AND static .png images)
        for (int i = 0; i < orderedScenes.Count; i++)
        {
            var scene = orderedScenes[i];
            if (string.IsNullOrWhiteSpace(scene.VisualAssetPath) || !File.Exists(scene.VisualAssetPath))
                throw new FileNotFoundException($"Missing visual asset for scene {scene.SceneOrder}.", scene.VisualAssetPath);

            if (string.IsNullOrWhiteSpace(scene.AudioPath) || !File.Exists(scene.AudioPath))
                throw new FileNotFoundException($"Missing Hindi audio for scene {scene.SceneOrder}.", scene.AudioPath);

            var audioDuration = scene.DurationSeconds.GetValueOrDefault(5m);
            var clipDuration = audioDuration + 0.25m;
            var durStr = clipDuration.ToString("F2", CultureInfo.InvariantCulture);
            var fadeOutStart = Math.Max(0m, clipDuration - 0.25m).ToString("F2", CultureInfo.InvariantCulture);
            var clipPath = Path.Combine(clipsDir, $"clip_{scene.SceneOrder:D2}.mp4");

            var isAnimatedVideo = scene.VisualAssetPath.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)
                                  || scene.VisualAssetPath.EndsWith(".webm", StringComparison.OrdinalIgnoreCase)
                                  || scene.VisualAssetPath.EndsWith(".mov", StringComparison.OrdinalIgnoreCase);

            string args;
            if (isAnimatedVideo)
            {
                // Probe animated clip length (e.g. 5.0s from fal.ai Kling) and smoothly time-fit to Hindi narration length
                var rawClipSeconds = await ProbeDurationOrDefaultAsync(scene.VisualAssetPath, 5.0m, ct);
                var ptsFactor = Math.Clamp((double)(clipDuration / Math.Max(1m, rawClipSeconds)), 0.75, 1.45);
                var ptsStr = ptsFactor.ToString("F3", CultureInfo.InvariantCulture);

                var vf = $"setpts={ptsStr}*PTS,fps={fps}," +
                         $"scale={width}:{height}:force_original_aspect_ratio=increase,crop={width}:{height}," +
                         $"tpad=stop_mode=clone:stop_duration=6," +
                         $"fade=t=in:st=0:d=0.25,fade=t=out:st={fadeOutStart}:d=0.25,format=yuv420p";

                args = $"-y -i \"{scene.VisualAssetPath}\" -i \"{scene.AudioPath}\" " +
                       $"-filter_complex \"[0:v]{vf}[v];[1:a]apad=pad_dur=0.25[a]\" " +
                       $"-map \"[v]\" -map \"[a]\" -t {durStr} " +
                       $"-c:v libx264 -preset fast -crf 20 -c:a aac -b:a 192k -ar 44100 -ac 2 \"{clipPath}\"";
            }
            else
            {
                // Static 2D/3D image with smooth Ken Burns zoompan
                var totalFrames = Math.Max(25, (int)Math.Ceiling(clipDuration * fps));
                var zoomExpr = (i % 2 == 0)
                    ? "min(zoom+0.0008,1.15)"
                    : "if(lte(zoom,1.0),1.12,max(1.0,zoom-0.0008))";

                var vf = $"scale={width * 2}:{height * 2}:force_original_aspect_ratio=increase,crop={width * 2}:{height * 2}," +
                         $"zoompan=z='{zoomExpr}':x='iw/2-(iw/zoom/2)':y='ih/2-(ih/zoom/2)':d={totalFrames}:s={width}x{height}:fps={fps}," +
                         $"fade=t=in:st=0:d=0.25,fade=t=out:st={fadeOutStart}:d=0.25,format=yuv420p";

                args = $"-y -loop 1 -i \"{scene.VisualAssetPath}\" -i \"{scene.AudioPath}\" " +
                       $"-filter_complex \"[0:v]{vf}[v];[1:a]apad=pad_dur=0.25[a]\" " +
                       $"-map \"[v]\" -map \"[a]\" -t {durStr} " +
                       $"-c:v libx264 -preset fast -crf 21 -c:a aac -b:a 192k -ar 44100 -ac 2 \"{clipPath}\"";
            }

            var (exitCode, _, stdErr) = await ProcessRunner.RunAsync(_options.FfmpegPath, args, ct);
            if (exitCode != 0)
                throw new InvalidOperationException($"FFmpeg failed while rendering scene {scene.SceneOrder}: {stdErr}");

            clipPaths.Add(clipPath);

            var subtitle = string.IsNullOrWhiteSpace(scene.SubtitleText) ? scene.HindiNarration : scene.SubtitleText;
            srtBuilder.AppendLine((i + 1).ToString(CultureInfo.InvariantCulture));
            srtBuilder.AppendLine($"{FormatSrtTime(runningTime)} --> {FormatSrtTime(runningTime + audioDuration)}");
            srtBuilder.AppendLine(subtitle.Trim());
            srtBuilder.AppendLine();

            runningTime += clipDuration;
        }

        // Save UTF-8 SRT Hindi subtitles
        var srtPath = Path.Combine(storyRootDir, "subtitles.srt");
        await File.WriteAllTextAsync(srtPath, srtBuilder.ToString(), new UTF8Encoding(false), ct);

        // 2. Concatenate all scene clips cleanly
        var concatFilePath = Path.Combine(clipsDir, "concat.txt");
        var concatLines = clipPaths.Select(p => $"file '{p.Replace("\\", "/").Replace("'", "'\\''")}'");
        await File.WriteAllLinesAsync(concatFilePath, concatLines, new UTF8Encoding(false), ct);

        var mergedNoBgmPath = Path.Combine(clipsDir, "merged_raw.mp4");
        var concatArgs = $"-y -f concat -safe 0 -i \"{concatFilePath}\" -c copy \"{mergedNoBgmPath}\"";
        var (concatExit, _, concatErr) = await ProcessRunner.RunAsync(_options.FfmpegPath, concatArgs, ct);
        if (concatExit != 0)
            throw new InvalidOperationException($"FFmpeg concat failed: {concatErr}");

        // 3. Finalize: Optional Burned-in Bold Yellow Hindi Subtitles + Optional Kids BGM + MaxVideoDurationSeconds cap
        var capSeconds = _options.MaxVideoDurationSeconds > 0 ? _options.MaxVideoDurationSeconds : 0;
        var capFlag = capSeconds > 0 ? $"-t {capSeconds} " : string.Empty;
        var finalDuration = capSeconds > 0 ? Math.Min(runningTime, capSeconds) : runningTime;

        var hasBgm = !string.IsNullOrWhiteSpace(_options.BackgroundMusicPath) && File.Exists(_options.BackgroundMusicPath);
        var burnSubs = _options.BurnHindiSubtitles && File.Exists(srtPath);

        string videoEncodeSection;
        string? subtitleFilter = null;
        if (burnSubs)
        {
            var escapedSrt = srtPath.Replace("\\", "/").Replace(":", "\\:").Replace("'", "\\'");
            var fontSize = isShorts ? 18 : 22;
            var marginV = isShorts ? 80 : 38;
            subtitleFilter = $"subtitles='{escapedSrt}':force_style='FontName=Nirmala UI,FontSize={fontSize},Bold=1,PrimaryColour=&H0000FFFF,OutlineColour=&H00000000,BorderStyle=1,Outline=2,Shadow=1,Alignment=2,MarginV={marginV}'";
            videoEncodeSection = "-c:v libx264 -preset fast -crf 20 -pix_fmt yuv420p";
        }
        else
        {
            videoEncodeSection = "-c:v copy";
        }

        string finalArgs;
        if (hasBgm && subtitleFilter != null)
        {
            finalArgs = $"-y -i \"{mergedNoBgmPath}\" -stream_loop -1 -i \"{_options.BackgroundMusicPath}\" " +
                        $"-filter_complex \"[0:v]{subtitleFilter}[vout];[1:a]volume=0.12[bgm];[0:a][bgm]amix=inputs=2:duration=first:dropout_transition=2[aout]\" " +
                        $"-map \"[vout]\" -map \"[aout]\" {capFlag}{videoEncodeSection} -c:a aac -b:a 192k -movflags +faststart \"{outputVideoPath}\"";
        }
        else if (hasBgm)
        {
            finalArgs = $"-y -i \"{mergedNoBgmPath}\" -stream_loop -1 -i \"{_options.BackgroundMusicPath}\" " +
                        $"-filter_complex \"[1:a]volume=0.12[bgm];[0:a][bgm]amix=inputs=2:duration=first:dropout_transition=2[aout]\" " +
                        $"-map 0:v -map \"[aout]\" {capFlag}-c:v copy -c:a aac -b:a 192k -movflags +faststart \"{outputVideoPath}\"";
        }
        else if (subtitleFilter != null)
        {
            finalArgs = $"-y -i \"{mergedNoBgmPath}\" -vf \"{subtitleFilter}\" " +
                        $"{capFlag}{videoEncodeSection} -c:a copy -movflags +faststart \"{outputVideoPath}\"";
        }
        else
        {
            finalArgs = $"-y -i \"{mergedNoBgmPath}\" {capFlag}-c copy -movflags +faststart \"{outputVideoPath}\"";
        }

        var (finExit, _, finErr) = await ProcessRunner.RunAsync(_options.FfmpegPath, finalArgs, ct);
        if (finExit != 0)
            throw new InvalidOperationException($"FFmpeg finalize failed: {finErr}");

        return new VideoRenderResult
        {
            FinalVideoPath = outputVideoPath,
            VideoDurationSeconds = Math.Round(finalDuration, 2)
        };
    }

    private async Task<decimal> ProbeDurationOrDefaultAsync(string mediaPath, decimal fallbackSeconds, CancellationToken ct)
    {
        var args = $"-v error -show_entries format=duration -of default=noprint_wrappers=1:nokey=1 \"{mediaPath}\"";
        var (exitCode, stdOut, _) = await ProcessRunner.RunAsync(_options.FfprobePath, args, ct);
        if (exitCode == 0 && decimal.TryParse(stdOut, NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed) && parsed > 0)
            return parsed;

        return fallbackSeconds;
    }

    private static string FormatSrtTime(decimal totalSeconds)
    {
        var ts = TimeSpan.FromSeconds((double)totalSeconds);
        return $"{(int)ts.TotalHours:D2}:{ts.Minutes:D2}:{ts.Seconds:D2},{ts.Milliseconds:D3}";
    }
}
