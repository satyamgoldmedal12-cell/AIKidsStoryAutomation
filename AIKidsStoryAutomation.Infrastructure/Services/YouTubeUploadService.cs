using AIKidsStoryAutomation.Core.DTOs;
using AIKidsStoryAutomation.Core.Entities;
using AIKidsStoryAutomation.Core.Helpers;
using AIKidsStoryAutomation.Core.Interfaces;
using AIKidsStoryAutomation.Core.Options;
using Google.Apis.Auth.OAuth2;
using Google.Apis.Auth.OAuth2.Flows;
using Google.Apis.Auth.OAuth2.Responses;
using Google.Apis.Services;
using Google.Apis.Upload;
using Google.Apis.YouTube.v3;
using Google.Apis.YouTube.v3.Data;
using Microsoft.Extensions.Options;

namespace AIKidsStoryAutomation.Infrastructure.Services;

public class YouTubeUploadService : IYouTubeUploadService
{
    private readonly YouTubeOptions _options;
    private readonly IStoryRepository _repository;

    private static readonly string[] Scopes =
    [
        YouTubeService.Scope.YoutubeUpload,
        YouTubeService.Scope.YoutubeReadonly
    ];

    public YouTubeUploadService(IOptions<YouTubeOptions> options, IStoryRepository repository)
    {
        _options = options.Value;
        _repository = repository;
    }

    public string BuildAuthorizationUrl(string state)
    {
        ValidateOAuthConfig();

        var flow = CreateFlow();
        var request = flow.CreateAuthorizationCodeRequest(_options.RedirectUri);
        request.State = state;

        var uri = request.Build().ToString();
        if (!uri.Contains("access_type=", StringComparison.OrdinalIgnoreCase))
            uri += "&access_type=offline&prompt=consent";

        return uri;
    }

    public async Task<YouTubeChannelConfig> ExchangeCodeForTokensAsync(string code, CancellationToken ct = default)
    {
        ValidateOAuthConfig();

        var flow = CreateFlow();
        var tokenResponse = await flow.ExchangeCodeForTokenAsync("admin", code, _options.RedirectUri, ct);

        var credential = new UserCredential(flow, "admin", tokenResponse);
        var youtube = CreateYouTubeService(credential);

        var channelRequest = youtube.Channels.List("snippet");
        channelRequest.Mine = true;
        var channelResponse = await channelRequest.ExecuteAsync(ct);
        var channel = channelResponse.Items?.FirstOrDefault()
            ?? throw new InvalidOperationException("No YouTube channel found on the authenticated Google account.");

        var config = new YouTubeChannelConfig
        {
            ChannelId = channel.Id,
            ChannelName = channel.Snippet?.Title ?? "My Kids Channel",
            AccessToken = tokenResponse.AccessToken,
            RefreshToken = tokenResponse.RefreshToken ?? string.Empty,
            TokenExpiry = IstClock.Now.AddSeconds(tokenResponse.ExpiresInSeconds ?? 3500),
            DefaultMadeForKids = true,
            IsActive = true
        };

        await _repository.UpsertYouTubeConfigAsync(config, ct);
        return config;
    }

