using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using AIKidsStoryAutomation.Core.Interfaces;
using AIKidsStoryAutomation.Core.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIKidsStoryAutomation.Infrastructure.Services;

public class CartoonVisualGeneratorService : IVisualGeneratorService
{
    private readonly HttpClient _httpClient;
    private readonly VisualAiOptions _options;
    private readonly ILogger<CartoonVisualGeneratorService> _logger;

    private static readonly Regex RetryAfterRegex = new(@"Retry after\s+(\d+)\s*s", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public CartoonVisualGeneratorService(
        HttpClient httpClient,
        IOptions<VisualAiOptions> options,
        ILogger<CartoonVisualGeneratorService> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<string> GenerateCartoonImageAsync(string promptEnglish, string outputImagePath, string videoFormat, CancellationToken ct = default)
    {
        EnsureParentDir(outputImagePath);

        var isShorts = videoFormat.Equals("Shorts", StringComparison.OrdinalIgnoreCase);
        var width = isShorts ? 720 : 1280;
        var height = isShorts ? 1280 : 720;
        var styledPrompt = BuildStyledPrompt(promptEnglish);

        if (_options.Provider.Equals("FalAi", StringComparison.OrdinalIgnoreCase))
        {
            var imageUrl = await GenerateImageUrlViaFalAiAsync(styledPrompt, isShorts, ct);
            var bytes = await _httpClient.GetByteArrayAsync(imageUrl, ct);
            await File.WriteAllBytesAsync(outputImagePath, bytes, ct);
            return outputImagePath;
        }

        byte[] fallbackBytes = _options.Provider.Equals("Cloudflare", StringComparison.OrdinalIgnoreCase)
            ? await GenerateViaCloudflareFluxAsync(styledPrompt, width, height, ct)
            : await GenerateViaPollinationsAsync(styledPrompt, width, height, ct);

        await File.WriteAllBytesAsync(outputImagePath, fallbackBytes, ct);
        return outputImagePath;
    }

    public async Task<string> GenerateSceneVisualAsync(string promptEnglish, string outputBasePathWithoutExt, string videoFormat, CancellationToken ct = default)
    {
        var imagePath = $"{outputBasePathWithoutExt}.png";
        var videoPath = $"{outputBasePathWithoutExt}.mp4";
        EnsureParentDir(imagePath);

        var isShorts = videoFormat.Equals("Shorts", StringComparison.OrdinalIgnoreCase);
        var styledPrompt = BuildStyledPrompt(promptEnglish);

        // Full 2D (or 3D) Animated Video Pipeline via fal.ai: Image Keyframe -> Image-to-Video MP4
        if (_options.Provider.Equals("FalAi", StringComparison.OrdinalIgnoreCase) && _options.EnableVideoAnimation)
        {
            _logger.LogInformation("Generating 2D keyframe image via fal.ai ({Model})...", _options.FalImageModel);
            var hostedImageUrl = await GenerateImageUrlViaFalAiAsync(styledPrompt, isShorts, ct);

            // Save keyframe PNG locally too (for fast preview/fallback)
            var imgBytes = await _httpClient.GetByteArrayAsync(hostedImageUrl, ct);
            await File.WriteAllBytesAsync(imagePath, imgBytes, ct);

            _logger.LogInformation("Animating keyframe into {Dur}s 2D cartoon clip via fal.ai ({Model})...", _options.FalVideoDurationSeconds, _options.FalVideoModel);
            var videoUrl = await GenerateAnimatedVideoUrlViaFalAiAsync(hostedImageUrl, promptEnglish, ct);

            var videoBytes = await _httpClient.GetByteArrayAsync(videoUrl, ct);
            await File.WriteAllBytesAsync(videoPath, videoBytes, ct);
            return videoPath;
        }

        // Static image mode (FalAi image-only, Cloudflare, or Pollinations)
        return await GenerateCartoonImageAsync(promptEnglish, imagePath, videoFormat, ct);
    }

    private string BuildStyledPrompt(string basePrompt)
    {
        if (_options.ArtStyle.Equals("2D", StringComparison.OrdinalIgnoreCase))
        {
            return $"{basePrompt}, vibrant 2D Indian kids cartoon illustration, classic Disney and Panchatantra 2D flat vector animation style, clean bold dark outlines, bright cheerful colors, expressive cute cartoon characters, clean background, no text, no watermark, not 3D";
        }

        return $"{basePrompt}, 3D Pixar Disney animated movie still, soft studio lighting, vibrant kids cartoon colors, 8k render, no text, no watermark";
    }

    // =========================================================================
    // FAL.AI QUEUE REST API (2D Keyframe Image + Full 2D Image-to-Video)
    // =========================================================================
    private async Task<string> GenerateImageUrlViaFalAiAsync(string prompt, bool isShorts, CancellationToken ct)
    {
        ValidateFalKey();

        var payload = new
        {
            prompt,
            image_size = isShorts ? "portrait_16_9" : "landscape_16_9",
            num_images = 1
        };

        using var resultDoc = await SubmitAndPollFalQueueAsync(_options.FalImageModel, payload, ct);

        if (resultDoc.RootElement.TryGetProperty("images", out var imagesEl) &&
            imagesEl.ValueKind == JsonValueKind.Array &&
            imagesEl.GetArrayLength() > 0 &&
            imagesEl[0].TryGetProperty("url", out var urlEl))
        {
            var url = urlEl.GetString();
            if (!string.IsNullOrWhiteSpace(url))
                return url;
        }

        throw new InvalidOperationException($"fal.ai image model '{_options.FalImageModel}' did not return images[0].url. Response: {resultDoc.RootElement}");
    }

    private async Task<string> GenerateAnimatedVideoUrlViaFalAiAsync(string hostedImageUrl, string scenePrompt, CancellationToken ct)
    {
        ValidateFalKey();

        var is2D = _options.ArtStyle.Equals("2D", StringComparison.OrdinalIgnoreCase);
        var motionPrompt = is2D
            ? $"Smooth lively 2D hand-drawn Indian kids cartoon animation, {scenePrompt}, expressive character blinking, smiling, natural playful gestures, consistent vibrant 2D flat colors, clean outlines, gentle camera movement"
            : $"Smooth cinematic 3D Pixar kids cartoon animation, {scenePrompt}, expressive playful character motion, smooth camera movement";

        var negativePrompt = is2D
            ? "blurry, distorted, morphing face, extra limbs, 3d render, photorealistic, text, watermark, subtitle, logo"
            : "blurry, distorted, morphing face, extra limbs, text, watermark, subtitle, logo";

        var payload = new
        {
            prompt = motionPrompt,
            image_url = hostedImageUrl,
            duration = string.IsNullOrWhiteSpace(_options.FalVideoDurationSeconds) ? "5" : _options.FalVideoDurationSeconds,
            negative_prompt = negativePrompt
        };

        using var resultDoc = await SubmitAndPollFalQueueAsync(_options.FalVideoModel, payload, ct);

        if (resultDoc.RootElement.TryGetProperty("video", out var videoEl) &&
            videoEl.TryGetProperty("url", out var urlEl))
        {
            var url = urlEl.GetString();
            if (!string.IsNullOrWhiteSpace(url))
                return url;
        }

        throw new InvalidOperationException($"fal.ai video model '{_options.FalVideoModel}' did not return video.url. Response: {resultDoc.RootElement}");
    }

    private async Task<JsonDocument> SubmitAndPollFalQueueAsync(string modelId, object payload, CancellationToken ct)
    {
        var submitUrl = $"https://queue.fal.run/{modelId.TrimStart('/')}";
        using var submitReq = new HttpRequestMessage(HttpMethod.Post, submitUrl);
        submitReq.Headers.Authorization = new AuthenticationHeaderValue("Key", _options.FalApiKey);
        submitReq.Content = JsonContent.Create(payload);

        using var submitResp = await _httpClient.SendAsync(submitReq, ct);
        var submitJson = await submitResp.Content.ReadAsStringAsync(ct);

        if (!submitResp.IsSuccessStatusCode)
            throw new HttpRequestException($"fal.ai submit error ({(int)submitResp.StatusCode}) for '{modelId}': {submitJson}");

        using var submitDoc = JsonDocument.Parse(submitJson);
        var root = submitDoc.RootElement;

        // If endpoint returned immediate synchronous result (no status_url), return directly
        if (!root.TryGetProperty("status_url", out var statusUrlEl) || !root.TryGetProperty("response_url", out var responseUrlEl))
        {
            return JsonDocument.Parse(submitJson);
        }

        var statusUrl = statusUrlEl.GetString()!;
        var responseUrl = responseUrlEl.GetString()!;

        // Poll queue until COMPLETED (up to 6 minutes for video models)
        var maxPolls = 90; // 90 * 4s = 360s
        for (int poll = 0; poll < maxPolls; poll++)
        {
            await Task.Delay(TimeSpan.FromSeconds(4), ct);

            using var statusReq = new HttpRequestMessage(HttpMethod.Get, statusUrl);
            statusReq.Headers.Authorization = new AuthenticationHeaderValue("Key", _options.FalApiKey);

            using var statusResp = await _httpClient.SendAsync(statusReq, ct);
            var statusJson = await statusResp.Content.ReadAsStringAsync(ct);

            if (!statusResp.IsSuccessStatusCode)
                throw new HttpRequestException($"fal.ai status poll error ({(int)statusResp.StatusCode}): {statusJson}");

            using var statusDoc = JsonDocument.Parse(statusJson);
            var status = statusDoc.RootElement.TryGetProperty("status", out var stEl)
                ? stEl.GetString() ?? string.Empty
                : string.Empty;

            if (status.Equals("COMPLETED", StringComparison.OrdinalIgnoreCase))
            {
                using var resultReq = new HttpRequestMessage(HttpMethod.Get, responseUrl);
                resultReq.Headers.Authorization = new AuthenticationHeaderValue("Key", _options.FalApiKey);

                using var resultResp = await _httpClient.SendAsync(resultReq, ct);
                var resultJson = await resultResp.Content.ReadAsStringAsync(ct);

                if (!resultResp.IsSuccessStatusCode)
                    throw new HttpRequestException($"fal.ai result fetch error ({(int)resultResp.StatusCode}): {resultJson}");

                return JsonDocument.Parse(resultJson);
            }

            if (status.Equals("FAILED", StringComparison.OrdinalIgnoreCase) || status.Equals("CANCELLED", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"fal.ai job failed for '{modelId}': {statusJson}");
            }
        }

        throw new TimeoutException($"fal.ai job for '{modelId}' timed out while waiting for completion.");
    }

    private void ValidateFalKey()
    {
        if (string.IsNullOrWhiteSpace(_options.FalApiKey))
            throw new InvalidOperationException("VisualAi:FalApiKey is not configured in appsettings.json. Get your key at https://fal.ai/dashboard/keys");
    }

    // =========================================================================
    // FREE / FALLBACK PROVIDERS (Pollinations & Cloudflare)
    // =========================================================================
    private async Task<byte[]> GenerateViaPollinationsAsync(string prompt, int width, int height, CancellationToken ct)
    {
        var seed = Random.Shared.Next(1000, 999999);
        var encodedPrompt = Uri.EscapeDataString(prompt);
        var url = $"https://image.pollinations.ai/prompt/{encodedPrompt}?model=flux&width={width}&height={height}&seed={seed}&nologo=true";

        int[] retryDelaysSeconds = [5, 10, 20, 48, 48];
        for (int attempt = 0; attempt <= retryDelaysSeconds.Length; attempt++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (!string.IsNullOrWhiteSpace(_options.PollinationsApiKey))
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.PollinationsApiKey);

            using var response = await _httpClient.SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
                return await response.Content.ReadAsByteArrayAsync(ct);

            var statusCode = (int)response.StatusCode;
            var err = await response.Content.ReadAsStringAsync(ct);

            if (statusCode == 402 && err.Contains("FREE_LIMIT", StringComparison.OrdinalIgnoreCase) && attempt < retryDelaysSeconds.Length)
            {
                var waitSeconds = 47;
                var match = RetryAfterRegex.Match(err);
                if (match.Success && int.TryParse(match.Groups[1].Value, out var parsedSeconds))
                    waitSeconds = Math.Clamp(parsedSeconds + 2, 5, 65);

                _logger.LogInformation("Pollinations free-tier cooldown hit. Waiting {WaitSeconds}s...", waitSeconds);
                await Task.Delay(TimeSpan.FromSeconds(waitSeconds), ct);
                continue;
            }

            var isTransient = statusCode is 429 or 500 or 502 or 503 or 504;
            if (!isTransient || attempt == retryDelaysSeconds.Length)
                throw new HttpRequestException($"Pollinations image API failed ({statusCode}): {err}");

            await Task.Delay(TimeSpan.FromSeconds(retryDelaysSeconds[attempt]), ct);
        }

        throw new InvalidOperationException("Pollinations image generation exhausted all retries.");
    }

    private async Task<byte[]> GenerateViaCloudflareFluxAsync(string prompt, int width, int height, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_options.CloudflareAccountId) || string.IsNullOrWhiteSpace(_options.CloudflareApiToken))
            throw new InvalidOperationException("VisualAi CloudflareAccountId and CloudflareApiToken must be configured.");

        var endpoint = $"https://api.cloudflare.com/client/v4/accounts/{_options.CloudflareAccountId}/ai/run/{_options.CloudflareModel}";
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.CloudflareApiToken);
        request.Content = JsonContent.Create(new { prompt, num_steps = 4, width, height });

        using var response = await _httpClient.SendAsync(request, ct);
        var contentType = response.Content.Headers.ContentType?.MediaType ?? string.Empty;

        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(ct);
            throw new HttpRequestException($"Cloudflare Workers AI failed ({(int)response.StatusCode}): {err}");
        }

        if (contentType.Contains("json", StringComparison.OrdinalIgnoreCase))
        {
            var json = await response.Content.ReadAsStringAsync(ct);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("result", out var resultEl) &&
                resultEl.TryGetProperty("image", out var imageEl))
            {
                var base64 = imageEl.GetString();
                if (!string.IsNullOrWhiteSpace(base64))
                    return Convert.FromBase64String(base64);
            }
            throw new InvalidOperationException($"Unexpected Cloudflare Flux response: {json}");
        }

        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    private static void EnsureParentDir(string filePath)
    {
        var directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);
    }
}
