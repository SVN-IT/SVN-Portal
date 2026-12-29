-- Ma trận Role x Chức năng cho Sakura — Admin chỉnh qua /admin/permissions (AdminController),
-- thực thi bởi PrintApp/Filters/RequireFeatureAttribute.cs trên từng action của SakuraController.
-- Role "Admin" KHÔNG có dòng nào trong bảng này — luôn được phép mọi FeatureKey (hardcode trong
-- filter), tránh Admin tự khoá quyền của chính mình. Run against svn_pentaho.
--
-- Đồng thời thêm role "Warehouse" (chỉ dùng Universal Lookup + Print Label WH theo mặc định)
-- vào CK_SM_Sakura_UserPermission_Role.

-- 1) Cho phép role "Warehouse" trong bảng tài khoản.
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_SM_Sakura_UserPermission_Role')
BEGIN
    ALTER TABLE dbo.SM_Sakura_UserPermission DROP CONSTRAINT CK_SM_Sakura_UserPermission_Role;
END
GO

ALTER TABLE dbo.SM_Sakura_UserPermission
    ADD CONSTRAINT CK_SM_Sakura_UserPermission_Role CHECK (Role IN (N'Worker', N'LineLeader', N'Admin', N'Warehouse'));
GO

-- 2) Bảng ma trận Role x FeatureKey.
IF OBJECT_ID('dbo.SM_Sakura_RolePermission') IS NULL
BEGIN
    CREATE TABLE dbo.SM_Sakura_RolePermission (
        Id         INT IDENTITY(1,1) PRIMARY KEY,
        Role       NVARCHAR(20) NOT NULL,
        FeatureKey NVARCHAR(50) NOT NULL,
        IsAllowed  BIT NOT NULL DEFAULT (0),
        UpdatedAt  DATETIME NOT NULL DEFAULT (GETDATE()),
        UpdatedBy  NVARCHAR(100) NULL
    );

    CREATE UNIQUE INDEX IX_SM_Sakura_RolePermission_RoleFeature ON dbo.SM_Sakura_RolePermission (Role, FeatureKey);
END
GO

-- 3) Seed mặc định — GIỮ NGUYÊN hành vi hiện tại của Worker/LineLeader (không đổi gì so với
-- trước khi có bảng này), chỉ thêm Warehouse = chỉ Lookup + WhLabel. Admin không cần seed (luôn
-- được phép mọi thứ, xem RequireFeatureAttribute).
;WITH Defaults AS (
    SELECT * FROM (VALUES
        -- Role,          FeatureKey,          IsAllowed
        (N'Worker',     N'Lookup',           1),
        (N'Worker',     N'WhLabel',          0),
        (N'Worker',     N'SnLabel',          1),
        (N'Worker',     N'SnLabelReprint',   0),
        (N'Worker',     N'CartonSn',         1),
        (N'Worker',     N'CartonSnReprint',  0),
        (N'Worker',     N'Rework',           0),
        (N'Worker',     N'ReworkHistory',    1),
        (N'Worker',     N'General',          1),

        (N'LineLeader', N'Lookup',           1),
        (N'LineLeader', N'WhLabel',          1),
        (N'LineLeader', N'SnLabel',          1),
        (N'LineLeader', N'SnLabelReprint',   1),
        (N'LineLeader', N'CartonSn',         1),
        (N'LineLeader', N'CartonSnReprint',  1),
        (N'LineLeader', N'Rework',           1),
        (N'LineLeader', N'ReworkHistory',    1),
        (N'LineLeader', N'General',          1),

        (N'Warehouse',  N'Lookup',           1),
        (N'Warehouse',  N'WhLabel',          1),
        (N'Warehouse',  N'SnLabel',          0),
        (N'Warehouse',  N'SnLabelReprint',   0),
        (N'Warehouse',  N'CartonSn',         0),
        (N'Warehouse',  N'CartonSnReprint',  0),
        (N'Warehouse',  N'Rework',           0),
        (N'Warehouse',  N'ReworkHistory',    0),
        (N'Warehouse',  N'General',          0)
    ) AS v(Role, FeatureKey, IsAllowed)
)
INSERT INTO dbo.SM_Sakura_RolePermission (Role, FeatureKey, IsAllowed, UpdatedAt, UpdatedBy)
SELECT d.Role, d.FeatureKey, d.IsAllowed, GETDATE(), N'seed'
FROM Defaults d
WHERE NOT EXISTS (
    SELECT 1 FROM dbo.SM_Sakura_RolePermission p
    WHERE p.Role = d.Role AND p.FeatureKey = d.FeatureKey
);
GO
