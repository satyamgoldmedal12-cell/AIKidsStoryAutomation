using AIKidsStoryAutomation.Core.Entities;

namespace AIKidsStoryAutomation.Core.DTOs;

public class StoryPreviewDto
{
    public StoryProject Story { get; set; } = new();
    public List<StoryScene> Scenes { get; set; } = new();
    public List<StoryPipelineLog> Logs { get; set; } = new();
    public List<StoryReviewHistory> ReviewHistory { get; set; } = new();
}
