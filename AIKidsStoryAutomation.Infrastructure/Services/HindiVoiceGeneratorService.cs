using System.Globalization;
using System.Net.Http.Json;
using System.Security;
using System.Text;
using AIKidsStoryAutomation.Core.DTOs;
using AIKidsStoryAutomation.Core.Interfaces;
using AIKidsStoryAutomation.Core.Options;
using Microsoft.Extensions.Options;

namespace AIKidsStoryAutomation.Infrastructure.Services;

public class HindiVoiceGeneratorService : IHindiVoiceService
{
    private readonly HttpClient _httpClient;
    private readonly HindiTtsOptions _ttsOptions;
    private readonly MediaStorageOptions _mediaOptions;

    public HindiVoiceGeneratorService(
        HttpClient httpClient,
        IOptions<HindiTtsOptions> ttsOptions,
        IOptions<MediaStorageOptions> mediaOptions)
    {
        _httpClient = httpClient;
        _ttsOptions = ttsOptions.Value;
        _mediaOptions = mediaOptions.Value;
    }

    public async Task<VoiceGenerationResult> GenerateHindiVoiceAsync(string hindiText, string outputAudioPath, CancellationToken ct = default)
    {
        var directory = Path.GetDirectoryName(outputAudioPath);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        if (_ttsOptions.Provider.Equals("ElevenLabs", StringComparison.OrdinalIgnoreCase))
        {
            await GenerateViaElevenLabsAsync(hindiText, outputAudioPath, ct);
        }
        else if (_ttsOptions.Provider.Equals("Azure", StringComparison.OrdinalIgnoreCase))
        {
            await GenerateViaAzureRestAsync(hindiText, outputAudioPath, ct);
        }
        else
        {
            await GenerateViaEdgeTtsCliAsync(hindiText, outputAudioPath, ct);
        }

        var duration = await ProbeAudioDurationSecondsAsync(outputAudioPath, ct);
        return new VoiceGenerationResult
        {
            AudioPath = outputAudioPath,
            DurationSeconds = duration
        };
    }

    private async Task GenerateViaElevenLabsAsync(string hindiText, string outputAudioPath, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_ttsOptions.ElevenLabsApiKey))
            throw new InvalidOperationException("HindiTts:ElevenLabsApiKey is not configured in appsettings.json.");

        var voiceId = string.IsNullOrWhiteSpace(_ttsOptions.ElevenLabsVoiceId)
            ? "pNInz6obpgDQGcFmaJgB"
            : _ttsOptions.ElevenLabsVoiceId;

        var endpoint = $"https://api.elevenlabs.io/v1/text-to-speech/{voiceId}";
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Add("xi-api-key", _ttsOptions.ElevenLabsApiKey);
        request.Headers.Add("Accept", "audio/mpeg");
        request.Content = JsonContent.Create(new
        {
            text = hindiText,
            model_id = string.IsNullOrWhiteSpace(_ttsOptions.ElevenLabsModelId) ? "eleven_multilingual_v2" : _ttsOptions.ElevenLabsModelId,
            voice_settings = new
            {
                stability = 0.45,
                similarity_boost = 0.78,
                style = 0.35,
                use_speaker_boost = true
            }
        });

        using var response = await _httpClient.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(ct);
            throw new HttpRequestException($"ElevenLabs TTS failed ({(int)response.StatusCode}): {err}");
        }

        var audioBytes = await response.Content.ReadAsByteArrayAsync(ct);
        await File.WriteAllBytesAsync(outputAudioPath, audioBytes, ct);
    }

    private async Task GenerateViaAzureRestAsync(string hindiText, string outputAudioPath, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_ttsOptions.AzureSubscriptionKey))
            throw new InvalidOperationException("HindiTts:AzureSubscriptionKey is not configured in appsettings.json.");

        var endpoint = $"https://{_ttsOptions.AzureRegion}.tts.speech.microsoft.com/cognitiveservices/v1";
        var escapedText = SecurityElement.Escape(hindiText);

        var ssml = $"""
            <speak version='1.0' xml:lang='hi-IN'>
                <voice xml:lang='hi-IN' name='{_ttsOptions.VoiceName}'>
                    <prosody rate='{_ttsOptions.SpeechRate}'>{escapedText}</prosody>
                </voice>
            </speak>
            """;

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Headers.Add("Ocp-Apim-Subscription-Key", _ttsOptions.AzureSubscriptionKey);
        request.Headers.Add("X-Microsoft-OutputFormat", "audio-24khz-96kbitrate-mono-mp3");
        request.Headers.Add("User-Agent", "AIKidsStoryAutomation");
        request.Content = new StringContent(ssml, Encoding.UTF8, "application/ssml+xml");

        using var response = await _httpClient.SendAsync(request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(ct);
            throw new HttpRequestException($"Azure Speech TTS failed ({(int)response.StatusCode}): {err}");
        }

        var audioBytes = await response.Content.ReadAsByteArrayAsync(ct);
        await File.WriteAllBytesAsync(outputAudioPath, audioBytes, ct);
    }

    private async Task GenerateViaEdgeTtsCliAsync(string hindiText, string outputAudioPath, CancellationToken ct)
    {
        var tempTextFile = Path.Combine(Path.GetTempPath(), $"tts_{Guid.NewGuid():N}.txt");
        try
        {
            await File.WriteAllTextAsync(tempTextFile, hindiText, new UTF8Encoding(false), ct);
            var args = $"--voice \"{_ttsOptions.VoiceName}\" --rate=\"{_ttsOptions.SpeechRate}\" --file \"{tempTextFile}\" --write-media \"{outputAudioPath}\"";

            var (exitCode, _, stdErr) = await ProcessRunner.RunAsync(_ttsOptions.EdgeTtsExecutable, args, ct);
            if (exitCode != 0 || !File.Exists(outputAudioPath))
            {
                throw new InvalidOperationException(
                    $"edge-tts failed (exit {exitCode}). Make sure Python edge-tts is installed (`pip install edge-tts`). Error: {stdErr}");
            }
        }
        finally
        {
            if (File.Exists(tempTextFile))
                File.Delete(tempTextFile);
        }
    }

    private async Task<decimal> ProbeAudioDurationSecondsAsync(string audioPath, CancellationToken ct)
    {
        var args = $"-v error -show_entries format=duration -of default=noprint_wrappers=1:nokey=1 \"{audioPath}\"";
        var (exitCode, stdOut, stdErr) = await ProcessRunner.RunAsync(_mediaOptions.FfprobePath, args, ct);

        if (exitCode != 0 || !decimal.TryParse(stdOut, NumberStyles.Any, CultureInfo.InvariantCulture, out var seconds))
        {
            throw new InvalidOperationException($"ffprobe could not read audio duration for '{audioPath}'. Error: {stdErr}");
        }

        return Math.Round(seconds, 2);
    }
}
