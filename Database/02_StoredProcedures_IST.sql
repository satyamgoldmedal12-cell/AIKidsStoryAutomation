-- =========================================================================
-- AIKidsStoryAutomation - Stored Procedures (Indian Standard Time - IST)
-- =========================================================================
USE AIKidsStoryAutomationDb;
GO

-- Helper Scalar Function: Always returns exact IST (UTC+05:30)
CREATE OR ALTER FUNCTION dbo.fn_GetIstNow()
RETURNS DATETIME2
AS
BEGIN
    RETURN CAST(SYSDATETIMEOFFSET() AT TIME ZONE 'India Standard Time' AS DATETIME2);
END
GO

-- =========================================================================
-- SP 1: Create New Story Job
-- =========================================================================
CREATE OR ALTER PROCEDURE dbo.sp_Story_Create
    @Topic        NVARCHAR(300),
    @Moral        NVARCHAR(300) = NULL,
    @AgeGroup     NVARCHAR(50)  = N'3-8 Years',
    @VideoFormat  NVARCHAR(20)  = N'Long',
    @CreatedBy    NVARCHAR(100) = N'Admin'
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @NowIst DATETIME2 = dbo.fn_GetIstNow();

    INSERT INTO dbo.StoryProjects (Topic, Moral, AgeGroup, VideoFormat, [Status], CreatedBy, CreatedAt, UpdatedAt)
    VALUES (@Topic, @Moral, @AgeGroup, @VideoFormat, 1, @CreatedBy, @NowIst, @NowIst);

    DECLARE @NewStoryId INT = CAST(SCOPE_IDENTITY() AS INT);

    INSERT INTO dbo.StoryPipelineLogs (StoryId, StepName, LogLevel, [Message], CreatedAt)
    VALUES (@NewStoryId, N'Queued', N'Info', N'Story created and queued for AI pipeline.', @NowIst);

    SELECT @NewStoryId AS StoryId;
END
GO

-- =========================================================================
-- SP 2: Worker Picks Next Queued / Rejected Story (Concurrency Safe)
-- =========================================================================
CREATE OR ALTER PROCEDURE dbo.sp_Story_GetNextPendingForWorker
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRANSACTION;

    DECLARE @NowIst DATETIME2 = dbo.fn_GetIstNow();
    DECLARE @StoryId INT;
    DECLARE @NextStatus INT;

    SELECT TOP (1)
        @StoryId = StoryId,
        @NextStatus = CASE
                        WHEN [Status] = 9 AND RegenerateFromStep = 2 THEN 3
                        WHEN [Status] = 9 AND RegenerateFromStep = 3 THEN 4
                        WHEN [Status] = 9 AND RegenerateFromStep = 4 THEN 5
                        WHEN [Status] = 9 AND RegenerateFromStep = 5 THEN 6
                        WHEN [Status] = 9 AND RegenerateFromStep = 6 THEN 7
                        ELSE 2
                      END
    FROM dbo.StoryProjects WITH (UPDLOCK, READPAST, ROWLOCK)
    WHERE [Status] IN (1, 9)
    ORDER BY UpdatedAt ASC;

    IF @StoryId IS NOT NULL
    BEGIN
        UPDATE dbo.StoryProjects
        SET [Status] = @NextStatus,
            LastErrorMessage = NULL,
            UpdatedAt = @NowIst
        WHERE StoryId = @StoryId;

        SELECT * FROM dbo.StoryProjects WHERE StoryId = @StoryId;
        SELECT * FROM dbo.StoryScenes   WHERE StoryId = @StoryId ORDER BY SceneOrder ASC;
    END

    COMMIT TRANSACTION;
END
GO

-- =========================================================================
-- SP 3: Update Pipeline Status & Add Log
-- =========================================================================
CREATE OR ALTER PROCEDURE dbo.sp_Story_UpdateStatus
    @StoryId       INT,
    @Status        INT,
    @StepName      NVARCHAR(100),
    @LogLevel      NVARCHAR(20)  = N'Info',
    @Message       NVARCHAR(MAX),
    @DurationMs    INT           = NULL,
    @ErrorMessage  NVARCHAR(MAX) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @NowIst DATETIME2 = dbo.fn_GetIstNow();

    UPDATE dbo.StoryProjects
    SET [Status]         = @Status,
        LastErrorMessage = CASE WHEN @Status = 99 THEN @ErrorMessage ELSE LastErrorMessage END,
        RetryCount       = CASE WHEN @Status = 99 THEN RetryCount + 1 ELSE RetryCount END,
        UpdatedAt        = @NowIst
    WHERE StoryId = @StoryId;

    INSERT INTO dbo.StoryPipelineLogs (StoryId, StepName, LogLevel, [Message], DurationMs, CreatedAt)
    VALUES (@StoryId, @StepName, @LogLevel, @Message, @DurationMs, @NowIst);
