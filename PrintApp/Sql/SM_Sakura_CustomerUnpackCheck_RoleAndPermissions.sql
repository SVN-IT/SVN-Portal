-- Seed ma trận Role x FeatureKey mặc định cho FeatureKey mới "CustomerUnpackCheck" (xem
-- Models/SakuraRolePermission.cs) — trang /sakura/unpackcheck (Customer Unpack Check).
-- Role được thấy chức năng này: Admin (luôn được phép, hardcode trong RolePermissionService,
-- không cần seed), LineLeader, Worker. Warehouse/Pmc mặc định KHÔNG có quyền (Admin có thể bật
-- thêm qua /admin/permissions nếu cần).
-- Run against svn_pentaho, SAU SM_Sakura_RolePermission_CreateTable.sql.

IF OBJECT_ID('dbo.SM_Sakura_RolePermission') IS NULL
BEGIN
    RAISERROR('SM_Sakura_RolePermission chưa tồn tại — chạy SM_Sakura_RolePermission_CreateTable.sql trước.', 16, 1);
    RETURN;
END
GO

;WITH Defaults AS (
    SELECT * FROM (VALUES
        -- Role,          FeatureKey,              IsAllowed
        (N'Worker',     N'CustomerUnpackCheck',  1),
        (N'LineLeader', N'CustomerUnpackCheck',  1),
        (N'Warehouse',  N'CustomerUnpackCheck',  0),
        (N'Pmc',        N'CustomerUnpackCheck',  0)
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
