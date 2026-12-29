-- SM_Sakura_Shipment / SM_Sakura_Shipment_Line -- "Create Shipment" o /sakura/pmc (tab Create
-- Shipment). 1 dong SM_Sakura_Shipment = 1 don (giong Sale Order tren Odoo), OrderNumber tu sinh
-- dang "S00001" ngay luc bam Confirm (xem PmcService.CreateShipmentAsync). SM_Sakura_Shipment_Line
-- = cac dong Order Lines (Product/Description/Quantity/Unit) thuoc don do. Run against svn_pentaho.
--
-- OrderNumber: "S00001", "S00002"... sinh tu dong luc Confirm.
-- CustomerId: res.partner id tren Odoo (co the null neu go tay khong khop goi y).
-- OrderDate: LUON = thoi diem bam Confirm (server tu set, khong nhan tu client).
-- Status: draft/confirmed/loading/shipped/cancelled (statusbar tren UI, transition that chua co).
-- CreatedBy: username dang nhap luc Confirm (User.Identity.Name), null neu an danh.
--
-- Moi CREATE TABLE/CREATE INDEX duoc boc trong EXEC('...') thay vi dua thang vao batch -- tranh
-- phu thuoc vao "GO" (client-side batch separator, mot so cong cu khong hieu/tu strip mat no khi
-- copy file, gay loi "Incorrect syntax" o statement CREATE TABLE thu 2). Toan bo script nay chay
-- duoc trong DUY NHAT 1 batch, khong can GO.

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE object_id = OBJECT_ID('dbo.SM_Sakura_Shipment'))
BEGIN
    EXEC('CREATE TABLE dbo.SM_Sakura_Shipment (
        Id               INT IDENTITY(1,1) PRIMARY KEY,
        OrderNumber      NVARCHAR(20) NOT NULL,
        CustomerId       INT NULL,
        CustomerName     NVARCHAR(255) NOT NULL,
        InvoiceAddress   NVARCHAR(500) NULL,
        DeliveryAddress  NVARCHAR(500) NULL,
        PoErp            NVARCHAR(100) NULL,
        OrderDate        DATETIME NOT NULL,
        ExpirationDate   DATETIME NULL,
        PaymentTerms     NVARCHAR(20) NULL,
        DeadlineErp      DATETIME NULL,
        Notes            NVARCHAR(MAX) NULL,
        Status           NVARCHAR(20) NOT NULL DEFAULT ''confirmed'',
        CreatedAt        DATETIME NOT NULL,
        CreatedBy        NVARCHAR(100) NULL
    )');

    EXEC('CREATE UNIQUE INDEX IX_SM_Sakura_Shipment_OrderNumber ON dbo.SM_Sakura_Shipment (OrderNumber)');
    EXEC('CREATE INDEX IX_SM_Sakura_Shipment_CreatedAt ON dbo.SM_Sakura_Shipment (CreatedAt)');
    EXEC('CREATE INDEX IX_SM_Sakura_Shipment_Status ON dbo.SM_Sakura_Shipment (Status)');
END

-- LineIndex: thu tu dong trong don (0-based, theo thu tu nhap o UI).
-- ProductId: product.template id tren Odoo (co the null neu go tay).
-- ProductName: display_name Odoo dang "[default_code] name".

IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE object_id = OBJECT_ID('dbo.SM_Sakura_Shipment_Line'))
BEGIN
    EXEC('CREATE TABLE dbo.SM_Sakura_Shipment_Line (
        Id           INT IDENTITY(1,1) PRIMARY KEY,
        ShipmentId   INT NOT NULL,
        LineIndex    INT NOT NULL,
        ProductId    INT NULL,
        ProductName  NVARCHAR(255) NOT NULL,
        Description  NVARCHAR(500) NULL,
        Quantity     DECIMAL(18,3) NOT NULL DEFAULT 0,
        Unit         NVARCHAR(50) NULL,
        CONSTRAINT FK_SM_Sakura_Shipment_Line_Shipment FOREIGN KEY (ShipmentId)
            REFERENCES dbo.SM_Sakura_Shipment (Id) ON DELETE CASCADE
    )');

    EXEC('CREATE INDEX IX_SM_Sakura_Shipment_Line_ShipmentId ON dbo.SM_Sakura_Shipment_Line (ShipmentId)');
END

-- CustomerAddress: dia chi THAT cua Customer lay tu Odoo (res.partner) -- hien duoi dang "text phu"
-- o duoi o Customer luc nhap lieu (Invoice/Delivery Address hien TEN Customer, khong phai dia chi
-- nay). Luu lai de Detail view hien lai dung y nhu luc tao. Cot moi, NULL, khong backfill du lieu cu.
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.SM_Sakura_Shipment') AND name = 'CustomerAddress')
    EXEC('ALTER TABLE dbo.SM_Sakura_Shipment ADD CustomerAddress NVARCHAR(500) NULL');

-- ============================================================================================
-- WH "Shipment" tab (/print/sakura/whlabel) -- WH quet Pallet Number de doi chieu + cong don vao
-- Order Line, khong doi gi ben PMC. Khop Pallet <-> Order Line theo PRODUCT CODE (default_code),
-- KHONG theo WO (PMC khong khai WO o dong nao ca -- xem PmcService.CreateShipmentAsync, ProductCode
-- duoc TU TACH ra tu ProductName -- "[default_code] name" -- ngay luc PMC bam Confirm, khong can
-- PMC nhap gi them).
-- ============================================================================================