END
GO

-- =========================================================================
-- SP 4: Save AI Story + Hindi Script + All Scenes
-- =========================================================================
CREATE OR ALTER PROCEDURE dbo.sp_Story_SaveGeneratedScript
    @StoryId             INT,
    @TitleHindi          NVARCHAR(300),
    @StorySummary        NVARCHAR(MAX),
    @CharacterSheet      NVARCHAR(MAX),
    @ThumbnailPrompt     NVARCHAR(1000),
    @YouTubeTitle        NVARCHAR(150),
    @YouTubeDescription  NVARCHAR(MAX),
    @YouTubeTags         NVARCHAR(500),
    @Scenes              dbo.StorySceneTableType READONLY
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRANSACTION;

    DECLARE @NowIst DATETIME2 = dbo.fn_GetIstNow();

    UPDATE dbo.StoryProjects
    SET TitleHindi         = @TitleHindi,
        StorySummary       = @StorySummary,
        CharacterSheet     = @CharacterSheet,
        ThumbnailPrompt    = @ThumbnailPrompt,
        YouTubeTitle       = @YouTubeTitle,
        YouTubeDescription = @YouTubeDescription,
        YouTubeTags        = @YouTubeTags,
        [Status]           = 4,
        UpdatedAt          = @NowIst
    WHERE StoryId = @StoryId;

    DELETE FROM dbo.StoryScenes WHERE StoryId = @StoryId;

    INSERT INTO dbo.StoryScenes (StoryId, SceneOrder, HindiNarration, SubtitleText, VisualPromptEnglish, UpdatedAt)
    SELECT @StoryId, SceneOrder, HindiNarration, SubtitleText, VisualPromptEnglish, @NowIst
    FROM @Scenes
    ORDER BY SceneOrder ASC;

    INSERT INTO dbo.StoryPipelineLogs (StoryId, StepName, LogLevel, [Message], CreatedAt)
    VALUES (@StoryId, N'HindiScriptCreation', N'Info', N'Story, Hindi script, and scenes saved successfully.', @NowIst);

    COMMIT TRANSACTION;

    SELECT * FROM dbo.StoryScenes WHERE StoryId = @StoryId ORDER BY SceneOrder ASC;
END
GO

-- =========================================================================
-- SP 5: Update Scene 3D Cartoon Visual Path
-- =========================================================================
CREATE OR ALTER PROCEDURE dbo.sp_Scene_UpdateVisual
    @SceneId          INT,
    @VisualAssetPath  NVARCHAR(500)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.StoryScenes
    SET VisualAssetPath   = @VisualAssetPath,
        IsVisualGenerated = 1,
        UpdatedAt         = dbo.fn_GetIstNow()
    WHERE SceneId = @SceneId;
END
GO

-- =========================================================================
-- SP 6: Update Scene Hindi Voice Audio Path & Duration
-- =========================================================================
CREATE OR ALTER PROCEDURE dbo.sp_Scene_UpdateAudio
    @SceneId          INT,
    @AudioPath        NVARCHAR(500),
    @DurationSeconds  DECIMAL(10,2)
AS
BEGIN
    SET NOCOUNT ON;

    UPDATE dbo.StoryScenes
    SET AudioPath        = @AudioPath,
        DurationSeconds  = @DurationSeconds,
        IsAudioGenerated = 1,
        UpdatedAt        = dbo.fn_GetIstNow()
    WHERE SceneId = @SceneId;
END
GO

