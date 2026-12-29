-- SM_Sakura_Warehouse_Inbound(_Pallet) / SM_Sakura_Warehouse_Outbound(_Pallet) -- 2 chuc nang moi,
-- DOC LAP hoan toan voi SM_Sakura_Shipment* (PMC Create Shipment giu nguyen, khong dung chung gi).
-- Tab "Nhap kho" / "Xuat kho" o /sakura/whlabel (xem PmcWarehouseService). Run against svn_pentaho.
--
-- NHAP KHO: 1 phieu (InboundCode tu sinh "IN00001") = chon 1 Product + quet nhieu Pallet vao cung
-- phieu do. Moi Pallet luu SNAPSHOT WorkOrder/Color/Quantity dung luc quet (SM_Sakura_CartonLabel_Data
-- co the doi sau, snapshot moi la nguon that de doi chieu luc Xuat kho).
--
-- XUAT KHO: 1 phieu (OutboundCode tu sinh "OUT00001") = quet nhieu Pallet ra, KHONG can chon Product
-- truoc. Moi Pallet quet ra phai: (1) co that (da in tem), (2) da tung Nhap kho, (3) chua tung Xuat
-- kho truoc do, (4) du lieu hien tai (Color/Quantity tra lai luc xuat) KHOP DUNG voi snapshot da luu
-- luc Nhap kho -- xem PmcWarehouseService.ScanOutboundPalletAsync.
--
-- Moi CREATE TABLE/CREATE INDEX boc trong EXEC('...') -- tranh phu thuoc "GO", xem ghi chu chi tiet
-- o SM_Sakura_Shipment_CreateTable.sql.

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE object_id = OBJECT_ID('dbo.SM_Sakura_Warehouse_Inbound'))
BEGIN
    EXEC('CREATE TABLE dbo.SM_Sakura_Warehouse_Inbound (
        Id           INT IDENTITY(1,1) PRIMARY KEY,
        InboundCode  NVARCHAR(20) NOT NULL,
        ProductId    INT NULL,
        ProductName  NVARCHAR(255) NOT NULL,
        ProductCode  NVARCHAR(50) NULL,
        CreatedAt    DATETIME NOT NULL,
        CreatedBy    NVARCHAR(100) NULL
    )');

    EXEC('CREATE UNIQUE INDEX IX_SM_Sakura_Warehouse_Inbound_InboundCode ON dbo.SM_Sakura_Warehouse_Inbound (InboundCode)');
    EXEC('CREATE INDEX IX_SM_Sakura_Warehouse_Inbound_CreatedAt ON dbo.SM_Sakura_Warehouse_Inbound (CreatedAt)');
END

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE object_id = OBJECT_ID('dbo.SM_Sakura_Warehouse_Inbound_Pallet'))
BEGIN
    EXEC('CREATE TABLE dbo.SM_Sakura_Warehouse_Inbound_Pallet (
        Id            INT IDENTITY(1,1) PRIMARY KEY,
        InboundId     INT NOT NULL,
        PalletNumber  NVARCHAR(30) NOT NULL,
        WorkOrder     NVARCHAR(50) NULL,
        Color         NVARCHAR(20) NULL,
        Quantity      DECIMAL(18,3) NOT NULL,
        ScannedAt     DATETIME NOT NULL,
        ScannedBy     NVARCHAR(100) NULL,
        Status        NVARCHAR(20) NOT NULL DEFAULT ''in_stock'',
        CONSTRAINT FK_SM_Sakura_Warehouse_Inbound_Pallet_Inbound FOREIGN KEY (InboundId)
            REFERENCES dbo.SM_Sakura_Warehouse_Inbound (Id) ON DELETE CASCADE
    )');

    EXEC('CREATE INDEX IX_SM_Sakura_Warehouse_Inbound_Pallet_InboundId ON dbo.SM_Sakura_Warehouse_Inbound_Pallet (InboundId)');
    EXEC('CREATE UNIQUE INDEX IX_SM_Sakura_Warehouse_Inbound_Pallet_PalletNumber ON dbo.SM_Sakura_Warehouse_Inbound_Pallet (PalletNumber)');
    EXEC('CREATE INDEX IX_SM_Sakura_Warehouse_Inbound_Pallet_Status ON dbo.SM_Sakura_Warehouse_Inbound_Pallet (Status)');
END

-- Nang cap chan trung PalletNumber tu index thuong -> UNIQUE (bang da tao truoc do se chi co index
-- thuong o buoc tren, khoi chay lai duoc vi table da ton tai). La lop chan cuoi cung o tang DB, phong
-- truong hop check "da Nhap kho chua" o code (PmcWarehouseService.CheckInboundPalletAsync) bi race.
IF EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_SM_Sakura_Warehouse_Inbound_Pallet_PalletNumber'
    AND object_id = OBJECT_ID('dbo.SM_Sakura_Warehouse_Inbound_Pallet') AND is_unique = 0)
