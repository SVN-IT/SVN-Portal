USE [svn_pentaho];

-- Phần 2 của check_tg3pu_rename.sql (tách riêng để dễ thấy lỗi). CHỈ ĐỌC (SELECT), không dùng GO.
-- Chạy TỪNG CÂU: đặt con trỏ trong câu, Ctrl+Enter (macOS Cmd+Enter); lỗi thì DBeaver hiện ngay câu lỗi.

-- 7. Dòng ĐÃ CÓ tên mới (Toast-FG-TRO-CE-0006/0007-00): từ ngày nào đến ngày nào, và trùng ngày với dữ liệu tên cũ không
--    (trùng = đổi cả dữ liệu cũ sang tên mới thì ngày đó có 2 bộ dòng)
SELECT 'SVN_Target' AS bang, n.Operation AS ten_moi, NULL AS Type_value, COUNT(*) AS so_dong, MIN(n.Date_time) AS tu_ngay, MAX(n.Date_time) AS den_ngay,
       SUM(x.trung) AS trung_ngay_ten_cu
FROM [svn_pentaho].[dbo].[SVN_Target] n
OUTER APPLY (SELECT CASE WHEN EXISTS (SELECT 1 FROM [svn_pentaho].[dbo].[SVN_Target] o
                                      WHERE o.Operation = REPLACE(n.Operation, 'Toast-', 'TG3PU-') AND o.Date_time = n.Date_time)
                         THEN 1 ELSE 0 END AS trung) x
WHERE n.Operation IN ('Toast-FG-TRO-CE-0006-00', 'Toast-FG-TRO-CE-0007-00')
GROUP BY n.Operation
UNION ALL
SELECT 'SVN_Production_result_Viindoo', n.Operation, n.Type_value, COUNT(*), MIN(n.Date_time), MAX(n.Date_time),
       SUM(x.trung)
FROM [svn_pentaho].[dbo].[SVN_Production_result_Viindoo] n
OUTER APPLY (SELECT CASE WHEN EXISTS (SELECT 1 FROM [svn_pentaho].[dbo].[SVN_Production_result_Viindoo] o
                                      WHERE o.Operation = REPLACE(n.Operation, 'Toast-', 'TG3PU-') AND o.Date_time = n.Date_time
                                        AND o.Type_value = n.Type_value AND o.Shift = n.Shift)
                         THEN 1 ELSE 0 END AS trung) x
WHERE n.Operation IN ('Toast-FG-TRO-CE-0006-00', 'Toast-FG-TRO-CE-0007-00')
GROUP BY n.Operation, n.Type_value
ORDER BY 1, 2, 3;

-- 8. Tên cũ / tên mới ở các bảng khác có cột Operation (từ câu 6)
SELECT 'SVN_daily_target' AS bang,
       SUM(CASE WHEN Operation LIKE 'TG3PU-FG-TRO-CE-000[67]-00' THEN 1 ELSE 0 END) AS ten_cu,
       SUM(CASE WHEN Operation LIKE 'Toast-FG-TRO-CE-000[67]-00' THEN 1 ELSE 0 END) AS ten_moi
FROM [svn_pentaho].[dbo].[SVN_daily_target]
UNION ALL SELECT 'SVN_target_temp',
       SUM(CASE WHEN Operation LIKE 'TG3PU-FG-TRO-CE-000[67]-00' THEN 1 ELSE 0 END), SUM(CASE WHEN Operation LIKE 'Toast-FG-TRO-CE-000[67]-00' THEN 1 ELSE 0 END)
FROM [svn_pentaho].[dbo].[SVN_target_temp]
UNION ALL SELECT 'SVN_Production_result_Viindoo_summary',
       SUM(CASE WHEN Operation LIKE 'TG3PU-FG-TRO-CE-000[67]-00' THEN 1 ELSE 0 END), SUM(CASE WHEN Operation LIKE 'Toast-FG-TRO-CE-000[67]-00' THEN 1 ELSE 0 END)
