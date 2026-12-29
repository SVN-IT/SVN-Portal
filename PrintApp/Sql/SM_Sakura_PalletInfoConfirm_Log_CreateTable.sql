-- SM_Sakura_PalletInfoConfirm_Log — ghi lại mỗi lần 1 tài khoản bấm "Confirm & Continue" trên
-- modal cảnh báo thiếu PO Number/Inbound Reference/Warehouse Reference/Delivery Address
-- (palletInfoConfirmOverlay ở CartonSN.cshtml) — hành động này cho phép in tem Carton/Carton
-- Delivery/Pallet dù thiếu dữ liệu nên cần audit rõ ai bấm, lúc nào, thiếu đúng những trường nào.
-- Lưu giờ Trung Quốc (UTC+8), giống các bảng log khác của Sakura (SM_LabelPvidEANLog...).
-- Run against svn_pentaho.

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE object_id = OBJECT_ID('dbo.SM_Sakura_PalletInfoConfirm_Log'))
BEGIN
    CREATE TABLE dbo.SM_Sakura_PalletInfoConfirm_Log (
        Id             INT IDENTITY(1,1) PRIMARY KEY,
        WorkOrder      NVARCHAR(50)  NOT NULL,
        MissingFields  NVARCHAR(200) NOT NULL,
        ConfirmedBy    NVARCHAR(50)  NOT NULL,
        ConfirmedAt    DATETIME      NOT NULL
    );

    CREATE INDEX IX_SM_Sakura_PalletInfoConfirm_Log_WorkOrder ON dbo.SM_Sakura_PalletInfoConfirm_Log (WorkOrder);
    CREATE INDEX IX_SM_Sakura_PalletInfoConfirm_Log_ConfirmedAt ON dbo.SM_Sakura_PalletInfoConfirm_Log (ConfirmedAt);
END
GO
