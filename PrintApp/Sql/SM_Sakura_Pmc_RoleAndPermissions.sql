-- Thêm role "Pmc" (PMC tự nhập PO Number/Inbound Reference/Warehouse Reference/Delivery theo Work
-- Order qua trang /sakura/pmc — xem PalletInfoTemplate.cs/PmcService.cs) + seed ma trận quyền mặc
-- định cho 2 FeatureKey mới "PmcPalletInfo"/"PmcPalletInfoEdit" (xem SakuraRolePermission.cs).
-- Run against svn_pentaho, SAU SM_Sakura_RolePermission_CreateTable.sql.

-- 1) Cho phép role "Pmc" trong bảng tài khoản.
IF EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = 'CK_SM_Sakura_UserPermission_Role')
BEGIN
    ALTER TABLE dbo.SM_Sakura_UserPermission DROP CONSTRAINT CK_SM_Sakura_UserPermission_Role;
END
GO

ALTER TABLE dbo.SM_Sakura_UserPermission
    ADD CONSTRAINT CK_SM_Sakura_UserPermission_Role CHECK (Role IN (N'Worker', N'LineLeader', N'Admin', N'Warehouse', N'Pmc'));
GO

-- 2) Seed mặc định cho ma trận Role x FeatureKey — LineLeader xem được trang PMC (không sửa được),
-- Pmc xem + sửa được. Worker/Warehouse mặc định KHÔNG có quyền (Admin có thể bật thêm qua
-- /admin/permissions nếu cần). Admin không cần seed (luôn được phép mọi thứ).
IF OBJECT_ID('dbo.SM_Sakura_RolePermission') IS NULL
BEGIN
    RAISERROR('SM_Sakura_RolePermission chưa tồn tại — chạy SM_Sakura_RolePermission_CreateTable.sql trước.', 16, 1);
    RETURN;
END
GO

;WITH Defaults AS (
    SELECT * FROM (VALUES
        -- Role,          FeatureKey,             IsAllowed
        (N'Worker',     N'PmcPalletInfo',       0),
        (N'Worker',     N'PmcPalletInfoEdit',   0),

        (N'LineLeader', N'PmcPalletInfo',       1),
        (N'LineLeader', N'PmcPalletInfoEdit',   0),

        (N'Warehouse',  N'PmcPalletInfo',       0),
        (N'Warehouse',  N'PmcPalletInfoEdit',   0),

        (N'Pmc',        N'PmcPalletInfo',       1),
        (N'Pmc',        N'PmcPalletInfoEdit',   1)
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
