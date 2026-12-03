using AIKidsStoryAutomation.Core.DTOs;
using AIKidsStoryAutomation.Core.Enums;
using AIKidsStoryAutomation.Core.Helpers;
using AIKidsStoryAutomation.Core.Interfaces;
using AIKidsStoryAutomation.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace AIKidsStoryAutomation.Web.Controllers;

public class StoryController : Controller
{
    private readonly IStoryRepository _repository;

    public StoryController(IStoryRepository repository)
    {
        _repository = repository;
    }

    [HttpGet]
    public async Task<IActionResult> Preview(int id, CancellationToken ct = default)
    {
        var details = await _repository.GetPreviewDetailsAsync(id, ct);
        if (details == null)
            return NotFound();

        return View(details);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(ApproveStoryFormModel form, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(form.YouTubeTitle))
        {
            TempData["Error"] = "YouTube Title is required before approving.";
            return RedirectToAction(nameof(Preview), new { id = form.StoryId });
        }

        if (form.ScheduledPublishAt <= IstClock.Now.AddMinutes(2))
        {
            TempData["Error"] = "Scheduled Publish time must be at least 5 minutes in the future (IST).";
            return RedirectToAction(nameof(Preview), new { id = form.StoryId });
        }

        await _repository.ApproveStoryAsync(new ApproveStoryRequest
        {
            StoryId = form.StoryId,
            YouTubeTitle = form.YouTubeTitle.Trim(),
            YouTubeDescription = form.YouTubeDescription?.Trim() ?? string.Empty,
            YouTubeTags = form.YouTubeTags?.Trim() ?? string.Empty,
            MadeForKids = form.MadeForKids,
            ScheduledPublishAt = form.ScheduledPublishAt,
            ActionBy = "Admin"
        }, ct);

        TempData["Success"] = "Video Approved! Background worker will upload & schedule it on YouTube shortly.";
        return RedirectToAction(nameof(Preview), new { id = form.StoryId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reject(RejectStoryRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.RejectionReason))
            request.RejectionReason = "Needs quality improvement";

        request.ActionBy = "Admin";
        await _repository.RejectStoryAsync(request, ct);

        TempData["Success"] = $"Story rejected and queued for regeneration from step: {(RegenerateStep)request.RegenerateFromStep}.";
        return RedirectToAction(nameof(Preview), new { id = request.StoryId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RetryFailed(int id, int fromStep = 1, CancellationToken ct = default)
    {
        await _repository.RejectStoryAsync(new RejectStoryRequest
        {
            StoryId = id,
            RejectionReason = "Manual retry after failure",
            RegenerateFromStep = fromStep,
            ActionBy = "Admin"
        }, ct);

        TempData["Success"] = $"Story #{id} re-queued for execution.";
        return RedirectToAction(nameof(Preview), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RetryUpload(int id, CancellationToken ct = default)
    {
        await _repository.UpdateStatusAsync(
            id,
            StoryStatus.Approved,
            "YouTubeUpload",
            "Re-queued existing rendered video for YouTube upload (no regeneration).",
            ct: ct);

        TempData["Success"] = $"Story #{id} re-queued for YouTube upload! No video regeneration needed.";
        return RedirectToAction(nameof(Preview), new { id });
    }

    [HttpGet]
    public async Task<IActionResult> StreamVideo(int id, CancellationToken ct = default)
    {
        var details = await _repository.GetPreviewDetailsAsync(id, ct);
        var path = details?.Story.FinalVideoPath;
        if (string.IsNullOrWhiteSpace(path) || !System.IO.File.Exists(path))
            return NotFound();

        return PhysicalFile(path, "video/mp4", enableRangeProcessing: true);
    }

    [HttpGet]
    public async Task<IActionResult> Thumbnail(int id, CancellationToken ct = default)
    {
        var details = await _repository.GetPreviewDetailsAsync(id, ct);
        var path = details?.Story.ThumbnailPath;
        if (string.IsNullOrWhiteSpace(path) || !System.IO.File.Exists(path))
            return NotFound();

        return PhysicalFile(path, "image/jpeg");
    }

    [HttpGet]
    public async Task<IActionResult> SceneImage(int storyId, int sceneOrder, CancellationToken ct = default)
    {
        var details = await _repository.GetPreviewDetailsAsync(storyId, ct);
        var scene = details?.Scenes.FirstOrDefault(s => s.SceneOrder == sceneOrder);
        if (scene == null || string.IsNullOrWhiteSpace(scene.VisualAssetPath))
            return NotFound();

        var imagePath = scene.VisualAssetPath.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)
            ? Path.ChangeExtension(scene.VisualAssetPath, ".png")
            : scene.VisualAssetPath;

        if (!System.IO.File.Exists(imagePath))
            return NotFound();

        return PhysicalFile(imagePath, "image/png");
    }

    [HttpGet]
    public async Task<IActionResult> SceneVideo(int storyId, int sceneOrder, CancellationToken ct = default)
    {
        var details = await _repository.GetPreviewDetailsAsync(storyId, ct);
        var scene = details?.Scenes.FirstOrDefault(s => s.SceneOrder == sceneOrder);
        if (scene == null || string.IsNullOrWhiteSpace(scene.VisualAssetPath)
            || !scene.VisualAssetPath.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)
            || !System.IO.File.Exists(scene.VisualAssetPath))
            return NotFound();

        return PhysicalFile(scene.VisualAssetPath, "video/mp4", enableRangeProcessing: true);
    }

    [HttpGet]
    public async Task<IActionResult> SceneAudio(int storyId, int sceneOrder, CancellationToken ct = default)
    {
        var details = await _repository.GetPreviewDetailsAsync(storyId, ct);
        var scene = details?.Scenes.FirstOrDefault(s => s.SceneOrder == sceneOrder);
        if (scene == null || string.IsNullOrWhiteSpace(scene.AudioPath) || !System.IO.File.Exists(scene.AudioPath))
            return NotFound();

        return PhysicalFile(scene.AudioPath, "audio/mpeg", enableRangeProcessing: true);
    }
}
