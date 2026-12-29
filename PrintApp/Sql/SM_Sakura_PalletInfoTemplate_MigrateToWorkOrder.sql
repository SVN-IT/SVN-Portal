-- Đổi SM_Sakura_PalletInfoTemplate từ "Pallet Info Template" chọn thủ công theo TemplateName
-- (tính năng đã bị bỏ từ trước, không còn code nào gọi tới) sang lưu PO Number/Inbound Reference/
-- Warehouse Reference/Delivery Address THEO WORK ORDER, do PMC tự nhập qua trang /sakura/pmc —
-- thay thế cho việc parse field "x_informationpallet" trên Odoo (người tạo WO không biết mấy
-- thông tin này, chỉ PMC mới biết). Run against svn_pentaho.
--
-- Dữ liệu Template cũ KHÔNG còn ý nghĩa (không gắn với Work Order nào) -> xoá sạch trước khi đổi
-- cấu trúc bảng.

IF OBJECT_ID('dbo.SM_Sakura_PalletInfoTemplate') IS NULL
BEGIN
    RAISERROR('SM_Sakura_PalletInfoTemplate chưa tồn tại — chạy SM_Sakura_PalletInfoTemplate_CreateTable.sql trước.', 16, 1);
    RETURN;
END
GO

-- 1) Xoá sạch dữ liệu Template cũ.
TRUNCATE TABLE dbo.SM_Sakura_PalletInfoTemplate;
GO

-- 2) Gỡ unique constraint cũ trên TemplateName (tên tự sinh, không cố định — tự tìm theo cột).
DECLARE @oldUqName sysname;
SELECT @oldUqName = kc.name
FROM sys.key_constraints kc
JOIN sys.index_columns ic ON ic.object_id = kc.parent_object_id AND ic.index_id = kc.unique_index_id
JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
WHERE kc.parent_object_id = OBJECT_ID('dbo.SM_Sakura_PalletInfoTemplate') AND c.name = 'TemplateName';

IF @oldUqName IS NOT NULL
    EXEC('ALTER TABLE dbo.SM_Sakura_PalletInfoTemplate DROP CONSTRAINT ' + @oldUqName);

-- Cũng có thể là unique INDEX thay vì constraint tuỳ cách tạo trước đây — gỡ luôn nếu có.
IF EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.SM_Sakura_PalletInfoTemplate') AND name = 'UQ_SM_Sakura_PalletInfoTemplate_Name')
    DROP INDEX UQ_SM_Sakura_PalletInfoTemplate_Name ON dbo.SM_Sakura_PalletInfoTemplate;
GO

-- 3) Xoá cột TemplateName, thêm WorkOrder + UpdatedBy.
IF EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.SM_Sakura_PalletInfoTemplate') AND name = 'TemplateName')
BEGIN
    ALTER TABLE dbo.SM_Sakura_PalletInfoTemplate DROP COLUMN TemplateName;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.SM_Sakura_PalletInfoTemplate') AND name = 'WorkOrder')
BEGIN
    ALTER TABLE dbo.SM_Sakura_PalletInfoTemplate ADD WorkOrder NVARCHAR(50) NOT NULL CONSTRAINT DF_SM_Sakura_PalletInfoTemplate_WorkOrder DEFAULT '';
    ALTER TABLE dbo.SM_Sakura_PalletInfoTemplate DROP CONSTRAINT DF_SM_Sakura_PalletInfoTemplate_WorkOrder;
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.SM_Sakura_PalletInfoTemplate') AND name = 'UpdatedBy')
BEGIN
    ALTER TABLE dbo.SM_Sakura_PalletInfoTemplate ADD UpdatedBy NVARCHAR(100) NULL;
END
GO

-- 4) Unique index mới trên WorkOrder — mỗi Work Order chỉ có đúng 1 dòng Pallet Info.
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID('dbo.SM_Sakura_PalletInfoTemplate') AND name = 'UQ_SM_Sakura_PalletInfoTemplate_WorkOrder')
BEGIN
    CREATE UNIQUE INDEX UQ_SM_Sakura_PalletInfoTemplate_WorkOrder ON dbo.SM_Sakura_PalletInfoTemplate (WorkOrder);
END
GO