FROM [svn_pentaho].[dbo].[SVN_Production_result_Viindoo_summary]
UNION ALL SELECT 'SVN_production_summary',
       SUM(CASE WHEN Operation LIKE 'TG3PU-FG-TRO-CE-000[67]-00' THEN 1 ELSE 0 END), SUM(CASE WHEN Operation LIKE 'Toast-FG-TRO-CE-000[67]-00' THEN 1 ELSE 0 END)
FROM [svn_pentaho].[dbo].[SVN_production_summary]
UNION ALL SELECT 'SVN_Production_result',
       SUM(CASE WHEN Operation LIKE 'TG3PU-FG-TRO-CE-000[67]-00' THEN 1 ELSE 0 END), SUM(CASE WHEN Operation LIKE 'Toast-FG-TRO-CE-000[67]-00' THEN 1 ELSE 0 END)
FROM [svn_pentaho].[dbo].[SVN_Production_result]
UNION ALL SELECT 'SM_Operation',
       SUM(CASE WHEN Operation LIKE 'TG3PU-FG-TRO-CE-000[67]-00' THEN 1 ELSE 0 END), SUM(CASE WHEN Operation LIKE 'Toast-FG-TRO-CE-000[67]-00' THEN 1 ELSE 0 END)
FROM [svn_pentaho].[dbo].[SM_Operation]
UNION ALL SELECT 'SVN_Label_Info',
       SUM(CASE WHEN Operation LIKE 'TG3PU-FG-TRO-CE-000[67]-00' THEN 1 ELSE 0 END), SUM(CASE WHEN Operation LIKE 'Toast-FG-TRO-CE-000[67]-00' THEN 1 ELSE 0 END)
FROM [svn_pentaho].[dbo].[SVN_Label_Info]
UNION ALL SELECT 'SVN_Scan_Code_Info',
       SUM(CASE WHEN Operation LIKE 'TG3PU-FG-TRO-CE-000[67]-00' THEN 1 ELSE 0 END), SUM(CASE WHEN Operation LIKE 'Toast-FG-TRO-CE-000[67]-00' THEN 1 ELSE 0 END)
FROM [svn_pentaho].[dbo].[SVN_Scan_Code_Info]
UNION ALL SELECT 'SVN_Defect_Record',
       SUM(CASE WHEN Operation LIKE 'TG3PU-FG-TRO-CE-000[67]-00' THEN 1 ELSE 0 END), SUM(CASE WHEN Operation LIKE 'Toast-FG-TRO-CE-000[67]-00' THEN 1 ELSE 0 END)
FROM [svn_pentaho].[dbo].[SVN_Defect_Record]
UNION ALL SELECT 'SVN_Downtime_Info',
       SUM(CASE WHEN Operation LIKE 'TG3PU-FG-TRO-CE-000[67]-00' THEN 1 ELSE 0 END), SUM(CASE WHEN Operation LIKE 'Toast-FG-TRO-CE-000[67]-00' THEN 1 ELSE 0 END)
FROM [svn_pentaho].[dbo].[SVN_Downtime_Info]
UNION ALL SELECT 'SVN_Conditions_Check_PD_Line',
       SUM(CASE WHEN Operation LIKE 'TG3PU-FG-TRO-CE-000[67]-00' THEN 1 ELSE 0 END), SUM(CASE WHEN Operation LIKE 'Toast-FG-TRO-CE-000[67]-00' THEN 1 ELSE 0 END)
FROM [svn_pentaho].[dbo].[SVN_Conditions_Check_PD_Line]
UNION ALL SELECT 'SVN_Notifications',
       SUM(CASE WHEN Operation LIKE 'TG3PU-FG-TRO-CE-000[67]-00' THEN 1 ELSE 0 END), SUM(CASE WHEN Operation LIKE 'Toast-FG-TRO-CE-000[67]-00' THEN 1 ELSE 0 END)
FROM [svn_pentaho].[dbo].[SVN_Notifications];
