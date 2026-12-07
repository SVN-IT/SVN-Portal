USE [svn_pentaho];
GO

IF OBJECT_ID(N'[svn_pentaho].[dbo].[Hub__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [svn_pentaho].[dbo].[Hub__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK_Hub__EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Hub__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128022323_Init'
)
BEGIN
    CREATE TABLE [svn_pentaho].[dbo].[Hub_Admin] (
        [Id] int NOT NULL IDENTITY,
        [EmployeeCode] nvarchar(7) NOT NULL,
        [Name] nvarchar(200) NOT NULL,
        [PasswordHash] nvarchar(200) NOT NULL,
        [PasswordChangedAt] datetime2 NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(20) NOT NULL,
        CONSTRAINT [PK_Hub_Admin] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Hub__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128022323_Init'
)
BEGIN
    CREATE TABLE [svn_pentaho].[dbo].[Hub_Tool] (
        [Id] int NOT NULL IDENTITY,
        [Name] nvarchar(100) NOT NULL,
        [Url] nvarchar(500) NOT NULL,
        [Icon] nvarchar(50) NOT NULL DEFAULT N'tabler-apps',
        [Color] nvarchar(20) NOT NULL DEFAULT N'blue',
        [GroupName] nvarchar(100) NULL,
        [SortOrder] int NOT NULL DEFAULT 0,
        [IsActive] bit NOT NULL DEFAULT CAST(1 AS bit),
        [IsPublic] bit NOT NULL DEFAULT CAST(0 AS bit),
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        [UpdatedBy] nvarchar(20) NULL,
        CONSTRAINT [PK_Hub_Tool] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Hub__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128022323_Init'
)
BEGIN
    CREATE TABLE [svn_pentaho].[dbo].[Hub_ToolAccess] (
        [Id] int NOT NULL IDENTITY,
        [ToolId] int NOT NULL,
        [Kind] nvarchar(20) NOT NULL,
        [Value] nvarchar(20) NOT NULL,
        [Label] nvarchar(200) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [CreatedBy] nvarchar(20) NOT NULL,
        CONSTRAINT [PK_Hub_ToolAccess] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Hub_ToolAccess_Hub_Tool_ToolId] FOREIGN KEY ([ToolId]) REFERENCES [dbo].[Hub_Tool] ([Id]) ON DELETE CASCADE
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Hub__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128022323_Init'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Hub_Admin_EmployeeCode] ON [svn_pentaho].[dbo].[Hub_Admin] ([EmployeeCode]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Hub__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128022323_Init'
)
BEGIN
    CREATE INDEX [IX_Hub_ToolAccess_Kind_Value] ON [svn_pentaho].[dbo].[Hub_ToolAccess] ([Kind], [Value]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Hub__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128022323_Init'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Hub_ToolAccess_ToolId_Kind_Value] ON [svn_pentaho].[dbo].[Hub_ToolAccess] ([ToolId], [Kind], [Value]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Hub__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128022323_Init'
)
BEGIN
    INSERT INTO [svn_pentaho].[dbo].[Hub__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261128022323_Init', N'8.0.11');
END;
GO

COMMIT;
GO

