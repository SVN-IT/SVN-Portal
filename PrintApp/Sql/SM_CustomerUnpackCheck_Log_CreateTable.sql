-- SM_CustomerUnpackCheck_Log — audit trail của trang Customer Unpack Check (/sakura/unpackcheck).
-- INSERT-ONLY: mỗi lần quét/check (kể cả FAIL) và mỗi lần thử in ghi 1 dòng MỚI, không sửa đè
-- (giống pattern SM_SNLabelScanLog). Cột Tab phân biệt "Reprint" (tab Check & Reprint Giftbox) và
-- "CartonCheck" (tab Check Cartonbox & SN Giftbox). Run against svn_pentaho.

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE object_id = OBJECT_ID('dbo.SM_CustomerUnpackCheck_Log'))
BEGIN
    CREATE TABLE dbo.SM_CustomerUnpackCheck_Log (
        Id           INT IDENTITY(1,1) PRIMARY KEY,
        Tab          NVARCHAR(20) NOT NULL,   -- Reprint / CartonCheck
        CartonNumber NVARCHAR(30) NOT NULL,
        SerialNumber NVARCHAR(20) NULL,       -- NULL cho dòng "reprint tem Carton" ở tab CartonCheck
        CheckResult  NVARCHAR(10) NOT NULL,   -- PASS / FAIL
        FailReason   NVARCHAR(200) NULL,
        DidPrint     BIT NOT NULL DEFAULT (0),
        PrintResult  NVARCHAR(10) NULL,       -- PASS / FAIL / SKIPPED
        PerformedBy  NVARCHAR(100) NULL,
        Timeline     DATETIME NOT NULL DEFAULT (GETDATE())
    );

    CREATE INDEX IX_SM_CustomerUnpackCheck_Log_CartonNumber ON dbo.SM_CustomerUnpackCheck_Log (CartonNumber);
    CREATE INDEX IX_SM_CustomerUnpackCheck_Log_SerialNumber ON dbo.SM_CustomerUnpackCheck_Log (SerialNumber);
    CREATE INDEX IX_SM_CustomerUnpackCheck_Log_Timeline ON dbo.SM_CustomerUnpackCheck_Log (Timeline);
END
GO
