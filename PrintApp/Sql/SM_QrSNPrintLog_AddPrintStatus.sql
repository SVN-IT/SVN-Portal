-- Thêm cột PrintStatus để track trạng thái in thực tế theo từng serial.
-- 'printed' = đã in thành công (default cho data cũ)
-- 'pending' = đã generate serial nhưng chưa confirm in xong (WO-based prints)
IF NOT EXISTS (
    SELECT 1 FROM sys.columns
    WHERE object_id = OBJECT_ID('SM_QrSNPrintLog') AND name = 'PrintStatus'
)
    ALTER TABLE SM_QrSNPrintLog
        ADD PrintStatus NVARCHAR(10) NOT NULL
            CONSTRAINT DF_SM_QrSNPrintLog_PrintStatus DEFAULT 'printed';