-- ProductCode: tach tu ProductName ("[default_code] name") luc Confirm, dung de WH doi chieu Pallet.
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.SM_Sakura_Shipment_Line') AND name = 'ProductCode')
    EXEC('ALTER TABLE dbo.SM_Sakura_Shipment_Line ADD ProductCode NVARCHAR(50) NULL');

-- DeliveredQty: CHI duoc cong don qua WH quet Pallet (PmcWhService.ScanPalletAsync), khong nhan
-- gia tri tu client. Dong day du (DeliveredQty = Quantity) moi duoc tinh la "da giao du" cho dong do.
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.SM_Sakura_Shipment_Line') AND name = 'DeliveredQty')
    EXEC('ALTER TABLE dbo.SM_Sakura_Shipment_Line ADD DeliveredQty DECIMAL(18,3) NOT NULL DEFAULT 0');

-- SM_Sakura_Shipment_Line_Scan: audit trail moi lan WH quet 1 Pallet vao 1 Order Line -- cho phep
-- WH go (undo) DUNG lan quet nham ma khong dung toi cac lan quet dung khac cua cung dong do.
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE object_id = OBJECT_ID('dbo.SM_Sakura_Shipment_Line_Scan'))
BEGIN
    EXEC('CREATE TABLE dbo.SM_Sakura_Shipment_Line_Scan (
        Id                INT IDENTITY(1,1) PRIMARY KEY,
        ShipmentLineId    INT NOT NULL,
        PalletNumber      NVARCHAR(30) NOT NULL,
        WorkOrder         NVARCHAR(50) NULL,
        QuantityScanned   DECIMAL(18,3) NOT NULL,
        ScannedAt         DATETIME NOT NULL,
        ScannedBy         NVARCHAR(100) NULL,
        CONSTRAINT FK_SM_Sakura_Shipment_Line_Scan_Line FOREIGN KEY (ShipmentLineId)
            REFERENCES dbo.SM_Sakura_Shipment_Line (Id) ON DELETE CASCADE
    )');

    EXEC('CREATE INDEX IX_SM_Sakura_Shipment_Line_Scan_ShipmentLineId ON dbo.SM_Sakura_Shipment_Line_Scan (ShipmentLineId)');
    EXEC('CREATE INDEX IX_SM_Sakura_Shipment_Line_Scan_PalletNumber ON dbo.SM_Sakura_Shipment_Line_Scan (PalletNumber)');
END

-- ShippedAt/ShippedBy: audit lan bam "Mark Shipped" that (PmcWhService.MarkShippedAsync) -- khac
-- CreatedAt/CreatedBy (luc PMC Confirm tao phieu).
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.SM_Sakura_Shipment') AND name = 'ShippedAt')
    EXEC('ALTER TABLE dbo.SM_Sakura_Shipment ADD ShippedAt DATETIME NULL');

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.SM_Sakura_Shipment') AND name = 'ShippedBy')
    EXEC('ALTER TABLE dbo.SM_Sakura_Shipment ADD ShippedBy NVARCHAR(100) NULL');

-- Audit day du cho Sua/Huy/Xoa (PmcService.UpdateShipmentAsync/CancelShipmentAsync/DeleteShipmentsAsync)
-- -- truoc chi co CreatedBy/At va ShippedBy/At, thieu vet cho 3 hanh dong con lai.
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.SM_Sakura_Shipment') AND name = 'UpdatedAt')
    EXEC('ALTER TABLE dbo.SM_Sakura_Shipment ADD UpdatedAt DATETIME NULL');

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.SM_Sakura_Shipment') AND name = 'UpdatedBy')
    EXEC('ALTER TABLE dbo.SM_Sakura_Shipment ADD UpdatedBy NVARCHAR(100) NULL');

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.SM_Sakura_Shipment') AND name = 'CancelledAt')
    EXEC('ALTER TABLE dbo.SM_Sakura_Shipment ADD CancelledAt DATETIME NULL');

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.SM_Sakura_Shipment') AND name = 'CancelledBy')
    EXEC('ALTER TABLE dbo.SM_Sakura_Shipment ADD CancelledBy NVARCHAR(100) NULL');

-- IsDeleted: soft-delete (dung quy uoc san co cua he thong, xem SM_Sakura_CartonLabel_Data.IsDeleted)
-- thay cho hard-delete truoc day -- xoa bulk o PMC List gio CHI danh dau, khong mat du lieu that,
-- co the tra cuu/khoi phuc thu cong qua DB khi can.
IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.SM_Sakura_Shipment') AND name = 'IsDeleted')
    EXEC('ALTER TABLE dbo.SM_Sakura_Shipment ADD IsDeleted BIT NOT NULL DEFAULT 0');

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.SM_Sakura_Shipment') AND name = 'DeletedAt')
    EXEC('ALTER TABLE dbo.SM_Sakura_Shipment ADD DeletedAt DATETIME NULL');

IF NOT EXISTS (SELECT 1 FROM sys.columns WHERE object_id = OBJECT_ID('dbo.SM_Sakura_Shipment') AND name = 'DeletedBy')
    EXEC('ALTER TABLE dbo.SM_Sakura_Shipment ADD DeletedBy NVARCHAR(100) NULL');
