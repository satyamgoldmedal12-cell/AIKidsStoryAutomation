using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using AIKidsStoryAutomation.Core.DTOs;
using AIKidsStoryAutomation.Core.Entities;
using AIKidsStoryAutomation.Core.Interfaces;
using AIKidsStoryAutomation.Core.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AIKidsStoryAutomation.Infrastructure.Services;

public class GeminiStoryAiService : IStoryAiService
{
    private readonly HttpClient _httpClient;
    private readonly GeminiOptions _options;
    private readonly ILogger<GeminiStoryAiService> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public GeminiStoryAiService(
        HttpClient httpClient,
        IOptions<GeminiOptions> options,
        ILogger<GeminiStoryAiService> logger)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<GeneratedStoryResult> GenerateHindiKidsStoryAsync(StoryProject story, CancellationToken ct = default)
    {
        var sceneCount = Math.Clamp(_options.SceneCount, 3, 12);
        var targetDuration = Math.Clamp(_options.TargetDurationSeconds, 15, 300);
        var maxWordsPerScene = Math.Max(10, (int)Math.Floor((targetDuration * 1.9) / sceneCount));

        var feedbackSection = string.IsNullOrWhiteSpace(story.RejectionReason)
            ? string.Empty
            : $"\nIMPORTANT IMPROVEMENT FEEDBACK FROM PREVIOUS VERSION: {story.RejectionReason}\nFix these issues completely in this version.";

        var is2D = _options.ArtStyle.Equals("2D", StringComparison.OrdinalIgnoreCase);
        var styleLabel = is2D
            ? "2D Indian kids cartoon animation (vibrant Panchatantra / classic Disney 2D flat-vector storybook style, clean bold dark outlines, expressive big eyes, bright cheerful colors)"
            : "3D Disney Pixar animation style, vibrant lighting, ultra detailed, colorful kids cartoon";

        var prompt = $$"""
            You are an expert Indian children's storyteller and YouTube {{(is2D ? "2D" : "3D")}} cartoon animation scriptwriter.
            Create a crisp, heartwarming {{targetDuration}}-second Hindi moral story for kids.

            Topic: {{story.Topic}}
            Moral: {{(string.IsNullOrWhiteSpace(story.Moral) ? "Kindness and Honesty" : story.Moral)}}
            Target Age Group: {{story.AgeGroup}}
            Video Format: {{story.VideoFormat}}
            Target Total Video Duration: {{targetDuration}} seconds
            Exact Number of Scenes: {{sceneCount}}{{feedbackSection}}

            RULES:
            1. Write natural, simple, expressive conversational Hindi (Devanagari script) for kids aged {{story.AgeGroup}}.
            2. STRICT DURATION RULE: The entire story MUST finish within {{targetDuration}} seconds when spoken aloud. Keep each scene's `hindiNarration` to 1-2 VERY SHORT sentences (MAXIMUM {{maxWordsPerScene}} Hindi words per scene).
            3. Create a detailed `characterSheet` in English describing each main character's fixed appearance (clothing, colors, age, hairstyle, species) so characters stay 100% consistent across all scenes.
            4. Every scene's `visualPromptEnglish` MUST include the relevant character appearance from `characterSheet`, a clear dynamic action/expression for animation (e.g., running joyfully, smiling and waving, surprised eyes), + "{{styleLabel}}, clean composition, no text, no watermark".
            5. `thumbnailPrompt` must be in English, ultra-expressive {{styleLabel}}, NO TEXT anywhere in the image.
            6. Return ONLY valid JSON matching this exact schema:

            {
              "titleHindi": "Short catchy Hindi title (max 6 words)",
              "storySummary": "2-3 sentence summary in Hindi",
              "characterSheet": "Detailed consistent character descriptions in English",
              "thumbnailPrompt": "Dramatic colorful {{(is2D ? "2D" : "3D")}} cartoon thumbnail visual prompt in English, no text",
              "youTubeTitle": "Catchy Hindi + Hinglish YouTube title under 90 chars",
              "youTubeDescription": "SEO friendly YouTube description in Hindi & English with moral and kids hashtags",
              "youTubeTags": "hindi kids story,moral story in hindi,2d cartoon story,bacchon ki kahani,panchatantra story",
              "scenes": [
                {
                  "sceneOrder": 1,
                  "hindiNarration": "1-2 very short expressive sentences in Devanagari Hindi for narration",
                  "subtitleText": "Short readable Hindi subtitle",
                  "visualPromptEnglish": "Complete colorful {{(is2D ? "2D" : "3D")}} cartoon scene prompt in English including character appearance and lively action"
                }
              ]
            }
            """;

        string? jsonText = null;
        Exception? lastGeminiError = null;

        // 1. Try primary Gemini model + configured fallback models (with fast per-request timeout + retry)
        if (!string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            var modelsToTry = new List<string> { _options.Model };
            if (_options.FallbackModels is { Length: > 0 })
            {
                foreach (var fallback in _options.FallbackModels)
                {
                    if (!string.IsNullOrWhiteSpace(fallback) && !modelsToTry.Contains(fallback, StringComparer.OrdinalIgnoreCase))
                        modelsToTry.Add(fallback);
                }
            }

            foreach (var model in modelsToTry)
            {
                try
                {
                    jsonText = await CallGeminiModelAsync(model, prompt, ct);
                    if (!string.IsNullOrWhiteSpace(jsonText))
                        break;
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
                {
                    lastGeminiError = ex;
                    _logger.LogWarning("Gemini model '{Model}' failed: {Error}. Trying next fallback...", model, ex.Message);
                }
            }
        }

        // 2. If Gemini is experiencing 503/timeout outage, optionally fall back to free keyless text API
        if (string.IsNullOrWhiteSpace(jsonText) && _options.EnableFreeFallbackOnOutage)
        {
            _logger.LogWarning("All Gemini models failed or timed out. Falling back to free Pollinations text API.");
            jsonText = await CallPollinationsTextFallbackAsync(prompt, ct);
        }

        if (string.IsNullOrWhiteSpace(jsonText))
        {
            throw lastGeminiError ?? new InvalidOperationException("Gemini:ApiKey is not configured in appsettings.json.");
        }

        jsonText = StripMarkdownCodeFences(jsonText);

        var result = JsonSerializer.Deserialize<GeneratedStoryResult>(jsonText, JsonOptions)
            ?? throw new InvalidOperationException("Failed to deserialize AI JSON into GeneratedStoryResult.");

        if (result.Scenes.Count == 0)
            throw new InvalidOperationException("AI generated 0 scenes.");

        for (int i = 0; i < result.Scenes.Count; i++)
        {
            result.Scenes[i].SceneOrder = i + 1;
        }

        return result;
    }

    private async Task<string> CallGeminiModelAsync(string model, string prompt, CancellationToken ct)
    {
        var endpoint = $"https://generativelanguage.googleapis.com/v1beta/models/{model}:generateContent?key={_options.ApiKey}";
        var timeoutSeconds = Math.Clamp(_options.RequestTimeoutSeconds, 15, 120);

        var payload = new
        {
            contents = new[]
            {
                new
                {
                    parts = new[] { new { text = prompt } }
                }
            },
            generationConfig = new
            {
                responseMimeType = "application/json",
                temperature = 0.85,
                maxOutputTokens = 4096
            }
        };

        int[] retryDelaysSeconds = [3, 8];

        for (int attempt = 0; attempt <= retryDelaysSeconds.Length; attempt++)
        {
            using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            attemptCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

            try
            {
                using var response = await _httpClient.PostAsJsonAsync(endpoint, payload, attemptCts.Token);
                var rawResponse = await response.Content.ReadAsStringAsync(attemptCts.Token);

                if (response.IsSuccessStatusCode)
                {
                    var geminiEnvelope = JsonSerializer.Deserialize<GeminiResponse>(rawResponse, JsonOptions);
                    var text = geminiEnvelope?.Candidates?.FirstOrDefault()?.Content?.Parts?.FirstOrDefault()?.Text;
                    if (!string.IsNullOrWhiteSpace(text))
                        return text;

                    throw new InvalidOperationException($"Gemini model '{model}' returned an empty response.");
                }

                var statusCode = (int)response.StatusCode;
                var isTransient = statusCode is 429 or 500 or 502 or 503 or 504;

                if (!isTransient || attempt == retryDelaysSeconds.Length)
                    throw new HttpRequestException($"Gemini API error ({statusCode}) for {model}: {rawResponse}");
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                if (attempt == retryDelaysSeconds.Length)
                    throw new TimeoutException($"Gemini model '{model}' timed out after {timeoutSeconds}s.");
            }

            await Task.Delay(TimeSpan.FromSeconds(retryDelaysSeconds[attempt]), ct);
        }

        throw new InvalidOperationException($"Gemini model '{model}' exhausted all retries.");
    }

    private async Task<string> CallPollinationsTextFallbackAsync(string prompt, CancellationToken ct)
    {
        var timeoutSeconds = Math.Clamp(_options.RequestTimeoutSeconds, 20, 90);
        using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        attemptCts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        var payload = new
        {
            model = "openai",
            response_format = new { type = "json_object" },
            messages = new[]
            {
                new { role = "system", content = "You return ONLY strictly valid JSON without markdown fences." },
                new { role = "user", content = prompt }
            }
        };

        using var response = await _httpClient.PostAsJsonAsync("https://text.pollinations.ai/openai", payload, attemptCts.Token);
        var raw = await response.Content.ReadAsStringAsync(attemptCts.Token);

        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"Fallback text API error ({(int)response.StatusCode}): {raw}");

        using var doc = JsonDocument.Parse(raw);
        var content = doc.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString();

        if (string.IsNullOrWhiteSpace(content))
            throw new InvalidOperationException("Fallback text API returned empty content.");

        return content;
    }

    private static string StripMarkdownCodeFences(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            var firstNewLine = trimmed.IndexOf('\n');
            if (firstNewLine >= 0)
                trimmed = trimmed[(firstNewLine + 1)..];
            if (trimmed.EndsWith("```", StringComparison.Ordinal))
                trimmed = trimmed[..^3];
        }
        return trimmed.Trim();
    }

    private sealed class GeminiResponse
    {
        [JsonPropertyName("candidates")]
        public List<GeminiCandidate>? Candidates { get; set; }
    }

    private sealed class GeminiCandidate
    {
        [JsonPropertyName("content")]
        public GeminiContent? Content { get; set; }
    }

    private sealed class GeminiContent
    {
        [JsonPropertyName("parts")]
        public List<GeminiPart>? Parts { get; set; }
    }

    private sealed class GeminiPart
    {
        [JsonPropertyName("text")]
        public string? Text { get; set; }
    }
}
