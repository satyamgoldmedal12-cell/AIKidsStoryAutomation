using AIKidsStoryAutomation.Core.Interfaces;
using AIKidsStoryAutomation.Core.Options;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace AIKidsStoryAutomation.Web.Controllers;

public class SettingsController : Controller
{
    private readonly IStoryRepository _repository;
    private readonly IYouTubeUploadService _youTubeService;
    private readonly GeminiOptions _geminiOptions;
    private readonly VisualAiOptions _visualOptions;
    private readonly HindiTtsOptions _ttsOptions;
    private readonly MediaStorageOptions _mediaOptions;
    private readonly YouTubeOptions _youTubeOptions;

    public SettingsController(
        IStoryRepository repository,
        IYouTubeUploadService youTubeService,
        IOptions<GeminiOptions> geminiOptions,
        IOptions<VisualAiOptions> visualOptions,
        IOptions<HindiTtsOptions> ttsOptions,
        IOptions<MediaStorageOptions> mediaOptions,
        IOptions<YouTubeOptions> youTubeOptions)
    {
        _repository = repository;
        _youTubeService = youTubeService;
        _geminiOptions = geminiOptions.Value;
        _visualOptions = visualOptions.Value;
        _ttsOptions = ttsOptions.Value;
        _mediaOptions = mediaOptions.Value;
        _youTubeOptions = youTubeOptions.Value;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct = default)
    {
        var activeChannel = await _repository.GetActiveYouTubeConfigAsync(ct);

        ViewBag.ActiveChannel = activeChannel;
        ViewBag.GeminiModel = _geminiOptions.Model;
        ViewBag.GeminiConfigured = !string.IsNullOrWhiteSpace(_geminiOptions.ApiKey);
        ViewBag.VisualProvider = _visualOptions.Provider;
        ViewBag.ArtStyle = _visualOptions.ArtStyle;
        ViewBag.EnableVideoAnimation = _visualOptions.EnableVideoAnimation;
        ViewBag.FalConfigured = !string.IsNullOrWhiteSpace(_visualOptions.FalApiKey);
        ViewBag.FalVideoModel = _visualOptions.FalVideoModel;
        ViewBag.TtsProvider = _ttsOptions.Provider;
        ViewBag.TtsVoice = _ttsOptions.VoiceName;
        ViewBag.MediaRoot = _mediaOptions.RootPath;
        ViewBag.YouTubeConfigured = !string.IsNullOrWhiteSpace(_youTubeOptions.ClientId) && !string.IsNullOrWhiteSpace(_youTubeOptions.ClientSecret);
        ViewBag.YouTubeRedirectUri = _youTubeOptions.RedirectUri;

        return View();
    }

    [HttpGet]
    public IActionResult ConnectYouTube()
    {
        try
        {
            var state = Guid.NewGuid().ToString("N");
            var authUrl = _youTubeService.BuildAuthorizationUrl(state);
            return Redirect(authUrl);
        }
        catch (Exception ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(Index));
        }
    }

    [HttpGet]
    public async Task<IActionResult> YouTubeCallback(string? code, string? error, CancellationToken ct = default)
    {
        if (!string.IsNullOrWhiteSpace(error) || string.IsNullOrWhiteSpace(code))
        {
            TempData["Error"] = $"YouTube authorization cancelled or failed: {error}";
            return RedirectToAction(nameof(Index));
        }

        try
        {
            var config = await _youTubeService.ExchangeCodeForTokensAsync(code, ct);
            TempData["Success"] = $"YouTube channel '{config.ChannelName}' connected successfully!";
        }
        catch (Exception ex)
        {
            TempData["Error"] = $"Failed to connect YouTube channel: {ex.Message}";
        }

        return RedirectToAction(nameof(Index));
    }
}
