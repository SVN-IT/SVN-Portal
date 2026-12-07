USE [svn_pentaho];
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204032018_LabelPalletSerial'
)
BEGIN
    DROP INDEX [IX_Toast_LabelPrintLog_Project_CartonId] ON [svn_pentaho].[dbo].[Toast_LabelPrintLog];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204032018_LabelPalletSerial'
)
BEGIN
    ALTER TABLE [svn_pentaho].[dbo].[Toast_LabelPrintLog] ADD [LabelPalletId] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204032018_LabelPalletSerial'
)
BEGIN
    CREATE TABLE [svn_pentaho].[dbo].[Toast_LabelCounter] (
        [Project] nvarchar(50) NOT NULL,
        [Prefix] nvarchar(100) NOT NULL,
        [Last] int NOT NULL,
        [UpdatedAt] datetime2 NOT NULL,
        CONSTRAINT [PK_Toast_LabelCounter] PRIMARY KEY ([Project], [Prefix])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204032018_LabelPalletSerial'
)
BEGIN
    CREATE TABLE [svn_pentaho].[dbo].[Toast_LabelPallet] (
        [Id] int NOT NULL IDENTITY,
        [Project] nvarchar(50) NOT NULL,
        [PalletId] nvarchar(100) NOT NULL,
        [Po] nvarchar(100) NOT NULL,
        [DefaultCode] nvarchar(50) NOT NULL,
        [Capacity] int NOT NULL,
        [Cartons] int NOT NULL,
        [DateCode] nvarchar(10) NOT NULL,
        [WoName] nvarchar(50) NULL,
        [CreatedBy] nvarchar(20) NOT NULL,
        [CreatedAt] datetime2 NOT NULL,
        [ClosedAt] datetime2 NULL,
        [ClosedBy] nvarchar(50) NULL,
        [Version] int NOT NULL,
        CONSTRAINT [PK_Toast_LabelPallet] PRIMARY KEY ([Id])
    );
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204032018_LabelPalletSerial'
)
BEGIN
    CREATE INDEX [IX_Toast_LabelPrintLog_LabelPalletId] ON [svn_pentaho].[dbo].[Toast_LabelPrintLog] ([LabelPalletId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204032018_LabelPalletSerial'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Toast_LabelPrintLog_Project_CartonId] ON [svn_pentaho].[dbo].[Toast_LabelPrintLog] ([Project], [CartonId]) WHERE [LabelPalletId] IS NOT NULL AND [ReprintOfId] IS NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204032018_LabelPalletSerial'
)
BEGIN
    CREATE INDEX [IX_Toast_LabelPallet_Po] ON [svn_pentaho].[dbo].[Toast_LabelPallet] ([Po]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204032018_LabelPalletSerial'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Toast_LabelPallet_Project_PalletId] ON [svn_pentaho].[dbo].[Toast_LabelPallet] ([Project], [PalletId]);
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204032018_LabelPalletSerial'
)
BEGIN
    EXEC(N'CREATE UNIQUE INDEX [IX_Toast_LabelPallet_Project_Po_DefaultCode] ON [svn_pentaho].[dbo].[Toast_LabelPallet] ([Project], [Po], [DefaultCode]) WHERE [ClosedAt] IS NULL');
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204032018_LabelPalletSerial'
)
BEGIN
    ALTER TABLE [svn_pentaho].[dbo].[Toast_LabelPrintLog] ADD CONSTRAINT [FK_Toast_LabelPrintLog_Toast_LabelPallet_LabelPalletId] FOREIGN KEY ([LabelPalletId]) REFERENCES [dbo].[Toast_LabelPallet] ([Id]) ON DELETE NO ACTION;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261204032018_LabelPalletSerial'
)
BEGIN
    INSERT INTO [svn_pentaho].[dbo].[Toast__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261204032018_LabelPalletSerial', N'8.0.11');
END;
GO

COMMIT;
GO

