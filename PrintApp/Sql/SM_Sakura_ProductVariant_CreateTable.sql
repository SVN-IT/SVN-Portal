-- Nguồn DUY NHẤT cho mapping Variant Code <-> Color <-> SKU/PV ID <-> Description <-> EAN — thay
-- cho hardcode rải rác trước đây ở SakuraService.Variants/VariantColorMap, ZplTemplates.
-- CartonColorMeta, ViidooService.ValidColors. Đổi Description/EAN, hay thêm màu mới -> chỉ
-- INSERT/UPDATE bảng này, KHÔNG cần build lại code. Xem PrintApp/Services/SerialConfigService.cs.
-- Run against svn_pentaho.

CREATE TABLE dbo.SM_Sakura_ProductVariant (
    Id            INT IDENTITY(1,1) PRIMARY KEY,
    ModelPrefix   NVARCHAR(10)  NOT NULL DEFAULT 'RM15A',
    VariantCode   NVARCHAR(2)   NOT NULL,
    ColorName     NVARCHAR(50)  NOT NULL,
    SkuPvId       NVARCHAR(50)  NOT NULL,
    Description   NVARCHAR(100) NOT NULL,
    Ean           NVARCHAR(20)  NULL,
    IsActive      BIT           NOT NULL DEFAULT 1,
    UpdatedAt     DATETIME2     NOT NULL DEFAULT SYSUTCDATETIME(),
    UpdatedBy     NVARCHAR(100) NULL,
    CONSTRAINT UQ_SM_Sakura_ProductVariant_Code  UNIQUE (ModelPrefix, VariantCode),
    CONSTRAINT UQ_SM_Sakura_ProductVariant_Color UNIQUE (ModelPrefix, ColorName)
);
GO

-- Dữ liệu hiện tại (đang hardcode trong code) + màu mới "Shibo Leather" (Variant "03") theo yêu
-- cầu. SkuPvId/Ean của Shibo Leather để RỖNG tạm — BỔ SUNG trước khi in tem thật cho màu này,
-- nếu không tem sẽ in ra ô SKU/PV ID trống (không bị chặn in, chỉ thiếu thông tin trên tem).
INSERT INTO dbo.SM_Sakura_ProductVariant (ModelPrefix, VariantCode, ColorName, SkuPvId, Description, Ean) VALUES
('RM15A', '00', 'Blue',          'RM15A-1000NW', 'FOLIO BLUE',          '7090045253151'),
('RM15A', '01', 'Pink',          'RM15A-1001NW', 'FOLIO PINK',          '7090045253168'),
('RM15A', '02', 'Green',         'RM15A-1002NW', 'FOLIO GREEN',         '7090045253175'),
('RM15A', '03', 'Shibo Leather', '',             'FOLIO SHIBO LEATHER', NULL);
GO