BEGIN
    EXEC('DROP INDEX IX_SM_Sakura_Warehouse_Inbound_Pallet_PalletNumber ON dbo.SM_Sakura_Warehouse_Inbound_Pallet');
    EXEC('CREATE UNIQUE INDEX IX_SM_Sakura_Warehouse_Inbound_Pallet_PalletNumber ON dbo.SM_Sakura_Warehouse_Inbound_Pallet (PalletNumber)');
END

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE object_id = OBJECT_ID('dbo.SM_Sakura_Warehouse_Outbound'))
BEGIN
    EXEC('CREATE TABLE dbo.SM_Sakura_Warehouse_Outbound (
        Id           INT IDENTITY(1,1) PRIMARY KEY,
        OutboundCode NVARCHAR(20) NOT NULL,
        CreatedAt    DATETIME NOT NULL,
        CreatedBy    NVARCHAR(100) NULL
    )');

    EXEC('CREATE UNIQUE INDEX IX_SM_Sakura_Warehouse_Outbound_OutboundCode ON dbo.SM_Sakura_Warehouse_Outbound (OutboundCode)');
    EXEC('CREATE INDEX IX_SM_Sakura_Warehouse_Outbound_CreatedAt ON dbo.SM_Sakura_Warehouse_Outbound (CreatedAt)');
END

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE object_id = OBJECT_ID('dbo.SM_Sakura_Warehouse_Outbound_Pallet'))
BEGIN
    EXEC('CREATE TABLE dbo.SM_Sakura_Warehouse_Outbound_Pallet (
        Id                INT IDENTITY(1,1) PRIMARY KEY,
        OutboundId        INT NOT NULL,
        InboundPalletId   INT NOT NULL,
        PalletNumber      NVARCHAR(30) NOT NULL,
        WorkOrder         NVARCHAR(50) NULL,
        Color             NVARCHAR(20) NULL,
        Quantity          DECIMAL(18,3) NOT NULL,
        ScannedAt         DATETIME NOT NULL,
        ScannedBy         NVARCHAR(100) NULL,
        CONSTRAINT FK_SM_Sakura_Warehouse_Outbound_Pallet_Outbound FOREIGN KEY (OutboundId)
            REFERENCES dbo.SM_Sakura_Warehouse_Outbound (Id) ON DELETE CASCADE,
        CONSTRAINT FK_SM_Sakura_Warehouse_Outbound_Pallet_InboundPallet FOREIGN KEY (InboundPalletId)
            REFERENCES dbo.SM_Sakura_Warehouse_Inbound_Pallet (Id)
    )');

    EXEC('CREATE INDEX IX_SM_Sakura_Warehouse_Outbound_Pallet_OutboundId ON dbo.SM_Sakura_Warehouse_Outbound_Pallet (OutboundId)');
    EXEC('CREATE INDEX IX_SM_Sakura_Warehouse_Outbound_Pallet_PalletNumber ON dbo.SM_Sakura_Warehouse_Outbound_Pallet (PalletNumber)');
END

-- Ghi vet moi lan Undo 1 Pallet Nhap kho / bulk-delete phieu Nhap kho / bulk-delete phieu Xuat kho --
-- append-only, KHONG bao gio bi xoa/sua lai, de truy vet "ai da xoa gi, luc nao" (PmcWarehouseService
-- .UndoInboundPalletAsync / BulkDeleteInboundAsync / BulkDeleteOutboundAsync).
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE object_id = OBJECT_ID('dbo.SM_Sakura_Warehouse_AuditLog'))
BEGIN
    EXEC('CREATE TABLE dbo.SM_Sakura_Warehouse_AuditLog (
        Id            INT IDENTITY(1,1) PRIMARY KEY,
        Action        NVARCHAR(50) NOT NULL,
        RecordCode    NVARCHAR(20) NULL,
        PalletNumber  NVARCHAR(30) NULL,
        PerformedAt   DATETIME NOT NULL,
        PerformedBy   NVARCHAR(100) NULL
    )');

    EXEC('CREATE INDEX IX_SM_Sakura_Warehouse_AuditLog_PerformedAt ON dbo.SM_Sakura_Warehouse_AuditLog (PerformedAt)');
    EXEC('CREATE INDEX IX_SM_Sakura_Warehouse_AuditLog_RecordCode ON dbo.SM_Sakura_Warehouse_AuditLog (RecordCode)');
END
