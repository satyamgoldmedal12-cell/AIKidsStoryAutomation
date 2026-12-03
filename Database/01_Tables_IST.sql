-- =========================================================================
-- AIKidsStoryAutomation - SQL Server Tables (Indian Standard Time - IST)
-- All DateTime columns store exact IST (UTC+05:30)
-- =========================================================================

IF NOT EXISTS (SELECT 1 FROM sys.databases WHERE name = N'AIKidsStoryAutomationDb')
BEGIN
    CREATE DATABASE AIKidsStoryAutomationDb;
END
GO

USE AIKidsStoryAutomationDb;
GO

-- =========================================================================
-- 1. MASTER TABLE: StoryProjects (IST)
-- =========================================================================
IF OBJECT_ID(N'dbo.StoryProjects', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.StoryProjects
    (
        StoryId                INT IDENTITY(1,1) PRIMARY KEY,
        Topic                  NVARCHAR(300)  NOT NULL,
        Moral                  NVARCHAR(300)  NULL,
        AgeGroup               NVARCHAR(50)   NOT NULL CONSTRAINT DF_StoryProjects_AgeGroup  DEFAULT N'3-8 Years',
        VideoFormat            NVARCHAR(20)   NOT NULL CONSTRAINT DF_StoryProjects_Format    DEFAULT N'Long',

        -- AI Generated Content
        TitleHindi             NVARCHAR(300)  NULL,
        StorySummary           NVARCHAR(MAX)  NULL,
        CharacterSheet         NVARCHAR(MAX)  NULL,
        ThumbnailPrompt        NVARCHAR(1000) NULL,

        -- YouTube Metadata
        YouTubeTitle           NVARCHAR(150)  NULL,
        YouTubeDescription     NVARCHAR(MAX)  NULL,
        YouTubeTags            NVARCHAR(500)  NULL,
        MadeForKids            BIT            NOT NULL CONSTRAINT DF_StoryProjects_Kids      DEFAULT 1,

        -- Rendered Output Paths
        FinalVideoPath         NVARCHAR(500)  NULL,
        ThumbnailPath          NVARCHAR(500)  NULL,
        VideoDurationSeconds   DECIMAL(10,2)  NULL,

        -- Pipeline & Review Tracking
        [Status]               INT            NOT NULL CONSTRAINT DF_StoryProjects_Status    DEFAULT 1,
        RegenerateFromStep     INT            NULL,
        RejectionReason        NVARCHAR(1000) NULL,
        VersionNumber          INT            NOT NULL CONSTRAINT DF_StoryProjects_Version   DEFAULT 1,
        RetryCount             INT            NOT NULL CONSTRAINT DF_StoryProjects_Retry     DEFAULT 0,
        LastErrorMessage       NVARCHAR(MAX)  NULL,

        -- YouTube Scheduling & Publish Info (All IST)
        ScheduledPublishAt     DATETIME2      NULL,
        YouTubeVideoId         NVARCHAR(50)   NULL,
        YouTubeUrl             NVARCHAR(250)  NULL,
        UploadedAt             DATETIME2      NULL,
        PublishedAt            DATETIME2      NULL,

        -- Audit (All IST)
        CreatedBy              NVARCHAR(100)  NOT NULL CONSTRAINT DF_StoryProjects_CreatedBy DEFAULT N'Admin',
        CreatedAt              DATETIME2      NOT NULL CONSTRAINT DF_StoryProjects_CreatedAt DEFAULT (CAST(SYSDATETIMEOFFSET() AT TIME ZONE 'India Standard Time' AS DATETIME2)),
        UpdatedAt              DATETIME2      NOT NULL CONSTRAINT DF_StoryProjects_UpdatedAt DEFAULT (CAST(SYSDATETIMEOFFSET() AT TIME ZONE 'India Standard Time' AS DATETIME2))
    );

    CREATE NONCLUSTERED INDEX IX_StoryProjects_Status_CreatedAt
        ON dbo.StoryProjects ([Status], CreatedAt DESC);

    CREATE NONCLUSTERED INDEX IX_StoryProjects_ScheduledPublish
        ON dbo.StoryProjects ([Status], ScheduledPublishAt)
        WHERE [Status] = 12;
END
GO

-- =========================================================================
-- 2. CHILD TABLE: StoryScenes (IST)
-- =========================================================================
IF OBJECT_ID(N'dbo.StoryScenes', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.StoryScenes
    (
        SceneId                INT IDENTITY(1,1) PRIMARY KEY,
        StoryId                INT            NOT NULL,
        SceneOrder             INT            NOT NULL,
        HindiNarration         NVARCHAR(MAX)  NOT NULL,
        SubtitleText           NVARCHAR(500)  NULL,
        VisualPromptEnglish    NVARCHAR(MAX)  NOT NULL,
        VisualAssetPath        NVARCHAR(500)  NULL,
        AudioPath              NVARCHAR(500)  NULL,
        DurationSeconds        DECIMAL(10,2)  NULL,
        IsVisualGenerated      BIT            NOT NULL CONSTRAINT DF_StoryScenes_IsVisual DEFAULT 0,
        IsAudioGenerated       BIT            NOT NULL CONSTRAINT DF_StoryScenes_IsAudio  DEFAULT 0,
        UpdatedAt              DATETIME2      NOT NULL CONSTRAINT DF_StoryScenes_Updated  DEFAULT (CAST(SYSDATETIMEOFFSET() AT TIME ZONE 'India Standard Time' AS DATETIME2)),

        CONSTRAINT FK_StoryScenes_StoryProjects
            FOREIGN KEY (StoryId) REFERENCES dbo.StoryProjects(StoryId) ON DELETE CASCADE,
        CONSTRAINT UQ_StoryScenes_StoryId_SceneOrder
            UNIQUE (StoryId, SceneOrder)
    );
END
GO

-- =========================================================================
-- 3. PIPELINE LOGS TABLE: StoryPipelineLogs (IST)
-- =========================================================================
IF OBJECT_ID(N'dbo.StoryPipelineLogs', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.StoryPipelineLogs
    (
        LogId                  BIGINT IDENTITY(1,1) PRIMARY KEY,
        StoryId                INT           NOT NULL,
        StepName               NVARCHAR(100) NOT NULL,
        LogLevel               NVARCHAR(20)  NOT NULL CONSTRAINT DF_StoryPipelineLogs_Level   DEFAULT N'Info',
        [Message]              NVARCHAR(MAX) NOT NULL,
        DurationMs             INT           NULL,
        CreatedAt              DATETIME2     NOT NULL CONSTRAINT DF_StoryPipelineLogs_Created DEFAULT (CAST(SYSDATETIMEOFFSET() AT TIME ZONE 'India Standard Time' AS DATETIME2)),

        CONSTRAINT FK_StoryPipelineLogs_StoryProjects
            FOREIGN KEY (StoryId) REFERENCES dbo.StoryProjects(StoryId) ON DELETE CASCADE
    );

    CREATE NONCLUSTERED INDEX IX_StoryPipelineLogs_StoryId_CreatedAt
        ON dbo.StoryPipelineLogs (StoryId, CreatedAt DESC);
END
GO

-- =========================================================================
-- 4. REVIEW AUDIT TABLE: StoryReviewHistory (IST)
-- =========================================================================
IF OBJECT_ID(N'dbo.StoryReviewHistory', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.StoryReviewHistory
    (
        ReviewId               INT IDENTITY(1,1) PRIMARY KEY,
        StoryId                INT            NOT NULL,
        VersionNumber          INT            NOT NULL,
        [Action]               NVARCHAR(20)   NOT NULL,
        RejectionReason        NVARCHAR(1000) NULL,
        RegenerateFromStep     INT            NULL,
        ActionBy               NVARCHAR(100)  NOT NULL CONSTRAINT DF_StoryReviewHistory_By DEFAULT N'Admin',
        ActionAt               DATETIME2      NOT NULL CONSTRAINT DF_StoryReviewHistory_At DEFAULT (CAST(SYSDATETIMEOFFSET() AT TIME ZONE 'India Standard Time' AS DATETIME2)),

        CONSTRAINT FK_StoryReviewHistory_StoryProjects
            FOREIGN KEY (StoryId) REFERENCES dbo.StoryProjects(StoryId) ON DELETE CASCADE
    );
END
GO

-- =========================================================================
-- 5. YOUTUBE OAUTH CONFIG TABLE: YouTubeChannelConfig (IST)
-- =========================================================================
IF OBJECT_ID(N'dbo.YouTubeChannelConfig', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.YouTubeChannelConfig
    (
        ConfigId               INT IDENTITY(1,1) PRIMARY KEY,
        ChannelId              NVARCHAR(100) NOT NULL,
        ChannelName            NVARCHAR(200) NOT NULL,
        AccessToken            NVARCHAR(MAX) NOT NULL,
        RefreshToken           NVARCHAR(MAX) NOT NULL,
        TokenExpiry            DATETIME2     NOT NULL,
        DefaultMadeForKids     BIT           NOT NULL CONSTRAINT DF_YouTubeConfig_Kids    DEFAULT 1,
        IsActive               BIT           NOT NULL CONSTRAINT DF_YouTubeConfig_Active  DEFAULT 1,
        UpdatedAt              DATETIME2     NOT NULL CONSTRAINT DF_YouTubeConfig_Updated DEFAULT (CAST(SYSDATETIMEOFFSET() AT TIME ZONE 'India Standard Time' AS DATETIME2))
    );
END
GO

-- =========================================================================
-- 6. TABLE-VALUED PARAMETER (TVP) FOR BULK SCENE INSERT
-- =========================================================================
IF TYPE_ID(N'dbo.StorySceneTableType') IS NULL
BEGIN
    CREATE TYPE dbo.StorySceneTableType AS TABLE
    (
        SceneOrder             INT           NOT NULL,
        HindiNarration         NVARCHAR(MAX) NOT NULL,
        SubtitleText           NVARCHAR(500) NULL,
        VisualPromptEnglish    NVARCHAR(MAX) NOT NULL
    );
END
GO
