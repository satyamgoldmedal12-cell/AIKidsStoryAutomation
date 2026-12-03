namespace AIKidsStoryAutomation.Core.Entities;

public class StoryScene
{
    public int SceneId { get; set; }
    public int StoryId { get; set; }
    public int SceneOrder { get; set; }
    public string HindiNarration { get; set; } = string.Empty;
    public string? SubtitleText { get; set; }
    public string VisualPromptEnglish { get; set; } = string.Empty;
    public string? VisualAssetPath { get; set; }
    public string? AudioPath { get; set; }
    public decimal? DurationSeconds { get; set; }
    public bool IsVisualGenerated { get; set; }
    public bool IsAudioGenerated { get; set; }
    public DateTime UpdatedAt { get; set; }
}