-- =========================================================================
-- SP 7: Save Final FFmpeg Video & Thumbnail -> ReadyForReview (8)
-- =========================================================================
CREATE OR ALTER PROCEDURE dbo.sp_Story_SaveFinalMedia
    @StoryId               INT,
    @FinalVideoPath        NVARCHAR(500) = NULL,
    @VideoDurationSeconds  DECIMAL(10,2) = NULL,
    @ThumbnailPath         NVARCHAR(500) = NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @NowIst DATETIME2 = dbo.fn_GetIstNow();

    UPDATE dbo.StoryProjects
    SET FinalVideoPath       = COALESCE(@FinalVideoPath, FinalVideoPath),
        VideoDurationSeconds = COALESCE(@VideoDurationSeconds, VideoDurationSeconds),
        ThumbnailPath        = COALESCE(@ThumbnailPath, ThumbnailPath),
        RegenerateFromStep   = NULL,
        [Status]             = 8,
        UpdatedAt            = @NowIst
    WHERE StoryId = @StoryId;

    INSERT INTO dbo.StoryPipelineLogs (StoryId, StepName, LogLevel, [Message], CreatedAt)
    VALUES (@StoryId, N'ReadyForReview', N'Info', N'Final video and thumbnail ready for Admin preview.', @NowIst);
END
GO

-- =========================================================================
-- SP 8: Admin Dashboard Summary Cards
-- =========================================================================
CREATE OR ALTER PROCEDURE dbo.sp_Story_GetDashboardSummary
AS
BEGIN
    SET NOCOUNT ON;

    SELECT
        COUNT(*)                                                          AS TotalStories,
        SUM(CASE WHEN [Status] IN (1,2,3,4,5,6,7,9,11) THEN 1 ELSE 0 END) AS InProgressCount,
        SUM(CASE WHEN [Status] = 8  THEN 1 ELSE 0 END)                    AS ReadyForReviewCount,
        SUM(CASE WHEN [Status] = 10 THEN 1 ELSE 0 END)                    AS ApprovedCount,
        SUM(CASE WHEN [Status] = 12 THEN 1 ELSE 0 END)                    AS ScheduledCount,
        SUM(CASE WHEN [Status] = 13 THEN 1 ELSE 0 END)                    AS PublishedCount,
        SUM(CASE WHEN [Status] = 99 THEN 1 ELSE 0 END)                    AS FailedCount
    FROM dbo.StoryProjects;
END
GO

-- =========================================================================
-- SP 9: Admin Dashboard Paged & Filtered Story List
-- =========================================================================
CREATE OR ALTER PROCEDURE dbo.sp_Story_GetListForDashboard
    @Status      INT = NULL,
    @PageNumber  INT = 1,
    @PageSize    INT = 20
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @Offset INT = (@PageNumber - 1) * @PageSize;

    SELECT
        StoryId,
        Topic,
        TitleHindi,
        YouTubeTitle,
        VideoFormat,
        [Status],
        VersionNumber,
        ThumbnailPath,
        VideoDurationSeconds,
        ScheduledPublishAt,
        YouTubeUrl,
        LastErrorMessage,
        CreatedAt,
        UpdatedAt,
        COUNT(*) OVER() AS TotalCount
    FROM dbo.StoryProjects
    WHERE (@Status IS NULL OR [Status] = @Status)
    ORDER BY UpdatedAt DESC
    OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
END
GO

-- =========================================================================
-- SP 10: Admin Video Preview Page (4 Result Sets)
-- =========================================================================
CREATE OR ALTER PROCEDURE dbo.sp_Story_GetPreviewDetails
    @StoryId INT
AS
BEGIN
    SET NOCOUNT ON;

    SELECT * FROM dbo.StoryProjects WHERE StoryId = @StoryId;
    SELECT * FROM dbo.StoryScenes WHERE StoryId = @StoryId ORDER BY SceneOrder ASC;
    SELECT TOP (30) * FROM dbo.StoryPipelineLogs WHERE StoryId = @StoryId ORDER BY CreatedAt DESC;
    SELECT * FROM dbo.StoryReviewHistory WHERE StoryId = @StoryId ORDER BY ActionAt DESC;
END
GO

