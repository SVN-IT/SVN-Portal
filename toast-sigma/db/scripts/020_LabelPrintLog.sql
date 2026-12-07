USE [svn_pentaho];
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130062141_LabelPrintLog'
)
BEGIN
    CREATE TABLE [svn_pentaho].[dbo].[Toast_LabelPrintLog] (
        [Id] int NOT NULL IDENTITY,
        [Project] nvarchar(50) NOT NULL,
        [WoName] nvarchar(50) NULL,
        [DefaultCode] nvarchar(50) NOT NULL,
        [TemplateId] int NOT NULL,
        [TemplateVersion] nvarchar(50) NOT NULL,
        [DateCode] nvarchar(10) NULL,
        [CartonSeq] int NULL,
        [CartonId] nvarchar(100) NULL,
        [PalletId] nvarchar(100) NULL,
        [Qty] int NULL,
        [Po] nvarchar(100) NULL,
        [Copies] int NOT NULL,
        [EmployeeCode] nvarchar(20) NOT NULL,
        [EmployeeName] nvarchar(200) NULL,
        [PrintTarget] nvarchar(200) NULL,
        [Status] nvarchar(20) NOT NULL,
        [PrintError] nvarchar(500) NULL,
        [Values] nvarchar(max) NOT NULL,
        [PrintedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Toast_LabelPrintLog] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130062141_LabelPrintLog'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Toast_LabelPrintLog_Project_CartonId] ON [svn_pentaho].[dbo].[Toast_LabelPrintLog] ([Project], [CartonId]) WHERE [CartonId] IS NOT NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130062141_LabelPrintLog'
)
BEGIN
    CREATE INDEX [IX_Toast_LabelPrintLog_Project_DateCode_CartonSeq] ON [svn_pentaho].[dbo].[Toast_LabelPrintLog] ([Project], [DateCode], [CartonSeq]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130062141_LabelPrintLog'
)
BEGIN
    CREATE INDEX [IX_Toast_LabelPrintLog_Project_DefaultCode] ON [svn_pentaho].[dbo].[Toast_LabelPrintLog] ([Project], [DefaultCode]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130062141_LabelPrintLog'
)
BEGIN
    CREATE INDEX [IX_Toast_LabelPrintLog_WoName] ON [svn_pentaho].[dbo].[Toast_LabelPrintLog] ([WoName]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261130062141_LabelPrintLog'
)
BEGIN
    INSERT INTO [svn_pentaho].[dbo].[Toast__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261130062141_LabelPrintLog', N'8.0.11');
END;
GO

COMMIT;
GO

