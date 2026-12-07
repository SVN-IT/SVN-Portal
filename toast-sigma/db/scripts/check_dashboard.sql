USE [svn_pentaho];

-- Kiểm tra đường dữ liệu Toast -> dashboard. CHỈ ĐỌC (SELECT), không sửa gì. Chạy bằng Alt+X, xem từng tab kết quả.
-- Không dùng GO (mỗi câu độc lập, chạy từng câu bằng Ctrl+Enter cũng được).
-- Đường đi: Toast ghi SVN_ProductionInputLogs -> SP SVN_Sync_Production_By_Hour_1s (product_id -> ProductMapping -> Operation có SVN_Target
-- hôm nay) -> UPDATE dòng 'Production Qty' của SVN_Production_result_Viindoo (dòng phải có sẵn, tạo ở màn /HourlyTarget) -> Sigma-Dashboard.

-- 1. Sản phẩm Toast đã cấu hình (Toast_Product) và Operation dashboard của nó. Operation trống = pcs của sản phẩm này KHÔNG lên dashboard.
--    Operation phải bắt đầu bằng 'Toast' / 'Astro' / 'Twist' (SP chỉ UPDATE các Operation đó). so_operation > 1 = cộng nhiều lần.
SELECT p.ProductId, p.DefaultCode, m.Operation,
       COUNT(m.Operation) OVER (PARTITION BY p.ProductId) AS so_operation,
       CASE WHEN m.Operation IS NULL THEN N'THIẾU ProductMapping'
            WHEN m.Operation NOT LIKE 'Toast%' AND m.Operation NOT LIKE 'Astro%' AND m.Operation NOT LIKE 'Twist%' THEN N'Operation không bắt đầu bằng Toast/Astro/Twist'
            ELSE 'OK' END AS ket_qua
FROM [svn_pentaho].[dbo].[Toast_Product] p
LEFT JOIN [svn_pentaho].[dbo].[ProductMapping] m ON m.product_id = p.ProductId
ORDER BY p.ProductId;

-- 2. Target hôm nay (ngày sản xuất: trước 08:00 là ca đêm của hôm qua) của các Operation đó. Không có dòng = SP bỏ qua Operation.
SELECT m.Operation, n.d AS ngay,
       (SELECT COUNT(*) FROM [svn_pentaho].[dbo].[SVN_Target] t WHERE t.Operation = m.Operation AND t.Date_time = n.d) AS so_dong_target,
       (SELECT COUNT(*) FROM [svn_pentaho].[dbo].[SVN_Production_result_Viindoo] v
         WHERE v.Operation = m.Operation AND v.Date_time = n.d AND v.Type_value = 'Production Qty') AS so_dong_production_qty
FROM (SELECT DISTINCT m.Operation FROM [svn_pentaho].[dbo].[ProductMapping] m
      JOIN [svn_pentaho].[dbo].[Toast_Product] p ON p.ProductId = m.product_id) m
CROSS APPLY (SELECT CASE WHEN CAST(GETDATE() AS time) < '08:00' THEN DATEADD(DAY, -1, CAST(GETDATE() AS date)) ELSE CAST(GETDATE() AS date) END AS d) n
ORDER BY m.Operation;

-- 3. Lệch giờ SP dùng (AddHours trong SectionConfig, theo company). Toast ghi date_finished giờ VN (giống Twist: DateTime.Now của server VN)
--    -> AddHours phải là 0. Nếu là 7 (để đổi giờ UTC của Viindoo) thì pcs Toast bị đẩy lệch 7 giờ trên dashboard.
SELECT [Group], [Key], [Value] FROM [svn_pentaho].[dbo].[SVN_AppSetting] WHERE [Key] = 'SectionConfig';

-- 4. Trigger trên bảng log: EF (Toast) INSERT kèm OUTPUT để lấy id, bảng có trigger thì INSERT lỗi -> báo lại để Toast khai báo trigger.
SELECT tr.name AS trigger_name, tr.is_disabled
FROM [svn_pentaho].[sys].[triggers] tr
WHERE tr.parent_id = OBJECT_ID('[svn_pentaho].[dbo].[SVN_ProductionInputLogs]');

-- 5. Cột của bảng log (Toast ghi: id, level, product_id, product_qty, date_finished, product_type, serial_code, component_list, state,
--    API_function, API_parameters, status, wo_code, master_wo_code, total_qty, remain_qty, consumed_wo_code). Cột NOT NULL khác danh sách
--    này mà không có default thì INSERT của Toast lỗi.
SELECT c.name, t.name AS kieu, c.max_length, c.is_nullable, c.is_identity, OBJECT_DEFINITION(c.default_object_id) AS mac_dinh
FROM [svn_pentaho].[sys].[columns] c
JOIN [svn_pentaho].[sys].[types] t ON t.user_type_id = c.user_type_id
WHERE c.object_id = OBJECT_ID('[svn_pentaho].[dbo].[SVN_ProductionInputLogs]')
ORDER BY c.column_id;

-- 6. Dòng log Toast 2 ngày gần nhất và tổng theo sản phẩm (so với tổng pcs box trên màn Đóng gói)
SELECT l.product_id, COUNT(*) AS so_dong, SUM(l.product_qty) AS tong_pcs, MIN(l.date_finished) AS dau, MAX(l.date_finished) AS cuoi
FROM [svn_pentaho].[dbo].[SVN_ProductionInputLogs] l
WHERE l.status = 'Toast' AND l.date_finished >= DATEADD(DAY, -2, CAST(GETDATE() AS date))
GROUP BY l.product_id;

-- 7. Đối chiếu: dòng log Toast không còn box nào trỏ tới (mồ côi, bị cộng thừa trên dashboard)
SELECT l.id, l.product_id, l.product_qty, l.date_finished, l.wo_code
FROM [svn_pentaho].[dbo].[SVN_ProductionInputLogs] l
WHERE l.status = 'Toast'
  AND NOT EXISTS (SELECT 1 FROM [svn_pentaho].[dbo].[Toast_Package] p
                  WHERE p.InputLogId = l.id OR CONCAT(',', p.InputLogPrevIds, ',') LIKE CONCAT('%,', l.id, ',%'));
