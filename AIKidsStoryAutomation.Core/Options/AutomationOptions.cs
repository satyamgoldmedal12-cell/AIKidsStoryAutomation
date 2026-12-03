namespace AIKidsStoryAutomation.Core.Options;

public class MediaStorageOptions
{
    public const string SectionName = "MediaStorage";
    public string RootPath { get; set; } = @"C:\AIKidsMedia";
    public string FfmpegPath { get; set; } = "ffmpeg";
    public string FfprobePath { get; set; } = "ffprobe";
    public string? BackgroundMusicPath { get; set; }
    public string? HindiFontPath { get; set; }
    public int MaxVideoDurationSeconds { get; set; } = 30;
    public bool BurnHindiSubtitles { get; set; } = true;
}

public class GeminiOptions
{
    public const string SectionName = "Gemini";
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "gemini-3.8-flash";
    public string[] FallbackModels { get; set; } = ["gemini-2.5-flash-lite"];
    public int RequestTimeoutSeconds { get; set; } = 45;
    public bool EnableFreeFallbackOnOutage { get; set; } = true;
    public int SceneCount { get; set; } = 4;
    public int TargetDurationSeconds { get; set; } = 30;
    public string ArtStyle { get; set; } = "2D"; // "2D" (Indian Cartoon) or "3D"
}

public class VisualAiOptions
{
    public const string SectionName = "VisualAi";
    /// <summary>
    /// Supported: "FalAi" (Full 2D Animated Video via Flux + Kling/Hailuo), "Pollinations", "Cloudflare"
    /// </summary>
    public string Provider { get; set; } = "FalAi";
    public string ArtStyle { get; set; } = "2D"; // "2D" or "3D"
    public bool EnableVideoAnimation { get; set; } = true;

    // fal.ai Settings (1 API key for both 2D Image & 2D Video Animation)
    public string FalApiKey { get; set; } = string.Empty;
    public string FalImageModel { get; set; } = "fal-ai/flux/schnell";
    public string FalVideoModel { get; set; } = "fal-ai/kling-video/v2.1/standard/image-to-video";
    public string FalVideoDurationSeconds { get; set; } = "5";

    // Free / Fallback Providers
    public string PollinationsApiKey { get; set; } = string.Empty;
    public string CloudflareAccountId { get; set; } = string.Empty;
    public string CloudflareApiToken { get; set; } = string.Empty;
    public string CloudflareModel { get; set; } = "@cf/black-forest-labs/flux-1-schnell";
}

public class HindiTtsOptions
{
    public const string SectionName = "HindiTts";
    /// <summary>
    /// Supported: "EdgeTts" (free CLI), "Azure" (Free F0 REST API), "ElevenLabs" (Expressive Kids Hindi Storytelling)
    /// </summary>
    public string Provider { get; set; } = "EdgeTts";
    public string VoiceName { get; set; } = "hi-IN-SwaraNeural";
    public string SpeechRate { get; set; } = "-5%";
    public string AzureSubscriptionKey { get; set; } = string.Empty;
    public string AzureRegion { get; set; } = "centralindia";
    public string EdgeTtsExecutable { get; set; } = "edge-tts";
    public string ElevenLabsApiKey { get; set; } = string.Empty;
    public string ElevenLabsVoiceId { get; set; } = "pNInz6obpgDQGcFmaJgB"; // Default expressive multilingual voice (replace with preferred Hindi storyteller voice ID)
    public string ElevenLabsModelId { get; set; } = "eleven_multilingual_v2";
}

public class YouTubeOptions
{
    public const string SectionName = "YouTube";
    public string ClientId { get; set; } = string.Empty;
    public string ClientSecret { get; set; } = string.Empty;
    public string RedirectUri { get; set; } = "https://localhost:7001/Settings/YouTubeCallback";
    public string CategoryId { get; set; } = "24"; // Entertainment (1 = Film & Animation, 27 = Education)
}

public class WorkerOptions
{
    public const string SectionName = "Worker";
    public bool Enabled { get; set; } = true;
    public int PollIntervalSeconds { get; set; } = 10;
    public int UploadPollIntervalSeconds { get; set; } = 15;
}
