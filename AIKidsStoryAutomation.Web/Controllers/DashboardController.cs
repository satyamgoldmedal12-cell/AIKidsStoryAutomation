using AIKidsStoryAutomation.Core.DTOs;
using AIKidsStoryAutomation.Core.Enums;
using AIKidsStoryAutomation.Core.Interfaces;
using AIKidsStoryAutomation.Web.Models;
using Microsoft.AspNetCore.Mvc;

namespace AIKidsStoryAutomation.Web.Controllers;

public class DashboardController : Controller
{
    private readonly IStoryRepository _repository;

    public DashboardController(IStoryRepository repository)
    {
        _repository = repository;
    }

    [HttpGet]
    public async Task<IActionResult> Index(int? status = null, int page = 1, CancellationToken ct = default)
    {
        StoryStatus? filterStatus = status.HasValue && Enum.IsDefined(typeof(StoryStatus), status.Value)
            ? (StoryStatus)status.Value
            : null;

        var summary = await _repository.GetDashboardSummaryAsync(ct);
        var stories = await _repository.GetListForDashboardAsync(filterStatus, Math.Max(1, page), 15, ct);

        var vm = new DashboardViewModel
        {
            Summary = summary,
            Stories = stories,
            SelectedStatus = filterStatus,
            PageNumber = Math.Max(1, page),
            PageSize = 15
        };

        return View(vm);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateStoryRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Topic))
        {
            TempData["Error"] = "Please enter a story topic.";
            return RedirectToAction(nameof(Index));
        }

        request.CreatedBy = "Admin";
        var storyId = await _repository.CreateStoryAsync(request, ct);

        TempData["Success"] = $"Story #{storyId} queued! AI pipeline will start automatically.";
        return RedirectToAction("Preview", "Story", new { id = storyId });
    }
}
