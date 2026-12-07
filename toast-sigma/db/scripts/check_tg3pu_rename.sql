USE [svn_pentaho];

-- XEM TRƯỚC khi đổi tên Operation TG3PU-FG-TRO-CE-0006-00 (Sling 1317) / TG3PU-FG-TRO-CE-0007-00 (Pouch 1341) -> Toast-FG-TRO-CE-000x-00.
-- CHỈ ĐỌC (SELECT), không sửa gì. Không dùng GO: chạy cả file bằng Alt+X (mỗi câu 1 tab kết quả) hoặc từng câu bằng Ctrl+Enter.
-- Dashboard dùng tên Operation ở 4 chỗ: ProductMapping, SVN_AppSetting (OperInfo, SVN-Portal và Sigma-Dashboard đọc chung bảng này),
-- SVN_Target, SVN_Production_result_Viindoo. Phải đổi đủ cả 4.

-- 1. ProductMapping: dòng cần đổi (mong đợi 1317 và 1341, mỗi sản phẩm 1 dòng)
SELECT m.product_id, m.Operation
FROM [svn_pentaho].[dbo].[ProductMapping] m
WHERE m.Operation IN ('TG3PU-FG-TRO-CE-0006-00', 'TG3PU-FG-TRO-CE-0007-00') OR m.product_id IN (1317, 1341)
ORDER BY m.product_id;

-- 2. Tên mới đã có chưa (mong đợi KHÔNG có dòng nào ở cả 4 bảng; có thì đổi tên sẽ bị trùng)
SELECT 'ProductMapping' AS bang, COUNT(*) AS so_dong FROM [svn_pentaho].[dbo].[ProductMapping]
 WHERE Operation IN ('Toast-FG-TRO-CE-0006-00', 'Toast-FG-TRO-CE-0007-00')
UNION ALL
SELECT 'SVN_Target', COUNT(*) FROM [svn_pentaho].[dbo].[SVN_Target]
 WHERE Operation IN ('Toast-FG-TRO-CE-0006-00', 'Toast-FG-TRO-CE-0007-00')
UNION ALL
SELECT 'SVN_Production_result_Viindoo', COUNT(*) FROM [svn_pentaho].[dbo].[SVN_Production_result_Viindoo]
 WHERE Operation IN ('Toast-FG-TRO-CE-0006-00', 'Toast-FG-TRO-CE-0007-00')
UNION ALL
SELECT 'SVN_AppSetting', COUNT(*) FROM [svn_pentaho].[dbo].[SVN_AppSetting]
 WHERE [Value] LIKE '%Toast-FG-TRO-CE-0006-00%' OR [Value] LIKE '%Toast-FG-TRO-CE-0007-00%';

-- 3. SVN_AppSetting: các dòng cấu hình có tên cũ (OperInfo...). Tên nằm trong chuỗi JSON ở cột Value: sửa đúng đoạn "Operation": "TG3PU-FG-...",
--    giữ "MasterOperation": "TG3PU" (tên nhóm / line), không đụng các Operation TG3PU-WSS03-... (bán thành phẩm, không phải Toast quét).
--    so_lan_0006 / so_lan_0007 = số lần tên xuất hiện trong Value (mong đợi 1 mỗi dòng OperInfo).
SELECT [Group], [Key], LEN([Value]) AS do_dai,
       (LEN([Value]) - LEN(REPLACE([Value], 'TG3PU-FG-TRO-CE-0006-00', ''))) / LEN('TG3PU-FG-TRO-CE-0006-00') AS so_lan_0006,
       (LEN([Value]) - LEN(REPLACE([Value], 'TG3PU-FG-TRO-CE-0007-00', ''))) / LEN('TG3PU-FG-TRO-CE-0007-00') AS so_lan_0007,
       SUBSTRING([Value], CHARINDEX('TG3PU-FG-TRO-CE-0006-00', [Value]) - 20, 200) AS doan_0006,
       SUBSTRING([Value], CHARINDEX('TG3PU-FG-TRO-CE-0007-00', [Value]) - 20, 200) AS doan_0007
FROM [svn_pentaho].[dbo].[SVN_AppSetting]
WHERE [Value] LIKE '%TG3PU-FG-TRO-CE-0006-00%' OR [Value] LIKE '%TG3PU-FG-TRO-CE-0007-00%';

-- 4. SVN_Target (target ngày): số dòng theo Operation, ngày đầu / cuối. Đổi từ hôm nay trở đi là đủ cho dashboard;
--    đổi cả ngày cũ thì lịch sử liền mạch theo tên mới
SELECT t.Operation, COUNT(*) AS so_dong, MIN(t.Date_time) AS tu_ngay, MAX(t.Date_time) AS den_ngay,
       SUM(CASE WHEN t.Date_time >= CAST(GETDATE() AS date) THEN 1 ELSE 0 END) AS tu_hom_nay
FROM [svn_pentaho].[dbo].[SVN_Target] t
WHERE t.Operation IN ('TG3PU-FG-TRO-CE-0006-00', 'TG3PU-FG-TRO-CE-0007-00')
GROUP BY t.Operation;

-- 5. SVN_Production_result_Viindoo (Target / Production Qty / NG_Qty theo ngày + ca): số dòng theo Operation và loại
SELECT v.Operation, v.Type_value, COUNT(*) AS so_dong, MIN(v.Date_time) AS tu_ngay, MAX(v.Date_time) AS den_ngay,
       SUM(CASE WHEN v.Date_time >= CAST(GETDATE() AS date) THEN 1 ELSE 0 END) AS tu_hom_nay
FROM [svn_pentaho].[dbo].[SVN_Production_result_Viindoo] v
WHERE v.Operation IN ('TG3PU-FG-TRO-CE-0006-00', 'TG3PU-FG-TRO-CE-0007-00')
GROUP BY v.Operation, v.Type_value
ORDER BY v.Operation, v.Type_value;

-- 6. Tìm ở bảng khác: mọi cột chữ của mọi bảng trong svn_pentaho có cột tên 'Operation' (ngoài 3 bảng trên).
--    Chỉ liệt kê bảng / cột để bạn tự xem (không tự quét dữ liệu, tránh chạy lâu trên bảng lớn).
SELECT s.name AS schema_name, t.name AS bang, c.name AS cot
FROM [svn_pentaho].[sys].[columns] c
JOIN [svn_pentaho].[sys].[tables] t ON t.object_id = c.object_id
JOIN [svn_pentaho].[sys].[schemas] s ON s.schema_id = t.schema_id
WHERE c.name LIKE '%Operation%'
  AND t.name NOT IN ('ProductMapping', 'SVN_Target', 'SVN_Production_result_Viindoo')
ORDER BY t.name, c.name;
