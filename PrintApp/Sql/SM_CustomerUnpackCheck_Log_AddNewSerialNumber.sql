-- Add NewSerialNumber column to support Replace Giftbox feature in /sakura/unpackcheck.
-- Run against svn_pentaho.

-- Batch 1: add column
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.SM_CustomerUnpackCheck_Log') AND name = 'NewSerialNumber')
    ALTER TABLE dbo.SM_CustomerUnpackCheck_Log ADD NewSerialNumber NVARCHAR(20) NULL;
GO
