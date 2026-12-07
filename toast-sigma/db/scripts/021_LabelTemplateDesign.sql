USE [svn_pentaho];
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201073143_LabelTemplateDesign'
)
BEGIN
    ALTER TABLE [svn_pentaho].[dbo].[Toast_LabelTemplate] ADD [DesignFile] varbinary(max) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201073143_LabelTemplateDesign'
)
BEGIN
    ALTER TABLE [svn_pentaho].[dbo].[Toast_LabelTemplate] ADD [DesignFileName] nvarchar(255) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261201073143_LabelTemplateDesign'
)
BEGIN
    INSERT INTO [svn_pentaho].[dbo].[Toast__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261201073143_LabelTemplateDesign', N'8.0.11');
END;
GO

COMMIT;
GO

