namespace AIKidsStoryAutomation.Core.Entities;

public class StoryPipelineLog
{
    public long LogId { get; set; }
    public int StoryId { get; set; }
    public string StepName { get; set; } = string.Empty;
    public string LogLevel { get; set; } = "Info";
    public string Message { get; set; } = string.Empty;
    public int? DurationMs { get; set; }
    public DateTime CreatedAt { get; set; }
}