    public async Task<YouTubeUploadResult> UploadScheduledVideoAsync(StoryProject story, YouTubeChannelConfig config, CancellationToken ct = default)
    {
        ValidateOAuthConfig();

        if (string.IsNullOrWhiteSpace(story.FinalVideoPath) || !File.Exists(story.FinalVideoPath))
            throw new FileNotFoundException("Final video file not found for YouTube upload.", story.FinalVideoPath);

        var flow = CreateFlow();
        var hasValidExpiry = config.TokenExpiry >= new DateTime(2000, 1, 1);
        var tokenExpiryUtc = hasValidExpiry
            ? IstClock.ToIstOffset(config.TokenExpiry).UtcDateTime
            : DateTime.UtcNow.AddMinutes(30);

        var tokenResponse = new TokenResponse
        {
            AccessToken = config.AccessToken,
            RefreshToken = config.RefreshToken,
            IssuedUtc = tokenExpiryUtc.AddHours(-1),
            ExpiresInSeconds = 3600
        };

        var credential = new UserCredential(flow, "admin", tokenResponse);

        // Refresh access token if expired or expiring within 5 minutes (IST) and a RefreshToken is available
        var needsRefresh = hasValidExpiry && config.TokenExpiry <= IstClock.Now.AddMinutes(5);
        if (needsRefresh && !string.IsNullOrWhiteSpace(config.RefreshToken))
        {
            var refreshed = await credential.RefreshTokenAsync(ct);
            if (!refreshed)
                throw new InvalidOperationException("Failed to refresh YouTube OAuth token. Please reconnect your YouTube channel in Settings.");

            config.AccessToken = credential.Token.AccessToken;
            if (!string.IsNullOrWhiteSpace(credential.Token.RefreshToken))
                config.RefreshToken = credential.Token.RefreshToken;
            config.TokenExpiry = IstClock.Now.AddSeconds(credential.Token.ExpiresInSeconds ?? 3500);
            await _repository.UpsertYouTubeConfigAsync(config, ct);
        }

        var youtube = CreateYouTubeService(credential);

        // Schedule directly using IST (+05:30) offset
        var publishAtIst = story.ScheduledPublishAt.HasValue && story.ScheduledPublishAt.Value > IstClock.Now.AddMinutes(2)
            ? story.ScheduledPublishAt.Value
            : IstClock.Now.AddMinutes(15);

        var tags = (story.YouTubeTags ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        var video = new Video
        {
            Snippet = new VideoSnippet
            {
                Title = !string.IsNullOrWhiteSpace(story.YouTubeTitle) ? story.YouTubeTitle : story.TitleHindi ?? story.Topic,
                Description = story.YouTubeDescription ?? story.StorySummary ?? story.Topic,
                Tags = tags,
                CategoryId = _options.CategoryId,
                DefaultLanguage = "hi",
                DefaultAudioLanguage = "hi"
            },
            Status = new VideoStatus
            {
                PrivacyStatus = "private",
                PublishAtDateTimeOffset = IstClock.ToIstOffset(publishAtIst),
                SelfDeclaredMadeForKids = story.MadeForKids
            }
        };

        string? uploadedVideoId = null;

        await using (var videoStream = new FileStream(story.FinalVideoPath, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var uploadRequest = youtube.Videos.Insert(video, "snippet,status", videoStream, "video/mp4");
            uploadRequest.ChunkSize = ResumableUpload.MinimumChunkSize * 8;

            uploadRequest.ResponseReceived += uploaded =>
            {
                uploadedVideoId = uploaded.Id;
            };

            var progress = await uploadRequest.UploadAsync(ct);
            if (progress.Status == UploadStatus.Failed)
            {
                throw new InvalidOperationException($"YouTube video upload failed: {progress.Exception?.Message}", progress.Exception);
            }
        }

        if (string.IsNullOrWhiteSpace(uploadedVideoId))
            throw new InvalidOperationException("YouTube upload completed but no VideoId was returned.");

        if (!string.IsNullOrWhiteSpace(story.ThumbnailPath) && File.Exists(story.ThumbnailPath))
        {
            try
            {
                await using var thumbStream = new FileStream(story.ThumbnailPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                var thumbRequest = youtube.Thumbnails.Set(uploadedVideoId, thumbStream, "image/jpeg");
                var thumbResult = await thumbRequest.UploadAsync(ct);
                if (thumbResult.Status == UploadStatus.Failed)
                {
                    await _repository.UpdateStatusAsync(
                        story.StoryId,
                        AIKidsStoryAutomation.Core.Enums.StoryStatus.UploadingToYouTube,
                        "YouTubeThumbnail",
                        $"Video uploaded ({uploadedVideoId}), but custom thumbnail skipped (verify phone number in YouTube Studio -> Settings -> Channel -> Feature eligibility): {thumbResult.Exception?.Message}",
                        logLevel: "Warning",
                        ct: ct);
                }
            }
            catch (Exception ex)
            {
                await _repository.UpdateStatusAsync(
                    story.StoryId,
                    AIKidsStoryAutomation.Core.Enums.StoryStatus.UploadingToYouTube,
                    "YouTubeThumbnail",
                    $"Video uploaded ({uploadedVideoId}), but custom thumbnail skipped: {ex.Message}",
                    logLevel: "Warning",
                    ct: ct);
            }
        }

        return new YouTubeUploadResult
        {
            VideoId = uploadedVideoId,
            VideoUrl = $"https://youtu.be/{uploadedVideoId}"
        };
    }

    private GoogleAuthorizationCodeFlow CreateFlow()
    {
        return new GoogleAuthorizationCodeFlow(new GoogleAuthorizationCodeFlow.Initializer
        {
            ClientSecrets = new ClientSecrets
            {
                ClientId = _options.ClientId,
                ClientSecret = _options.ClientSecret
            },
            Scopes = Scopes
        });
    }

    private static YouTubeService CreateYouTubeService(UserCredential credential)
    {
        return new YouTubeService(new BaseClientService.Initializer
        {
            HttpClientInitializer = credential,
            ApplicationName = "AIKidsStoryAutomation"
        });
    }

    private void ValidateOAuthConfig()
    {
        if (string.IsNullOrWhiteSpace(_options.ClientId) || string.IsNullOrWhiteSpace(_options.ClientSecret))
            throw new InvalidOperationException("YouTube:ClientId and YouTube:ClientSecret must be configured in appsettings.json.");
    }
}
