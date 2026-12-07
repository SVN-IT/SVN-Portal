USE [svn_pentaho];
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Hub__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128070321_AddToolEnglishNames'
)
BEGIN
    ALTER TABLE [svn_pentaho].[dbo].[Hub_Tool] ADD [GroupNameEn] nvarchar(100) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Hub__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128070321_AddToolEnglishNames'
)
BEGIN
    ALTER TABLE [svn_pentaho].[dbo].[Hub_Tool] ADD [NameEn] nvarchar(100) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Hub__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261128070321_AddToolEnglishNames'
)
BEGIN
    INSERT INTO [svn_pentaho].[dbo].[Hub__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261128070321_AddToolEnglishNames', N'8.0.11');
END;
GO

COMMIT;
GO

