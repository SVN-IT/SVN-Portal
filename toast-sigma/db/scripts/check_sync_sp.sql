USE [svn_pentaho];

-- Kiểm tra sau khi sửa SP đồng bộ dashboard (SVN_Sync_Production_By_Hour / _1s). CHỈ ĐỌC (SELECT), không dùng GO.
-- Chạy TỪNG CÂU: đặt con trỏ trong câu, Cmd+Enter.

-- 1. Các Operation TG3PU mà SP _1s (điều kiện LIKE 'TG3PU%') sẽ ghi đè Production Qty: mỗi Operation đang có số từ đâu (30 ngày gần nhất).
--    so_log = dòng SVN_ProductionInputLogs (nguồn của _1s), so_lenh_done = lệnh done trên Viindoo (nguồn của SP Viindoo).
--    Operation có so_lenh_done > 0 mà so_log = 0 -> sau khi sửa, _1s sẽ ghi 0 cho Operation đó (mất số Viindoo).
SELECT m.Operation, m.product_id,
       (SELECT COUNT(*) FROM [svn_pentaho].[dbo].[SVN_ProductionInputLogs] l
         WHERE l.product_id = m.product_id AND l.date_finished >= DATEADD(DAY, -30, GETDATE())) AS so_log,
       (SELECT COUNT(*) FROM [svn_pentaho].[dbo].[SVN_mrp_production_1] a
         WHERE a.product_id = m.product_id AND a.state = 'done' AND a.date_finished >= DATEADD(DAY, -30, GETDATE())) AS so_lenh_done
FROM [svn_pentaho].[dbo].[ProductMapping] m
WHERE m.Operation LIKE 'TG3PU%'
ORDER BY m.Operation, m.product_id;

-- 2. Job SQL Agent nào gọi 2 SP này, có bật không, chạy bao lâu 1 lần (freq_subday_type 4 = phút, 8 = giờ; freq_subday_interval = mỗi bao nhiêu).
--    Không có dòng nào = không có job (hoặc tài khoản không có quyền đọc msdb: khi đó báo lỗi quyền).
SELECT j.name AS job, j.enabled AS job_bat, st.step_name, st.command,
       sc.name AS lich, sc.enabled AS lich_bat, sc.freq_subday_type, sc.freq_subday_interval
FROM [msdb].[dbo].[sysjobs] j
JOIN [msdb].[dbo].[sysjobsteps] st ON st.job_id = j.job_id
LEFT JOIN [msdb].[dbo].[sysjobschedules] js ON js.job_id = j.job_id
LEFT JOIN [msdb].[dbo].[sysschedules] sc ON sc.schedule_id = js.schedule_id
WHERE st.command LIKE '%SVN_Sync_Production_By_Hour%';