-- =========================================================================
-- SP 11: Admin REJECT -> Queue Regeneration
-- =========================================================================
CREATE OR ALTER PROCEDURE dbo.sp_Story_Reject
    @StoryId             INT,
    @RejectionReason     NVARCHAR(1000),
    @RegenerateFromStep  INT = 1,
    @SpecificSceneId     INT = NULL,
    @ActionBy            NVARCHAR(100) = N'Admin'
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRANSACTION;

    DECLARE @NowIst DATETIME2 = dbo.fn_GetIstNow();
    DECLARE @CurrentVersion INT;
    SELECT @CurrentVersion = VersionNumber FROM dbo.StoryProjects WHERE StoryId = @StoryId;

    INSERT INTO dbo.StoryReviewHistory (StoryId, VersionNumber, [Action], RejectionReason, RegenerateFromStep, ActionBy, ActionAt)
    VALUES (@StoryId, @CurrentVersion, N'Rejected', @RejectionReason, @RegenerateFromStep, @ActionBy, @NowIst);

    IF @RegenerateFromStep = 3
    BEGIN
        UPDATE dbo.StoryScenes
        SET IsVisualGenerated = 0, VisualAssetPath = NULL, UpdatedAt = @NowIst
        WHERE StoryId = @StoryId AND (@SpecificSceneId IS NULL OR SceneId = @SpecificSceneId);
    END
    ELSE IF @RegenerateFromStep = 4
    BEGIN
        UPDATE dbo.StoryScenes
        SET IsAudioGenerated = 0, AudioPath = NULL, DurationSeconds = NULL, UpdatedAt = @NowIst
        WHERE StoryId = @StoryId AND (@SpecificSceneId IS NULL OR SceneId = @SpecificSceneId);
    END

    UPDATE dbo.StoryProjects
    SET [Status]           = 9,
        RegenerateFromStep = @RegenerateFromStep,
        RejectionReason    = @RejectionReason,
        VersionNumber      = VersionNumber + 1,
        FinalVideoPath     = CASE WHEN @RegenerateFromStep <= 5 THEN NULL ELSE FinalVideoPath END,
        ThumbnailPath      = CASE WHEN @RegenerateFromStep IN (1, 6) THEN NULL ELSE ThumbnailPath END,
        LastErrorMessage   = NULL,
        UpdatedAt          = @NowIst
    WHERE StoryId = @StoryId;

    INSERT INTO dbo.StoryPipelineLogs (StoryId, StepName, LogLevel, [Message], CreatedAt)
    VALUES (@StoryId, N'Rejected', N'Warning', CONCAT(N'Rejected by ', @ActionBy, N'. Reason: ', @RejectionReason), @NowIst);

    COMMIT TRANSACTION;
END
GO

-- =========================================================================
-- SP 12: Admin APPROVE -> Queue YouTube Upload & Scheduled Publish (IST)
-- =========================================================================
CREATE OR ALTER PROCEDURE dbo.sp_Story_Approve
    @StoryId             INT,
    @YouTubeTitle        NVARCHAR(150),
    @YouTubeDescription  NVARCHAR(MAX),
    @YouTubeTags         NVARCHAR(500),
    @MadeForKids         BIT = 1,
    @ScheduledPublishAt  DATETIME2,
    @ActionBy            NVARCHAR(100) = N'Admin'
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRANSACTION;

    DECLARE @NowIst DATETIME2 = dbo.fn_GetIstNow();
    DECLARE @CurrentVersion INT;
    SELECT @CurrentVersion = VersionNumber FROM dbo.StoryProjects WHERE StoryId = @StoryId;

    UPDATE dbo.StoryProjects
    SET YouTubeTitle       = @YouTubeTitle,
        YouTubeDescription = @YouTubeDescription,
        YouTubeTags        = @YouTubeTags,
        MadeForKids        = @MadeForKids,
        ScheduledPublishAt = @ScheduledPublishAt,
        [Status]           = 10,
        UpdatedAt          = @NowIst
    WHERE StoryId = @StoryId AND [Status] = 8;

    IF @@ROWCOUNT = 0
    BEGIN
        ROLLBACK TRANSACTION;
        THROW 50001, 'Story is not in ReadyForReview state and cannot be approved.', 1;
    END

    INSERT INTO dbo.StoryReviewHistory (StoryId, VersionNumber, [Action], ActionBy, ActionAt)
    VALUES (@StoryId, @CurrentVersion, N'Approved', @ActionBy, @NowIst);

    INSERT INTO dbo.StoryPipelineLogs (StoryId, StepName, LogLevel, [Message], CreatedAt)
    VALUES (@StoryId, N'Approved', N'Info', CONCAT(N'Approved by ', @ActionBy, N'. Scheduled IST: ', CONVERT(NVARCHAR(30), @ScheduledPublishAt, 120)), @NowIst);

    COMMIT TRANSACTION;
END
GO

