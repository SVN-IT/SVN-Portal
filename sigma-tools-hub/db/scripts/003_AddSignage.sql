USE [svn_pentaho];
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Hub__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206160527_AddSignage'
)
BEGIN
    CREATE TABLE [svn_pentaho].[dbo].[Hub_Media] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(200) NOT NULL,
        [Kind] nvarchar(10) NOT NULL,
        [StoredFile] nvarchar(60) NOT NULL,
        [ContentType] nvarchar(100) NOT NULL,
        [SizeBytes] bigint NOT NULL,
        [Width] int NULL,
        [Height] int NULL,
        [DurationSec] float NULL,
        [Tags] nvarchar(300) NULL,
        [HasThumb] bit NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(20) NOT NULL,
        CONSTRAINT [PK_Hub_Media] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Hub__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206160527_AddSignage'
)
BEGIN
    CREATE TABLE [svn_pentaho].[dbo].[Hub_Playlist] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(100) NOT NULL,
        [ImageSeconds] int NOT NULL,
        [Transition] nvarchar(10) NOT NULL,
        [Background] nvarchar(20) NOT NULL,
        [Version] int NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        [UpdatedBy] nvarchar(20) NULL,
        CONSTRAINT [PK_Hub_Playlist] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Hub__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206160527_AddSignage'
)
BEGIN
    CREATE TABLE [svn_pentaho].[dbo].[Hub_PlaylistItem] (
        [Id] int NOT NULL IDENTITY,
        [PlaylistId] int NOT NULL,
        [MediaId] int NOT NULL,
        [SortOrder] int NOT NULL,
        [DurationSec] int NULL,
        [Fit] nvarchar(10) NOT NULL,
        [Muted] bit NOT NULL,
        CONSTRAINT [PK_Hub_PlaylistItem] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Hub_PlaylistItem_Hub_Media_MediaId] FOREIGN KEY ([MediaId]) REFERENCES [dbo].[Hub_Media] ([Id]) ON DELETE CASCADE,
        CONSTRAINT [FK_Hub_PlaylistItem_Hub_Playlist_PlaylistId] FOREIGN KEY ([PlaylistId]) REFERENCES [dbo].[Hub_Playlist] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Hub__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206160527_AddSignage'
)
BEGIN
    CREATE TABLE [svn_pentaho].[dbo].[Hub_Screen] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(100) NOT NULL,
        [Location] nvarchar(100) NULL,
        [TokenHash] nvarchar(64) NOT NULL,
        [PlaylistId] int NULL,
        [LastSeenAt] datetime2 NULL,
        [NowPlaying] nvarchar(200) NULL,
        [UserAgent] nvarchar(300) NULL,
        [ReloadAt] datetime2 NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(20) NOT NULL,
        CONSTRAINT [PK_Hub_Screen] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Hub_Screen_Hub_Playlist_PlaylistId] FOREIGN KEY ([PlaylistId]) REFERENCES [dbo].[Hub_Playlist] ([Id]) ON DELETE SET NULL
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Hub__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206160527_AddSignage'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Hub_Media_StoredFile] ON [svn_pentaho].[dbo].[Hub_Media] ([StoredFile]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Hub__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206160527_AddSignage'
)
BEGIN
    CREATE INDEX [IX_Hub_PlaylistItem_MediaId] ON [svn_pentaho].[dbo].[Hub_PlaylistItem] ([MediaId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Hub__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206160527_AddSignage'
)
BEGIN
    CREATE INDEX [IX_Hub_PlaylistItem_PlaylistId_SortOrder] ON [svn_pentaho].[dbo].[Hub_PlaylistItem] ([PlaylistId], [SortOrder]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Hub__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206160527_AddSignage'
)
BEGIN
    CREATE INDEX [IX_Hub_Screen_PlaylistId] ON [svn_pentaho].[dbo].[Hub_Screen] ([PlaylistId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Hub__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206160527_AddSignage'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Hub_Screen_TokenHash] ON [svn_pentaho].[dbo].[Hub_Screen] ([TokenHash]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Hub__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261206160527_AddSignage'
)
BEGIN
    INSERT INTO [svn_pentaho].[dbo].[Hub__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261206160527_AddSignage', N'8.0.11');
END;
GO

COMMIT;
GO

