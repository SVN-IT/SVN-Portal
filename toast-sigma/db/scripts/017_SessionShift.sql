USE [svn_pentaho];
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119095451_SessionShift'
)
BEGIN
    ALTER TABLE [svn_pentaho].[dbo].[Toast_Session] ADD [CloseAt] datetime2 NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119095451_SessionShift'
)
BEGIN
    ALTER TABLE [svn_pentaho].[dbo].[Toast_Session] ADD [Shift] nvarchar(20) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261119095451_SessionShift'
)
BEGIN
    INSERT INTO [svn_pentaho].[dbo].[Toast__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261119095451_SessionShift', N'8.0.11');
END;
GO

COMMIT;
GO

