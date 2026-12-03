namespace AIKidsStoryAutomation.Core.Entities;

public class YouTubeChannelConfig
{
    public int ConfigId { get; set; }
    public string ChannelId { get; set; } = string.Empty;
    public string ChannelName { get; set; } = string.Empty;
    public string AccessToken { get; set; } = string.Empty;
    public string RefreshToken { get; set; } = string.Empty;
    public DateTime TokenExpiry { get; set; }
    // Backward-compatible Dapper mapping if DB column is still named TokenExpiryUtc
    public DateTime TokenExpiryUtc
    {
        get => TokenExpiry;
        set { if (TokenExpiry < new DateTime(2000, 1, 1)) TokenExpiry = value; }
    }
    public bool DefaultMadeForKids { get; set; } = true;
    public bool IsActive { get; set; } = true;
    public DateTime UpdatedAt { get; set; }
}
