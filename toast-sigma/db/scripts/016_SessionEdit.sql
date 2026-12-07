USE [svn_pentaho];
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116063044_SessionEdit'
)
BEGIN
    ALTER TABLE [svn_pentaho].[dbo].[Toast_SessionConfirm] ADD [EditedLotId] nvarchar(100) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116063044_SessionEdit'
)
BEGIN
    ALTER TABLE [svn_pentaho].[dbo].[Toast_SessionConfirm] ADD [EditedPo] nvarchar(100) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261116063044_SessionEdit'
)
BEGIN
    INSERT INTO [svn_pentaho].[dbo].[Toast__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261116063044_SessionEdit', N'8.0.11');
END;
GO

COMMIT;
GO

