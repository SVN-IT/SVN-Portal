USE [svn_pentaho];
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261121070719_PackageInputLogs'
)
BEGIN
    ALTER TABLE [svn_pentaho].[dbo].[Toast_Package] ADD [InputLogPrevIds] nvarchar(500) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261121070719_PackageInputLogs'
)
BEGIN
    ALTER TABLE [svn_pentaho].[dbo].[Toast_Package] ADD [InputLogConfirmId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261121070719_PackageInputLogs'
)
BEGIN
    INSERT INTO [svn_pentaho].[dbo].[Toast__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261121070719_PackageInputLogs', N'8.0.11');
END;
GO

COMMIT;
GO

