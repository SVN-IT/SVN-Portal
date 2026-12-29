-- Seed rows cho Shibo: đặt serial cuối cùng là RM15A036230107F (Aug 18 2026, line 1, running 07F = 253).
-- Chạy script này để hệ thống biết điểm bắt đầu; lần in tiếp theo sẽ tiếp tục từ 07G (= 254).

DECLARE @BatchId UNIQUEIDENTIFIER = NEWID();
DECLARE @PrintedAt DATETIME = '2026-09-09 19:08:12.580';

INSERT INTO SM_QrSNPrintLog
    (SerialNumber, Model, Variant, Color, ProductionLine, ProductionDate,
     RunningNumber, RunningNumberInt, PrintedAt, PrintedBy, BatchId,
     WorkOrder, Source, [Type], FullSerial, ReprintCount)
VALUES
    ('RM15A036230107F', 'RM15A', '03', 'Shibo', '1', '2026-08-18',
     '07F', 253, @PrintedAt, 'Admin', @BatchId,
     NULL, 'Manual', 'sn', 'RM15A036230107F', 0),

    ('A036230107F',     'RM15A', '03', 'Shibo', '1', '2026-08-18',
     '07F', 253, @PrintedAt, 'Admin', @BatchId,
     NULL, 'Manual', 'snmiddle', 'RM15A036230107F', 0);
