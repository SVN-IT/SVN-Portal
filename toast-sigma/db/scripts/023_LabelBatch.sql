USE [svn_pentaho];
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203082633_LabelBatch'
)
BEGIN
    DROP INDEX [IX_Toast_LabelPrintLog_Project_CartonId] ON [svn_pentaho].[dbo].[Toast_LabelPrintLog];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203082633_LabelBatch'
)
BEGIN
    DROP INDEX [IX_Toast_LabelPrintLog_Project_DateCode_CartonSeq] ON [svn_pentaho].[dbo].[Toast_LabelPrintLog];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203082633_LabelBatch'
)
BEGIN
    ALTER TABLE [svn_pentaho].[dbo].[Toast_LabelPrintLog] ADD [BatchId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203082633_LabelBatch'
)
BEGIN
    ALTER TABLE [svn_pentaho].[dbo].[Toast_LabelPrintLog] ADD [LotCode] nvarchar(50) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203082633_LabelBatch'
)
BEGIN
    ALTER TABLE [svn_pentaho].[dbo].[Toast_LabelPrintLog] ADD [PalletSeq] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203082633_LabelBatch'
)
BEGIN
    ALTER TABLE [svn_pentaho].[dbo].[Toast_LabelPrintLog] ADD [Reason] nvarchar(100) NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203082633_LabelBatch'
)
BEGIN
    ALTER TABLE [svn_pentaho].[dbo].[Toast_LabelPrintLog] ADD [ReprintOfId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203082633_LabelBatch'
)
BEGIN
    CREATE TABLE [svn_pentaho].[dbo].[Toast_LabelBatch] (
        [Id] int NOT NULL IDENTITY,
        [Project] nvarchar(50) NOT NULL,
        [Po] nvarchar(100) NOT NULL,
        [DefaultCode] nvarchar(50) NOT NULL,
        [CartonTotal] int NOT NULL,
        [CartonsPerPallet] int NOT NULL,
        [LotCode] nvarchar(50) NULL,
        [WoName] nvarchar(50) NULL,
        [CreatedBy] nvarchar(20) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Toast_LabelBatch] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203082633_LabelBatch'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Toast_LabelPrintLog_BatchId_CartonSeq] ON [svn_pentaho].[dbo].[Toast_LabelPrintLog] ([BatchId], [CartonSeq]) WHERE [BatchId] IS NOT NULL AND [ReprintOfId] IS NULL AND [Status] IN (''Printed'', ''Pending'')');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203082633_LabelBatch'
)
BEGIN
    CREATE INDEX [IX_Toast_LabelPrintLog_LotCode] ON [svn_pentaho].[dbo].[Toast_LabelPrintLog] ([LotCode]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203082633_LabelBatch'
)
BEGIN
    CREATE INDEX [IX_Toast_LabelPrintLog_Project_CartonId] ON [svn_pentaho].[dbo].[Toast_LabelPrintLog] ([Project], [CartonId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203082633_LabelBatch'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Toast_LabelBatch_Project_Po_DefaultCode] ON [svn_pentaho].[dbo].[Toast_LabelBatch] ([Project], [Po], [DefaultCode]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203082633_LabelBatch'
)
BEGIN
    CREATE INDEX [IX_Toast_LabelBatch_WoName] ON [svn_pentaho].[dbo].[Toast_LabelBatch] ([WoName]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203082633_LabelBatch'
)
BEGIN
    INSERT INTO [svn_pentaho].[dbo].[Toast__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261203082633_LabelBatch', N'8.0.11');
END;
GO

COMMIT;
GO

