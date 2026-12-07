USE [svn_pentaho];
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125095519_DropPrinterId'
)
BEGIN
    ALTER TABLE [svn_pentaho].[dbo].[Toast_Package] DROP CONSTRAINT [FK_Toast_Package_Toast_Printer_PrinterId];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125095519_DropPrinterId'
)
BEGIN
    ALTER TABLE [svn_pentaho].[dbo].[Toast_SessionConfirm] DROP CONSTRAINT [FK_Toast_SessionConfirm_Toast_Printer_PrinterId];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125095519_DropPrinterId'
)
BEGIN
    DROP INDEX [IX_Toast_SessionConfirm_PrinterId] ON [svn_pentaho].[dbo].[Toast_SessionConfirm];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125095519_DropPrinterId'
)
BEGIN
    DROP INDEX [IX_Toast_Package_PrinterId] ON [svn_pentaho].[dbo].[Toast_Package];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125095519_DropPrinterId'
)
BEGIN
    DECLARE @var0 sysname;
    SELECT @var0 = [d].[name]
    FROM [svn_pentaho].[sys].[default_constraints] [d]
    INNER JOIN [svn_pentaho].[sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[svn_pentaho].[dbo].[Toast_SessionConfirm]') AND [c].[name] = N'PrinterId');
    IF @var0 IS NOT NULL EXEC(N'ALTER TABLE [svn_pentaho].[dbo].[Toast_SessionConfirm] DROP CONSTRAINT [' + @var0 + '];');
    ALTER TABLE [svn_pentaho].[dbo].[Toast_SessionConfirm] DROP COLUMN [PrinterId];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125095519_DropPrinterId'
)
BEGIN
    DECLARE @var1 sysname;
    SELECT @var1 = [d].[name]
    FROM [svn_pentaho].[sys].[default_constraints] [d]
    INNER JOIN [svn_pentaho].[sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
    WHERE ([d].[parent_object_id] = OBJECT_ID(N'[svn_pentaho].[dbo].[Toast_Package]') AND [c].[name] = N'PrinterId');
    IF @var1 IS NOT NULL EXEC(N'ALTER TABLE [svn_pentaho].[dbo].[Toast_Package] DROP CONSTRAINT [' + @var1 + '];');
    ALTER TABLE [svn_pentaho].[dbo].[Toast_Package] DROP COLUMN [PrinterId];
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261125095519_DropPrinterId'
)
BEGIN
    INSERT INTO [svn_pentaho].[dbo].[Toast__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261125095519_DropPrinterId', N'8.0.11');
END;
GO

COMMIT;
GO

