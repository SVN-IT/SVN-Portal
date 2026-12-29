-- Nguồn DUY NHẤT cho danh sách Production Line hợp lệ + tên hiển thị — thay cho check hardcode
-- "line != '0' && line != '1'" trước đây ở SakuraService.GenerateNextSerialsAsync. Thêm/bớt line
-- vật lý -> chỉ INSERT/UPDATE bảng này, KHÔNG cần build lại code.
-- Run against svn_pentaho.

CREATE TABLE dbo.SM_Sakura_ProductionLine (
    Id             INT IDENTITY(1,1) PRIMARY KEY,
    LineIdentifier NVARCHAR(2)  NOT NULL,
    LineName       NVARCHAR(50) NOT NULL,
    IsActive       BIT          NOT NULL DEFAULT 1,
    UpdatedAt      DATETIME2    NOT NULL DEFAULT SYSUTCDATETIME(),
    UpdatedBy      NVARCHAR(100) NULL,
    CONSTRAINT UQ_SM_Sakura_ProductionLine_Identifier UNIQUE (LineIdentifier)
);
GO

-- 2 ký tự "0"/"1" hiện tại đều thuộc CÙNG 1 line vật lý "Golden line".
INSERT INTO dbo.SM_Sakura_ProductionLine (LineIdentifier, LineName) VALUES
('0', 'Golden line'),
('1', 'Golden line');
GO