-- =========================================================================
-- SP 13: Worker Picks Next Approved Video for YouTube Upload
-- =========================================================================
CREATE OR ALTER PROCEDURE dbo.sp_Story_GetNextApprovedForUpload
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRANSACTION;

    DECLARE @NowIst DATETIME2 = dbo.fn_GetIstNow();
    DECLARE @StoryId INT;

    SELECT TOP (1) @StoryId = StoryId
    FROM dbo.StoryProjects WITH (UPDLOCK, READPAST, ROWLOCK)
    WHERE [Status] = 10
    ORDER BY ScheduledPublishAt ASC, UpdatedAt ASC;

    IF @StoryId IS NOT NULL
    BEGIN
        UPDATE dbo.StoryProjects
        SET [Status]  = 11,
            UpdatedAt = @NowIst
        WHERE StoryId = @StoryId;

        SELECT * FROM dbo.StoryProjects WHERE StoryId = @StoryId;
    END

    COMMIT TRANSACTION;
END
GO

-- =========================================================================
-- SP 14: Mark Video as Uploaded & Scheduled on YouTube
-- =========================================================================
CREATE OR ALTER PROCEDURE dbo.sp_Story_MarkYouTubeScheduled
    @StoryId         INT,
    @YouTubeVideoId  NVARCHAR(50),
    @YouTubeUrl      NVARCHAR(250)
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @NowIst DATETIME2 = dbo.fn_GetIstNow();

    UPDATE dbo.StoryProjects
    SET YouTubeVideoId = @YouTubeVideoId,
        YouTubeUrl     = @YouTubeUrl,
        UploadedAt     = @NowIst,
        [Status]       = 12,
        UpdatedAt      = @NowIst
    WHERE StoryId = @StoryId;

    INSERT INTO dbo.StoryPipelineLogs (StoryId, StepName, LogLevel, [Message], CreatedAt)
    VALUES (@StoryId, N'YouTubeUpload', N'Info', CONCAT(N'Uploaded & scheduled on YouTube. VideoId: ', @YouTubeVideoId), @NowIst);
END
GO

-- =========================================================================
-- SP 15: Auto-Mark Scheduled Videos as Published (IST comparison)
-- =========================================================================
CREATE OR ALTER PROCEDURE dbo.sp_Story_SyncPublishedStatus
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @NowIst DATETIME2 = dbo.fn_GetIstNow();

    UPDATE dbo.StoryProjects
    SET [Status]    = 13,
        PublishedAt = ScheduledPublishAt,
        UpdatedAt   = @NowIst
    WHERE [Status] = 12
      AND ScheduledPublishAt IS NOT NULL
      AND ScheduledPublishAt <= @NowIst;

    SELECT @@ROWCOUNT AS NewlyPublishedCount;
END
GO

-- =========================================================================
-- SP 16: YouTube OAuth Token Upsert & Get Active Config (IST)
-- =========================================================================
CREATE OR ALTER PROCEDURE dbo.sp_YouTubeConfig_Upsert
    @ChannelId           NVARCHAR(100),
    @ChannelName         NVARCHAR(200),
    @AccessToken         NVARCHAR(MAX),
    @RefreshToken        NVARCHAR(MAX),
    @TokenExpiry         DATETIME2,
    @DefaultMadeForKids  BIT = 1
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @NowIst DATETIME2 = dbo.fn_GetIstNow();

    IF EXISTS (SELECT 1 FROM dbo.YouTubeChannelConfig WHERE ChannelId = @ChannelId)
    BEGIN
        UPDATE dbo.YouTubeChannelConfig
        SET ChannelName        = @ChannelName,
            AccessToken        = @AccessToken,
            RefreshToken       = @RefreshToken,
            TokenExpiry        = @TokenExpiry,
            DefaultMadeForKids = @DefaultMadeForKids,
            IsActive           = 1,
            UpdatedAt          = @NowIst
        WHERE ChannelId = @ChannelId;
    END
    ELSE
    BEGIN
        UPDATE dbo.YouTubeChannelConfig SET IsActive = 0;

        INSERT INTO dbo.YouTubeChannelConfig (ChannelId, ChannelName, AccessToken, RefreshToken, TokenExpiry, DefaultMadeForKids, IsActive, UpdatedAt)
        VALUES (@ChannelId, @ChannelName, @AccessToken, @RefreshToken, @TokenExpiry, @DefaultMadeForKids, 1, @NowIst);
    END
END
GO

CREATE OR ALTER PROCEDURE dbo.sp_YouTubeConfig_GetActive
AS
BEGIN
    SET NOCOUNT ON;

    SELECT TOP (1) *
    FROM dbo.YouTubeChannelConfig
    WHERE IsActive = 1
    ORDER BY UpdatedAt DESC;
END
GO
