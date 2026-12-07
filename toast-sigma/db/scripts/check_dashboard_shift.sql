USE [svn_pentaho];

-- Kiểm tra cho trang chủ admin Toast (/toast/admin): bảng SVN_Production_result_Viindoo ghi ca đêm (qua 00:00) vào ngày nào, kiểu cột, có Time6 không.
-- CHỈ ĐỌC (SELECT), không dùng GO. Chạy TỪNG CÂU: đặt con trỏ trong câu, Cmd+Enter. Gửi lại kết quả cả 3 câu.

-- 1. Kiểu cột của 2 bảng Toast đọc (có Time6 không, Date_time là chữ hay ngày, product_id là số hay chữ)
SELECT TABLE_NAME, COLUMN_NAME, DATA_TYPE, CHARACTER_MAXIMUM_LENGTH
FROM [svn_pentaho].[INFORMATION_SCHEMA].[COLUMNS]
WHERE TABLE_NAME IN ('SVN_Production_result_Viindoo', 'ProductMapping')
ORDER BY TABLE_NAME, ORDINAL_POSITION;

-- 2. Dòng ca đêm 3 ngày gần nhất của Toast / Twist: Date_time là ngày bắt đầu ca (VD 20:00 ngày 26 → '20261126') hay ngày kết thúc
SELECT TOP 60 Date_time, Shift, Operation, Type_value, Time1, Time2, Time3, Time4, Time5
FROM [svn_pentaho].[dbo].[SVN_Production_result_Viindoo]
WHERE (Operation LIKE 'Toast%' OR Operation LIKE 'Twist%' OR Operation LIKE 'TG3%')
  AND Date_time >= CONVERT(char(8), DATEADD(DAY, -3, GETDATE()), 112)
ORDER BY Date_time DESC, Operation, Shift, Type_value;

-- 3. Mã nguồn SP dashboard đọc log (SVN_Sync_Production_By_Hour_1s): xem cách tính ngày / ca đêm. Bấm vào ô kết quả, copy toàn bộ gửi lại
SELECT OBJECT_DEFINITION(OBJECT_ID(N'[svn_pentaho].[dbo].[SVN_Sync_Production_By_Hour_1s]')) AS sp_1s;
