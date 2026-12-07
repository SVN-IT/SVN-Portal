USE [svn_pentaho];
GO

BEGIN TRANSACTION;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203100622_LabelBatchQty'
)
BEGIN
    ALTER TABLE [svn_pentaho].[dbo].[Toast_LabelBatch] ADD [PoQty] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203100622_LabelBatchQty'
)
BEGIN
    ALTER TABLE [svn_pentaho].[dbo].[Toast_LabelBatch] ADD [QtyPerCarton] int NULL;
END;
GO

IF NOT EXISTS (
    SELECT * FROM [svn_pentaho].[dbo].[Toast__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261203100622_LabelBatchQty'
)
BEGIN
    INSERT INTO [svn_pentaho].[dbo].[Toast__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261203100622_LabelBatchQty', N'8.0.11');
END;
GO

COMMIT;
GO

