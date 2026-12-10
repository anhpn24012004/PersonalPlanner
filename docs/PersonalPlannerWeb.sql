IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [AspNetRoles] (
        [Id] nvarchar(450) NOT NULL,
        [Name] nvarchar(256) NULL,
        [NormalizedName] nvarchar(256) NULL,
        [ConcurrencyStamp] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetRoles] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [AspNetUsers] (
        [Id] nvarchar(450) NOT NULL,
        [FullName] nvarchar(120) NOT NULL,
        [TimeZone] nvarchar(80) NOT NULL,
        [Disabled] bit NOT NULL,
        [DarkMode] bit NOT NULL,
        [NotificationsEnabled] bit NOT NULL,
        [Avatar] varbinary(max) NULL,
        [LastLoginAt] datetime2 NULL,
        [UserName] nvarchar(256) NULL,
        [NormalizedUserName] nvarchar(256) NULL,
        [Email] nvarchar(256) NULL,
        [NormalizedEmail] nvarchar(256) NULL,
        [EmailConfirmed] bit NOT NULL,
        [PasswordHash] nvarchar(max) NULL,
        [SecurityStamp] nvarchar(max) NULL,
        [ConcurrencyStamp] nvarchar(max) NULL,
        [PhoneNumber] nvarchar(max) NULL,
        [PhoneNumberConfirmed] bit NOT NULL,
        [TwoFactorEnabled] bit NOT NULL,
        [LockoutEnd] datetimeoffset NULL,
        [LockoutEnabled] bit NOT NULL,
        [AccessFailedCount] int NOT NULL,
        CONSTRAINT [PK_AspNetUsers] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [AuditEvents] (
        [Id] bigint NOT NULL IDENTITY,
        [UserId] nvarchar(450) NULL,
        [EventType] nvarchar(80) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_AuditEvents] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [SystemOptions] (
        [Id] int NOT NULL,
        [DailyAiLimit] int NULL,
        CONSTRAINT [PK_SystemOptions] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [AspNetRoleClaims] (
        [Id] int NOT NULL IDENTITY,
        [RoleId] nvarchar(450) NOT NULL,
        [ClaimType] nvarchar(max) NULL,
        [ClaimValue] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetRoleClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AspNetRoleClaims_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [AiDrafts] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] nvarchar(450) NOT NULL,
        [Day] date NOT NULL,
        [Json] nvarchar(max) NOT NULL,
        [Source] nvarchar(max) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [ConfirmedAt] datetime2 NULL,
        [SavedCount] int NOT NULL,
        [Version] rowversion NOT NULL,
        CONSTRAINT [PK_AiDrafts] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AiDrafts_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [AiHistory] (
        [Id] bigint NOT NULL IDENTITY,
        [UserId] nvarchar(450) NOT NULL,
        [Prompt] nvarchar(max) NOT NULL,
        [Day] date NOT NULL,
        [Provider] nvarchar(max) NOT NULL,
        [Model] nvarchar(max) NOT NULL,
        [Status] nvarchar(max) NOT NULL,
        [InputTokens] int NULL,
        [OutputTokens] int NULL,
        [Error] nvarchar(max) NULL,
        [DraftId] uniqueidentifier NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CompletedAt] datetime2 NULL,
        [Hidden] bit NOT NULL,
        CONSTRAINT [PK_AiHistory] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AiHistory_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [AspNetUserClaims] (
        [Id] int NOT NULL IDENTITY,
        [UserId] nvarchar(450) NOT NULL,
        [ClaimType] nvarchar(max) NULL,
        [ClaimValue] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetUserClaims] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_AspNetUserClaims_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [AspNetUserLogins] (
        [LoginProvider] nvarchar(450) NOT NULL,
        [ProviderKey] nvarchar(450) NOT NULL,
        [ProviderDisplayName] nvarchar(max) NULL,
        [UserId] nvarchar(450) NOT NULL,
        CONSTRAINT [PK_AspNetUserLogins] PRIMARY KEY ([LoginProvider], [ProviderKey]),
        CONSTRAINT [FK_AspNetUserLogins_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [AspNetUserRoles] (
        [UserId] nvarchar(450) NOT NULL,
        [RoleId] nvarchar(450) NOT NULL,
        CONSTRAINT [PK_AspNetUserRoles] PRIMARY KEY ([UserId], [RoleId]),
        CONSTRAINT [FK_AspNetUserRoles_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_AspNetUserRoles_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [AspNetUserTokens] (
        [UserId] nvarchar(450) NOT NULL,
        [LoginProvider] nvarchar(450) NOT NULL,
        [Name] nvarchar(450) NOT NULL,
        [Value] nvarchar(max) NULL,
        CONSTRAINT [PK_AspNetUserTokens] PRIMARY KEY ([UserId], [LoginProvider], [Name]),
        CONSTRAINT [FK_AspNetUserTokens_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [Categories] (
        [Id] int NOT NULL IDENTITY,
        [UserId] nvarchar(450) NOT NULL,
        [Description] nvarchar(max) NOT NULL,
        [Level] nvarchar(max) NOT NULL,
        [Objective] nvarchar(max) NOT NULL,
        [Name] nvarchar(80) NOT NULL,
        [Color] nvarchar(7) NOT NULL,
        [Icon] nvarchar(10) NOT NULL,
        [Kind] int NOT NULL,
        CONSTRAINT [PK_Categories] PRIMARY KEY ([Id]),
        CONSTRAINT [AK_Categories_UserId_Id] UNIQUE ([UserId], [Id]),
        CONSTRAINT [FK_Categories_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [DailyReviews] (
        [Id] int NOT NULL IDENTITY,
        [UserId] nvarchar(450) NOT NULL,
        [Day] datetime2 NOT NULL,
        [Focus] int NOT NULL,
        [Energy] int NOT NULL,
        [Understanding] int NOT NULL,
        [Satisfaction] int NOT NULL,
        [Learned] nvarchar(max) NOT NULL,
        [Unclear] nvarchar(max) NOT NULL,
        [Mistakes] nvarchar(max) NOT NULL,
        [Vocabulary] nvarchar(max) NOT NULL,
        [Distractions] nvarchar(max) NOT NULL,
        [Improvements] nvarchar(max) NOT NULL,
        [ToReview] nvarchar(max) NOT NULL,
        CONSTRAINT [PK_DailyReviews] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Review_Scores] CHECK ([Focus] BETWEEN 0 AND 10 AND [Energy] BETWEEN 0 AND 10 AND [Understanding] BETWEEN 0 AND 10 AND [Satisfaction] BETWEEN 0 AND 10),
        CONSTRAINT [FK_DailyReviews_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [RefreshTokens] (
        [Id] uniqueidentifier NOT NULL,
        [UserId] nvarchar(450) NOT NULL,
        [TokenHash] varchar(64) NOT NULL,
        [JwtId] varchar(32) NOT NULL,
        [TokenFamilyId] uniqueidentifier NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [ExpiresAt] datetime2 NOT NULL,
        [RevokedAt] datetime2 NULL,
        [ReplacedByTokenId] uniqueidentifier NULL,
        [Persistent] bit NOT NULL,
        CONSTRAINT [PK_RefreshTokens] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_RefreshTokens_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [ScheduleTemplates] (
        [Id] int NOT NULL IDENTITY,
        [UserId] nvarchar(450) NOT NULL,
        [Name] nvarchar(100) NOT NULL,
        CONSTRAINT [PK_ScheduleTemplates] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ScheduleTemplates_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [Goals] (
        [Id] int NOT NULL IDENTITY,
        [UserId] nvarchar(450) NOT NULL,
        [CategoryId] int NULL,
        [Title] nvarchar(max) NOT NULL,
        [Description] nvarchar(max) NOT NULL,
        [StartsOn] datetime2 NOT NULL,
        [DueOn] datetime2 NOT NULL,
        [Period] int NOT NULL,
        [Metric] int NOT NULL,
        [Target] int NOT NULL,
        CONSTRAINT [PK_Goals] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Goal_Target] CHECK ([Target] > 0 AND [DueOn] >= [StartsOn]),
        CONSTRAINT [FK_Goals_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]),
        CONSTRAINT [FK_Goals_Categories_UserId_CategoryId] FOREIGN KEY ([UserId], [CategoryId]) REFERENCES [Categories] ([UserId], [Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [ScheduleItems] (
        [Id] int NOT NULL IDENTITY,
        [UserId] nvarchar(450) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        [CategoryId] int NOT NULL,
        [Title] nvarchar(200) NOT NULL,
        [Description] nvarchar(max) NOT NULL,
        [Notes] nvarchar(max) NOT NULL,
        [Details] nvarchar(max) NOT NULL,
        [Color] nvarchar(7) NULL,
        [StartsAt] datetime2 NOT NULL,
        [EndsAt] datetime2 NOT NULL,
        [ActualMinutes] int NOT NULL,
        [State] int NOT NULL,
        [Priority] int NOT NULL,
        [ReminderAt] datetime2 NULL,
        [ReminderShownAt] datetime2 NULL,
        [Repeat] int NOT NULL,
        [RepeatUntil] datetime2 NULL,
        [SeriesId] int NULL,
        [OccurrenceDate] datetime2 NULL,
        [IsDeleted] bit NOT NULL,
        CONSTRAINT [PK_ScheduleItems] PRIMARY KEY ([Id]),
        CONSTRAINT [AK_ScheduleItems_UserId_Id] UNIQUE ([UserId], [Id]),
        CONSTRAINT [CK_Schedule_Actual] CHECK ([ActualMinutes] >= 0),
        CONSTRAINT [CK_Schedule_Interval] CHECK ([StartsAt] < [EndsAt]),
        CONSTRAINT [FK_ScheduleItems_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]),
        CONSTRAINT [FK_ScheduleItems_Categories_UserId_CategoryId] FOREIGN KEY ([UserId], [CategoryId]) REFERENCES [Categories] ([UserId], [Id]),
        CONSTRAINT [FK_ScheduleItems_ScheduleItems_UserId_SeriesId] FOREIGN KEY ([UserId], [SeriesId]) REFERENCES [ScheduleItems] ([UserId], [Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [SubjectReviews] (
        [DailyReviewId] int NOT NULL,
        [CategoryId] int NOT NULL,
        [Score] int NOT NULL,
        CONSTRAINT [PK_SubjectReviews] PRIMARY KEY ([DailyReviewId], [CategoryId]),
        CONSTRAINT [CK_Subject_Score] CHECK ([Score] BETWEEN 0 AND 10),
        CONSTRAINT [FK_SubjectReviews_Categories_CategoryId] FOREIGN KEY ([CategoryId]) REFERENCES [Categories] ([Id]),
        CONSTRAINT [FK_SubjectReviews_DailyReviews_DailyReviewId] FOREIGN KEY ([DailyReviewId]) REFERENCES [DailyReviews] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [ScheduleTemplateItems] (
        [Id] int NOT NULL IDENTITY,
        [ScheduleTemplateId] int NOT NULL,
        [ItemJson] nvarchar(max) NOT NULL,
        CONSTRAINT [PK_ScheduleTemplateItems] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ScheduleTemplateItems_ScheduleTemplates_ScheduleTemplateId] FOREIGN KEY ([ScheduleTemplateId]) REFERENCES [ScheduleTemplates] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [GoalMilestones] (
        [Id] int NOT NULL IDENTITY,
        [GoalId] int NOT NULL,
        [Title] nvarchar(max) NOT NULL,
        [IsDone] bit NOT NULL,
        CONSTRAINT [PK_GoalMilestones] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_GoalMilestones_Goals_GoalId] FOREIGN KEY ([GoalId]) REFERENCES [Goals] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [ChecklistItems] (
        [Id] int NOT NULL IDENTITY,
        [ScheduleItemId] int NOT NULL,
        [Text] nvarchar(500) NOT NULL,
        [Kind] int NOT NULL,
        [PlannedMinutes] int NULL,
        [Position] int NOT NULL,
        [IsDone] bit NOT NULL,
        [ParentId] int NULL,
        [Theory] nvarchar(max) NOT NULL,
        [Example] nvarchar(max) NOT NULL,
        [CodeLanguage] nvarchar(max) NOT NULL,
        [Code] nvarchar(max) NOT NULL,
        CONSTRAINT [PK_ChecklistItems] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ChecklistItems_ChecklistItems_ParentId] FOREIGN KEY ([ParentId]) REFERENCES [ChecklistItems] ([Id]),
        CONSTRAINT [FK_ChecklistItems_ScheduleItems_ScheduleItemId] FOREIGN KEY ([ScheduleItemId]) REFERENCES [ScheduleItems] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [FocusSessions] (
        [Id] int NOT NULL IDENTITY,
        [UserId] nvarchar(450) NOT NULL,
        [ScheduleItemId] int NULL,
        [StartedAt] datetime2 NOT NULL,
        [EndedAt] datetime2 NULL,
        [ResumedAt] datetime2 NULL,
        [TargetSeconds] int NOT NULL,
        [BreakSeconds] int NOT NULL,
        [Version] rowversion NOT NULL,
        [ActiveSeconds] int NOT NULL,
        [Mode] nvarchar(max) NOT NULL,
        CONSTRAINT [PK_FocusSessions] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Focus_Timer] CHECK ([ActiveSeconds] >= 0 AND [TargetSeconds] > 0),
        CONSTRAINT [FK_FocusSessions_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]),
        CONSTRAINT [FK_FocusSessions_ScheduleItems_UserId_ScheduleItemId] FOREIGN KEY ([UserId], [ScheduleItemId]) REFERENCES [ScheduleItems] ([UserId], [Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [GoalScheduleItems] (
        [GoalId] int NOT NULL,
        [ScheduleItemId] int NOT NULL,
        CONSTRAINT [PK_GoalScheduleItems] PRIMARY KEY ([GoalId], [ScheduleItemId]),
        CONSTRAINT [FK_GoalScheduleItems_Goals_GoalId] FOREIGN KEY ([GoalId]) REFERENCES [Goals] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_GoalScheduleItems_ScheduleItems_ScheduleItemId] FOREIGN KEY ([ScheduleItemId]) REFERENCES [ScheduleItems] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [LearningResources] (
        [Id] int NOT NULL IDENTITY,
        [ScheduleItemId] int NOT NULL,
        [Name] nvarchar(200) NOT NULL,
        [Location] nvarchar(2048) NOT NULL,
        [IsFile] bit NOT NULL,
        CONSTRAINT [PK_LearningResources] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_LearningResources_ScheduleItems_ScheduleItemId] FOREIGN KEY ([ScheduleItemId]) REFERENCES [ScheduleItems] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE TABLE [StudySessions] (
        [ScheduleItemId] int NOT NULL,
        [Objective] nvarchar(max) NOT NULL,
        [Theory] nvarchar(max) NOT NULL,
        [Examples] nvarchar(max) NOT NULL,
        [SampleCode] nvarchar(max) NOT NULL,
        [CodeLanguage] nvarchar(max) NOT NULL,
        [Mistakes] nvarchar(max) NOT NULL,
        [ReviewNotes] nvarchar(max) NOT NULL,
        [Understanding] int NOT NULL,
        CONSTRAINT [PK_StudySessions] PRIMARY KEY ([ScheduleItemId]),
        CONSTRAINT [CK_Study_Score] CHECK ([Understanding] BETWEEN 0 AND 10),
        CONSTRAINT [FK_StudySessions_ScheduleItems_ScheduleItemId] FOREIGN KEY ([ScheduleItemId]) REFERENCES [ScheduleItems] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE INDEX [IX_AiDrafts_UserId_CreatedAt] ON [AiDrafts] ([UserId], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE INDEX [IX_AiHistory_UserId_CreatedAt] ON [AiHistory] ([UserId], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE INDEX [IX_AspNetRoleClaims_RoleId] ON [AspNetRoleClaims] ([RoleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [RoleNameIndex] ON [AspNetRoles] ([NormalizedName]) WHERE [NormalizedName] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE INDEX [IX_AspNetUserClaims_UserId] ON [AspNetUserClaims] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE INDEX [IX_AspNetUserLogins_UserId] ON [AspNetUserLogins] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE INDEX [IX_AspNetUserRoles_RoleId] ON [AspNetUserRoles] ([RoleId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [EmailIndex] ON [AspNetUsers] ([NormalizedEmail]) WHERE [NormalizedEmail] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [UserNameIndex] ON [AspNetUsers] ([NormalizedUserName]) WHERE [NormalizedUserName] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE INDEX [IX_AuditEvents_UserId_CreatedAt] ON [AuditEvents] ([UserId], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Categories_UserId_Name] ON [Categories] ([UserId], [Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE INDEX [IX_ChecklistItems_ParentId] ON [ChecklistItems] ([ParentId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE INDEX [IX_ChecklistItems_ScheduleItemId] ON [ChecklistItems] ([ScheduleItemId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE UNIQUE INDEX [IX_DailyReviews_UserId_Day] ON [DailyReviews] ([UserId], [Day]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_FocusSessions_UserId] ON [FocusSessions] ([UserId]) WHERE [EndedAt] IS NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE INDEX [IX_FocusSessions_UserId_ScheduleItemId] ON [FocusSessions] ([UserId], [ScheduleItemId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE INDEX [IX_FocusSessions_UserId_StartedAt] ON [FocusSessions] ([UserId], [StartedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE INDEX [IX_GoalMilestones_GoalId] ON [GoalMilestones] ([GoalId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE INDEX [IX_Goals_UserId_CategoryId] ON [Goals] ([UserId], [CategoryId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE INDEX [IX_Goals_UserId_DueOn] ON [Goals] ([UserId], [DueOn]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE INDEX [IX_GoalScheduleItems_ScheduleItemId] ON [GoalScheduleItems] ([ScheduleItemId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE INDEX [IX_LearningResources_ScheduleItemId] ON [LearningResources] ([ScheduleItemId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE UNIQUE INDEX [IX_RefreshTokens_TokenHash] ON [RefreshTokens] ([TokenHash]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE INDEX [IX_RefreshTokens_UserId_TokenFamilyId] ON [RefreshTokens] ([UserId], [TokenFamilyId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_ScheduleItems_SeriesId_OccurrenceDate] ON [ScheduleItems] ([SeriesId], [OccurrenceDate]) WHERE [SeriesId] IS NOT NULL AND [OccurrenceDate] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE INDEX [IX_ScheduleItems_UserId_CategoryId] ON [ScheduleItems] ([UserId], [CategoryId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE INDEX [IX_ScheduleItems_UserId_EndsAt] ON [ScheduleItems] ([UserId], [EndsAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    EXEC(N'CREATE INDEX [IX_ScheduleItems_UserId_ReminderAt] ON [ScheduleItems] ([UserId], [ReminderAt]) WHERE [ReminderAt] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE INDEX [IX_ScheduleItems_UserId_SeriesId] ON [ScheduleItems] ([UserId], [SeriesId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE INDEX [IX_ScheduleItems_UserId_StartsAt] ON [ScheduleItems] ([UserId], [StartsAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE INDEX [IX_ScheduleTemplateItems_ScheduleTemplateId] ON [ScheduleTemplateItems] ([ScheduleTemplateId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE UNIQUE INDEX [IX_ScheduleTemplates_UserId_Name] ON [ScheduleTemplates] ([UserId], [Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    CREATE INDEX [IX_SubjectReviews_CategoryId] ON [SubjectReviews] ([CategoryId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206162835_InitialWeb'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206162835_InitialWeb', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206164831_StudyAttachmentsAndCategoryPresets'
)
BEGIN
    CREATE TABLE [Attachments] (
        [Id] int NOT NULL IDENTITY,
        [ScheduleItemId] int NOT NULL,
        [FileName] nvarchar(180) NOT NULL,
        [ContentType] nvarchar(80) NOT NULL,
        [Content] varbinary(max) NOT NULL,
        CONSTRAINT [PK_Attachments] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_Attachments_Size] CHECK (DATALENGTH([Content]) BETWEEN 1 AND 2097152),
        CONSTRAINT [FK_Attachments_ScheduleItems_ScheduleItemId] FOREIGN KEY ([ScheduleItemId]) REFERENCES [ScheduleItems] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206164831_StudyAttachmentsAndCategoryPresets'
)
BEGIN
    CREATE TABLE [CategoryPresets] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(80) NOT NULL,
        [Color] nvarchar(7) NOT NULL,
        [Icon] nvarchar(10) NOT NULL,
        [Kind] int NOT NULL,
        CONSTRAINT [PK_CategoryPresets] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206164831_StudyAttachmentsAndCategoryPresets'
)
BEGIN
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'Color', N'Icon', N'Kind', N'Name') AND [object_id] = OBJECT_ID(N'[CategoryPresets]'))
        SET IDENTITY_INSERT [CategoryPresets] ON;
    EXEC(N'INSERT INTO [CategoryPresets] ([Id], [Color], [Icon], [Kind], [Name])
    VALUES (1, N''#4385E0'', N''A'', 0, N''IELTS''),
    (2, N''#24A68A'', N''S'', 0, N''SQL''),
    (3, N''#9870CE'', N''N'', 0, N''.NET''),
    (4, N''#E6A34B'', N''O'', 0, N''OOP''),
    (5, N''#A0A0A0'', N''•'', 4, N''Sinh hoạt''),
    (6, N''#0EA5E9'', N''W'', 1, N''Làm việc''),
    (7, N''#64779F'', N''○'', 2, N''Nghỉ ngơi''),
    (8, N''#695EB8'', N''☾'', 3, N''Ngủ'')');
    IF EXISTS (SELECT * FROM [sys].[identity_columns] WHERE [name] IN (N'Id', N'Color', N'Icon', N'Kind', N'Name') AND [object_id] = OBJECT_ID(N'[CategoryPresets]'))
        SET IDENTITY_INSERT [CategoryPresets] OFF;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206164831_StudyAttachmentsAndCategoryPresets'
)
BEGIN
    CREATE INDEX [IX_Attachments_ScheduleItemId] ON [Attachments] ([ScheduleItemId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206164831_StudyAttachmentsAndCategoryPresets'
)
BEGIN
    CREATE UNIQUE INDEX [IX_CategoryPresets_Name] ON [CategoryPresets] ([Name]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206164831_StudyAttachmentsAndCategoryPresets'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206164831_StudyAttachmentsAndCategoryPresets', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207024505_PlanningAssistant'
)
BEGIN
    CREATE TABLE [PlanningConversations] (
        [UserId] nvarchar(450) NOT NULL,
        [Status] int NOT NULL,
        [CurrentStep] nvarchar(32) NULL,
        [AnswersJson] nvarchar(max) NOT NULL,
        [Revision] int NOT NULL,
        [DraftId] uniqueidentifier NULL,
        [GenerationStartedAt] datetime2 NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_PlanningConversations] PRIMARY KEY ([UserId]),
        CONSTRAINT [FK_PlanningConversations_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207024505_PlanningAssistant'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261207024505_PlanningAssistant', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    ALTER TABLE [ScheduleItems] ADD [CarryOverFromId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    ALTER TABLE [ScheduleItems] ADD [FocusMinutes] int NOT NULL DEFAULT 0;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    ALTER TABLE [ScheduleItems] ADD [ManualActualMinutes] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    ALTER TABLE [ScheduleItems] ADD [ProjectId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    ALTER TABLE [ScheduleItems] ADD [ProjectTaskId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    ALTER TABLE [AiDrafts] ADD [RoadmapProjectId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    ALTER TABLE [Goals] ADD CONSTRAINT [AK_Goals_UserId_Id] UNIQUE ([UserId], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE TABLE [NotificationPreferences] (
        [UserId] nvarchar(450) NOT NULL,
        [LeadMinutes] int NOT NULL,
        [QuietFrom] time NULL,
        [QuietUntil] time NULL,
        [Morning] time NOT NULL,
        [Evening] time NOT NULL,
        [Digest] bit NOT NULL,
        CONSTRAINT [PK_NotificationPreferences] PRIMARY KEY ([UserId]),
        CONSTRAINT [FK_NotificationPreferences_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE TABLE [Notifications] (
        [Id] bigint NOT NULL IDENTITY,
        [UserId] nvarchar(450) NOT NULL,
        [EventKey] nvarchar(140) NOT NULL,
        [Kind] nvarchar(30) NOT NULL,
        [Title] nvarchar(260) NOT NULL,
        [Link] nvarchar(250) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [ReadAt] datetime2 NULL,
        [DeletedAt] datetime2 NULL,
        [PushCompletedAt] datetime2 NULL,
        [NextPushAt] datetime2 NULL,
        [PushAttempts] int NOT NULL,
        CONSTRAINT [PK_Notifications] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Notifications_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE TABLE [OnboardingStates] (
        [UserId] nvarchar(450) NOT NULL,
        [Step] int NOT NULL,
        [Revision] int NOT NULL,
        [AnswersJson] nvarchar(max) NOT NULL,
        [CompletedAt] datetime2 NULL,
        [Deferred] bit NOT NULL,
        CONSTRAINT [PK_OnboardingStates] PRIMARY KEY ([UserId]),
        CONSTRAINT [FK_OnboardingStates_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE TABLE [PersonalPreferences] (
        [UserId] nvarchar(450) NOT NULL,
        [Wake] time NULL,
        [Sleep] time NULL,
        [DailyMinutes] int NOT NULL,
        [WeeklyMinutes] int NOT NULL,
        CONSTRAINT [PK_PersonalPreferences] PRIMARY KEY ([UserId]),
        CONSTRAINT [FK_PersonalPreferences_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE TABLE [Projects] (
        [Id] int NOT NULL IDENTITY,
        [UserId] nvarchar(450) NOT NULL,
        [CategoryId] int NOT NULL,
        [Name] nvarchar(140) NOT NULL,
        [Description] nvarchar(1500) NOT NULL,
        [Level] nvarchar(140) NOT NULL,
        [Outcome] nvarchar(600) NOT NULL,
        [Start] date NOT NULL,
        [Due] date NOT NULL,
        [Priority] int NOT NULL,
        [Status] int NOT NULL,
        CONSTRAINT [PK_Projects] PRIMARY KEY ([Id]),
        CONSTRAINT [AK_Projects_UserId_Id] UNIQUE ([UserId], [Id]),
        CONSTRAINT [CK_Project_Dates] CHECK ([Due] >= [Start]),
        CONSTRAINT [FK_Projects_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_Projects_Categories_UserId_CategoryId] FOREIGN KEY ([UserId], [CategoryId]) REFERENCES [Categories] ([UserId], [Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE TABLE [PushSubscriptions] (
        [Id] int NOT NULL IDENTITY,
        [UserId] nvarchar(450) NOT NULL,
        [Endpoint] nvarchar(2048) NOT NULL,
        [EndpointHash] varchar(64) NOT NULL,
        [PublicKey] nvarchar(180) NOT NULL,
        [AuthSecret] nvarchar(80) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_PushSubscriptions] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_PushSubscriptions_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE TABLE [GoalProjects] (
        [UserId] nvarchar(450) NOT NULL,
        [GoalId] int NOT NULL,
        [ProjectId] int NOT NULL,
        CONSTRAINT [PK_GoalProjects] PRIMARY KEY ([UserId], [GoalId], [ProjectId]),
        CONSTRAINT [FK_GoalProjects_Goals_UserId_GoalId] FOREIGN KEY ([UserId], [GoalId]) REFERENCES [Goals] ([UserId], [Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_GoalProjects_Projects_UserId_ProjectId] FOREIGN KEY ([UserId], [ProjectId]) REFERENCES [Projects] ([UserId], [Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE TABLE [ProjectMilestones] (
        [Id] int NOT NULL IDENTITY,
        [ProjectId] int NOT NULL,
        [Title] nvarchar(180) NOT NULL,
        [Due] date NOT NULL,
        [Completed] bit NOT NULL,
        [PersonalProjectId] int NULL,
        CONSTRAINT [PK_ProjectMilestones] PRIMARY KEY ([Id]),
        CONSTRAINT [AK_ProjectMilestones_ProjectId_Id] UNIQUE ([ProjectId], [Id]),
        CONSTRAINT [FK_ProjectMilestones_Projects_PersonalProjectId] FOREIGN KEY ([PersonalProjectId]) REFERENCES [Projects] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE TABLE [TimeBudget] (
        [ProjectId] int NOT NULL,
        [Minimum] int NOT NULL,
        [Desired] int NOT NULL,
        [Maximum] int NOT NULL,
        [Weekly] int NOT NULL,
        [Days] int NOT NULL,
        [Priority] int NOT NULL,
        [CarryOver] bit NOT NULL,
        CONSTRAINT [PK_TimeBudget] PRIMARY KEY ([ProjectId]),
        CONSTRAINT [CK_TimeBudget_Minutes] CHECK ([Minimum] >= 0 AND [Minimum] <= [Desired] AND [Desired] <= [Maximum] AND [Maximum] <= 1440 AND [Weekly] BETWEEN 0 AND 10080 AND [Days] BETWEEN 1 AND 127),
        CONSTRAINT [FK_TimeBudget_Projects_ProjectId] FOREIGN KEY ([ProjectId]) REFERENCES [Projects] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE TABLE [WeeklyRoutines] (
        [Id] int NOT NULL IDENTITY,
        [UserId] nvarchar(450) NOT NULL,
        [CategoryId] int NOT NULL,
        [ProjectId] int NULL,
        [Title] nvarchar(180) NOT NULL,
        [Days] int NOT NULL,
        [Begins] time NOT NULL,
        [Ends] time NOT NULL,
        [EffectiveFrom] date NOT NULL,
        [EffectiveThrough] date NULL,
        [Locked] bit NOT NULL,
        [ReminderMinutes] int NULL,
        CONSTRAINT [PK_WeeklyRoutines] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_WeeklyRoutine_Window] CHECK ([Days] BETWEEN 1 AND 127 AND [Begins] <> [Ends] AND ([EffectiveThrough] IS NULL OR [EffectiveThrough] >= [EffectiveFrom])),
        CONSTRAINT [FK_WeeklyRoutines_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_WeeklyRoutines_Categories_UserId_CategoryId] FOREIGN KEY ([UserId], [CategoryId]) REFERENCES [Categories] ([UserId], [Id]),
        CONSTRAINT [FK_WeeklyRoutines_Projects_UserId_ProjectId] FOREIGN KEY ([UserId], [ProjectId]) REFERENCES [Projects] ([UserId], [Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE TABLE [ProjectTasks] (
        [Id] int NOT NULL IDENTITY,
        [ProjectId] int NOT NULL,
        [MilestoneId] int NULL,
        [PrerequisiteId] int NULL,
        [Title] nvarchar(180) NOT NULL,
        [Outcome] nvarchar(600) NOT NULL,
        [Minutes] int NOT NULL,
        [Due] date NOT NULL,
        [Priority] int NOT NULL,
        [Completed] bit NOT NULL,
        [PersonalProjectId] int NULL,
        CONSTRAINT [PK_ProjectTasks] PRIMARY KEY ([Id]),
        CONSTRAINT [AK_ProjectTasks_ProjectId_Id] UNIQUE ([ProjectId], [Id]),
        CONSTRAINT [CK_ProjectTask_Minutes] CHECK ([Minutes] BETWEEN 1 AND 1440),
        CONSTRAINT [FK_ProjectTasks_ProjectMilestones_ProjectId_MilestoneId] FOREIGN KEY ([ProjectId], [MilestoneId]) REFERENCES [ProjectMilestones] ([ProjectId], [Id]),
        CONSTRAINT [FK_ProjectTasks_ProjectTasks_ProjectId_PrerequisiteId] FOREIGN KEY ([ProjectId], [PrerequisiteId]) REFERENCES [ProjectTasks] ([ProjectId], [Id]),
        CONSTRAINT [FK_ProjectTasks_Projects_PersonalProjectId] FOREIGN KEY ([PersonalProjectId]) REFERENCES [Projects] ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE TABLE [TimeBudgetOverrides] (
        [Id] int NOT NULL IDENTITY,
        [ProjectId] int NOT NULL,
        [CalendarDate] date NULL,
        [Weekday] int NULL,
        [Minimum] int NOT NULL,
        [Desired] int NOT NULL,
        [Maximum] int NOT NULL,
        CONSTRAINT [PK_TimeBudgetOverrides] PRIMARY KEY ([Id]),
        CONSTRAINT [CK_TimeBudgetOverride_Scope] CHECK ((([CalendarDate] IS NOT NULL AND [Weekday] IS NULL) OR ([CalendarDate] IS NULL AND [Weekday] IS NOT NULL AND [Weekday] BETWEEN 0 AND 6)) AND [Minimum] >= 0 AND [Minimum] <= [Desired] AND [Desired] <= [Maximum] AND [Maximum] <= 1440),
        CONSTRAINT [FK_TimeBudgetOverrides_TimeBudget_ProjectId] FOREIGN KEY ([ProjectId]) REFERENCES [TimeBudget] ([ProjectId]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE TABLE [RoutineExceptions] (
        [WeeklyRoutineId] int NOT NULL,
        [Date] date NOT NULL,
        [Cancelled] bit NOT NULL,
        [StartsLocal] datetime2 NULL,
        [EndsLocal] datetime2 NULL,
        CONSTRAINT [PK_RoutineExceptions] PRIMARY KEY ([WeeklyRoutineId], [Date]),
        CONSTRAINT [FK_RoutineExceptions_WeeklyRoutines_WeeklyRoutineId] FOREIGN KEY ([WeeklyRoutineId]) REFERENCES [WeeklyRoutines] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE TABLE [ProjectChecks] (
        [Id] int NOT NULL IDENTITY,
        [ProjectTaskId] int NOT NULL,
        [Text] nvarchar(280) NOT NULL,
        [Done] bit NOT NULL,
        CONSTRAINT [PK_ProjectChecks] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_ProjectChecks_ProjectTasks_ProjectTaskId] FOREIGN KEY ([ProjectTaskId]) REFERENCES [ProjectTasks] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE INDEX [IX_ScheduleItems_ProjectId_ProjectTaskId] ON [ScheduleItems] ([ProjectId], [ProjectTaskId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE INDEX [IX_ScheduleItems_UserId_CarryOverFromId] ON [ScheduleItems] ([UserId], [CarryOverFromId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE INDEX [IX_ScheduleItems_UserId_ProjectId_StartsAt] ON [ScheduleItems] ([UserId], [ProjectId], [StartsAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE INDEX [IX_AiDrafts_UserId_RoadmapProjectId] ON [AiDrafts] ([UserId], [RoadmapProjectId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE INDEX [IX_GoalProjects_UserId_ProjectId] ON [GoalProjects] ([UserId], [ProjectId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE INDEX [IX_Notifications_PushCompletedAt_NextPushAt] ON [Notifications] ([PushCompletedAt], [NextPushAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE INDEX [IX_Notifications_UserId_CreatedAt] ON [Notifications] ([UserId], [CreatedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Notifications_UserId_EventKey] ON [Notifications] ([UserId], [EventKey]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE INDEX [IX_ProjectChecks_ProjectTaskId] ON [ProjectChecks] ([ProjectTaskId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE INDEX [IX_ProjectMilestones_PersonalProjectId] ON [ProjectMilestones] ([PersonalProjectId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE INDEX [IX_Projects_UserId_CategoryId] ON [Projects] ([UserId], [CategoryId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE INDEX [IX_Projects_UserId_Status_Due] ON [Projects] ([UserId], [Status], [Due]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE INDEX [IX_ProjectTasks_PersonalProjectId] ON [ProjectTasks] ([PersonalProjectId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE INDEX [IX_ProjectTasks_ProjectId_MilestoneId] ON [ProjectTasks] ([ProjectId], [MilestoneId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE INDEX [IX_ProjectTasks_ProjectId_PrerequisiteId] ON [ProjectTasks] ([ProjectId], [PrerequisiteId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE UNIQUE INDEX [IX_PushSubscriptions_EndpointHash] ON [PushSubscriptions] ([EndpointHash]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE INDEX [IX_PushSubscriptions_UserId] ON [PushSubscriptions] ([UserId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_TimeBudgetOverrides_ProjectId_CalendarDate] ON [TimeBudgetOverrides] ([ProjectId], [CalendarDate]) WHERE [CalendarDate] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_TimeBudgetOverrides_ProjectId_Weekday] ON [TimeBudgetOverrides] ([ProjectId], [Weekday]) WHERE [Weekday] IS NOT NULL');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE INDEX [IX_WeeklyRoutines_UserId_CategoryId] ON [WeeklyRoutines] ([UserId], [CategoryId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE INDEX [IX_WeeklyRoutines_UserId_EffectiveFrom] ON [WeeklyRoutines] ([UserId], [EffectiveFrom]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    CREATE INDEX [IX_WeeklyRoutines_UserId_ProjectId] ON [WeeklyRoutines] ([UserId], [ProjectId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    ALTER TABLE [AiDrafts] ADD CONSTRAINT [FK_AiDrafts_Projects_UserId_RoadmapProjectId] FOREIGN KEY ([UserId], [RoadmapProjectId]) REFERENCES [Projects] ([UserId], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    ALTER TABLE [ScheduleItems] ADD CONSTRAINT [FK_ScheduleItems_ProjectTasks_ProjectId_ProjectTaskId] FOREIGN KEY ([ProjectId], [ProjectTaskId]) REFERENCES [ProjectTasks] ([ProjectId], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    ALTER TABLE [ScheduleItems] ADD CONSTRAINT [FK_ScheduleItems_Projects_UserId_ProjectId] FOREIGN KEY ([UserId], [ProjectId]) REFERENCES [Projects] ([UserId], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    ALTER TABLE [ScheduleItems] ADD CONSTRAINT [FK_ScheduleItems_ScheduleItems_UserId_CarryOverFromId] FOREIGN KEY ([UserId], [CarryOverFromId]) REFERENCES [ScheduleItems] ([UserId], [Id]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093200_PersonalPlanningV3'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261207093200_PersonalPlanningV3', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093653_PushDeliveryRecords'
)
BEGIN
    CREATE TABLE [PushDeliveries] (
        [NotificationId] bigint NOT NULL,
        [SubscriptionId] int NOT NULL,
        CONSTRAINT [PK_PushDeliveries] PRIMARY KEY ([NotificationId], [SubscriptionId]),
        CONSTRAINT [FK_PushDeliveries_Notifications_NotificationId] FOREIGN KEY ([NotificationId]) REFERENCES [Notifications] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207093653_PushDeliveryRecords'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261207093653_PushDeliveryRecords', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207100259_LinkProjectRoadmap'
)
BEGIN
    EXEC(N'
        IF EXISTS (SELECT 1 FROM [ProjectMilestones] WHERE [ProjectId] = 0 AND [PersonalProjectId] IS NOT NULL)
            OR EXISTS (SELECT 1 FROM [ProjectTasks] WHERE [ProjectId] = 0 AND [PersonalProjectId] IS NOT NULL)
        BEGIN
            ALTER TABLE [ProjectTasks] DROP CONSTRAINT [FK_ProjectTasks_ProjectMilestones_ProjectId_MilestoneId],
                [FK_ProjectTasks_ProjectTasks_ProjectId_PrerequisiteId];
            UPDATE [ProjectMilestones] SET [ProjectId] = [PersonalProjectId]
                WHERE [ProjectId] = 0 AND [PersonalProjectId] IS NOT NULL;
            UPDATE [ProjectTasks] SET [ProjectId] = [PersonalProjectId]
                WHERE [ProjectId] = 0 AND [PersonalProjectId] IS NOT NULL;
            ALTER TABLE [ProjectTasks] WITH CHECK ADD CONSTRAINT [FK_ProjectTasks_ProjectMilestones_ProjectId_MilestoneId]
                FOREIGN KEY ([ProjectId], [MilestoneId]) REFERENCES [ProjectMilestones] ([ProjectId], [Id]);
            ALTER TABLE [ProjectTasks] WITH CHECK ADD CONSTRAINT [FK_ProjectTasks_ProjectTasks_ProjectId_PrerequisiteId]
                FOREIGN KEY ([ProjectId], [PrerequisiteId]) REFERENCES [ProjectTasks] ([ProjectId], [Id]);
        END;
    ');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207100259_LinkProjectRoadmap'
)
BEGIN
    ALTER TABLE [ProjectMilestones] DROP CONSTRAINT [FK_ProjectMilestones_Projects_PersonalProjectId];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207100259_LinkProjectRoadmap'
)
BEGIN
    ALTER TABLE [ProjectTasks] DROP CONSTRAINT [FK_ProjectTasks_Projects_PersonalProjectId];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207100259_LinkProjectRoadmap'
)
BEGIN
    DROP INDEX [IX_ProjectTasks_PersonalProjectId] ON [ProjectTasks];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207100259_LinkProjectRoadmap'
)
BEGIN
    DROP INDEX [IX_ProjectMilestones_PersonalProjectId] ON [ProjectMilestones];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207100259_LinkProjectRoadmap'
)
BEGIN
    DECLARE @var nvarchar(max);
    SELECT @var = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[ProjectTasks]') AND [c].[name] = N'PersonalProjectId');
    IF @var IS NOT NULL EXEC(N'ALTER TABLE [ProjectTasks] DROP CONSTRAINT ' + @var + ';');
    ALTER TABLE [ProjectTasks] DROP COLUMN [PersonalProjectId];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207100259_LinkProjectRoadmap'
)
BEGIN
    DECLARE @var1 nvarchar(max);
    SELECT @var1 = QUOTENAME([d].[name])
    FROM [sys].[default_constraints] [d]
    INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[ProjectMilestones]') AND [c].[name] = N'PersonalProjectId');
    IF @var1 IS NOT NULL EXEC(N'ALTER TABLE [ProjectMilestones] DROP CONSTRAINT ' + @var1 + ';');
    ALTER TABLE [ProjectMilestones] DROP COLUMN [PersonalProjectId];
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207100259_LinkProjectRoadmap'
)
BEGIN
    ALTER TABLE [ProjectMilestones] ADD CONSTRAINT [FK_ProjectMilestones_Projects_ProjectId] FOREIGN KEY ([ProjectId]) REFERENCES [Projects] ([Id]) ON DELETE CASCADE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207100259_LinkProjectRoadmap'
)
BEGIN
    ALTER TABLE [ProjectTasks] ADD CONSTRAINT [FK_ProjectTasks_Projects_ProjectId] FOREIGN KEY ([ProjectId]) REFERENCES [Projects] ([Id]) ON DELETE CASCADE;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207100259_LinkProjectRoadmap'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261207100259_LinkProjectRoadmap', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207101258_ProjectDailyTaskDraft'
)
BEGIN
    ALTER TABLE [AiDrafts] ADD [ProjectDayMilestoneId] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207101258_ProjectDailyTaskDraft'
)
BEGIN
    ALTER TABLE [AiDrafts] ADD [ProjectDayMinutes] int NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207101258_ProjectDailyTaskDraft'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261207101258_ProjectDailyTaskDraft', N'10.0.14');
END;

COMMIT;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207103233_LoginSessionMetadata'
)
BEGIN
    ALTER TABLE [AuditEvents] ADD [LoginDevice] nvarchar(100) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207103233_LoginSessionMetadata'
)
BEGIN
    ALTER TABLE [AuditEvents] ADD [LoginLocation] nvarchar(160) NULL;
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261207103233_LoginSessionMetadata'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261207103233_LoginSessionMetadata', N'10.0.14');
END;

COMMIT;
GO

