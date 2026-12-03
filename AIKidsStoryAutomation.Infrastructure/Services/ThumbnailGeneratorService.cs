using AIKidsStoryAutomation.Core.Entities;
using AIKidsStoryAutomation.Core.Interfaces;
using AIKidsStoryAutomation.Core.Options;
using Microsoft.Extensions.Options;
using SixLabors.Fonts;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.Processing;

namespace AIKidsStoryAutomation.Infrastructure.Services;

public class ThumbnailGeneratorService : IThumbnailGeneratorService
{
    private readonly IVisualGeneratorService _visualService;
    private readonly MediaStorageOptions _mediaOptions;

    public ThumbnailGeneratorService(
        IVisualGeneratorService visualService,
        IOptions<MediaStorageOptions> mediaOptions)
    {
        _visualService = visualService;
        _mediaOptions = mediaOptions.Value;
    }

    public async Task<string> GenerateThumbnailAsync(StoryProject story, string outputThumbnailPath, CancellationToken ct = default)
    {
        var outputDir = Path.GetDirectoryName(outputThumbnailPath)!;
        Directory.CreateDirectory(outputDir);

        var rawArtworkPath = Path.Combine(outputDir, "thumbnail_raw.png");
        var prompt = !string.IsNullOrWhiteSpace(story.ThumbnailPrompt)
            ? story.ThumbnailPrompt
            : $"{story.CharacterSheet}, dramatic heartwarming moment from {story.Topic}, vibrant colorful YouTube kids thumbnail";

        // Generate 16:9 colorful 2D/3D cartoon artwork (text-free)
        await _visualService.GenerateCartoonImageAsync(prompt, rawArtworkPath, "Long", ct);

        using var image = await Image.LoadAsync(rawArtworkPath, ct);
        image.Mutate(ctx => ctx.Resize(new ResizeOptions
        {
            Size = new Size(1280, 720),
            Mode = ResizeMode.Crop
        }));

        // Add subtle dark bottom gradient strip so bright title pops clearly
        var bannerRect = new RectangleF(0, 500, 1280, 220);
        image.Mutate(ctx => ctx.Fill(Color.FromRgba(0, 0, 0, 135), bannerRect));

        var titleText = !string.IsNullOrWhiteSpace(story.TitleHindi) ? story.TitleHindi : story.Topic;
        var fontFamily = ResolveHindiFontFamily();

        if (fontFamily.HasValue)
        {
            var font = fontFamily.Value.CreateFont(66, FontStyle.Bold);
            var textOptions = new RichTextOptions(font)
            {
                Origin = new PointF(640, 610),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                WrappingLength = 1180
            };

            image.Mutate(ctx => ctx.DrawText(
                textOptions,
                titleText,
                Brushes.Solid(Color.Yellow),
                Pens.Solid(Color.Black, 6f)));
        }

        await image.SaveAsJpegAsync(outputThumbnailPath, ct);
        return outputThumbnailPath;
    }

    private FontFamily? ResolveHindiFontFamily()
    {
        if (!string.IsNullOrWhiteSpace(_mediaOptions.HindiFontPath) && File.Exists(_mediaOptions.HindiFontPath))
        {
            var collection = new FontCollection();
            return collection.Add(_mediaOptions.HindiFontPath);
        }

        // Windows 10/11 includes Nirmala UI (full Devanagari Hindi support)
        string[] preferredFonts = ["Nirmala UI", "Mangal", "Segoe UI", "Arial"];
        foreach (var fontName in preferredFonts)
        {
            if (SystemFonts.TryGet(fontName, out var family))
                return family;
        }

        return SystemFonts.Families.FirstOrDefault();
    }
}
