-- Seed/update ZPL template cho tem QR Code SN (TemplateKey = 'QrSnLabel') trong bảng
-- SM_Sakura_ZplTemplate. Placeholder: {sn} — QrSnService thay bằng Full SN hoặc Middle SN.
-- Run against svn_pentaho.

IF EXISTS (SELECT 1 FROM dbo.SM_Sakura_ZplTemplate WHERE TemplateKey = 'QrSnLabel')
BEGIN
    UPDATE dbo.SM_Sakura_ZplTemplate
    SET ZplContent = N'^XA
^PW236
^LL236
^LH0,0

^FO30,10
^BQN,2,7
^FDQA,{sn}^FS

^FO20,177
^A0N,20,18
^FB166,1,0,C
^FD{sn}^FS
^XZ',
        UpdatedAt = GETDATE(),
        UpdatedBy = N'claude-code'
    WHERE TemplateKey = 'QrSnLabel';
END
ELSE
BEGIN
    INSERT INTO dbo.SM_Sakura_ZplTemplate (TemplateKey, Name, ZplContent, IsActive, UpdatedAt, UpdatedBy)
    VALUES (
        N'QrSnLabel',
        N'QR Code SN Label',
        N'^XA
^PW236
^LL236
^LH0,0

^FO30,10
^BQN,2,7
^FDQA,{sn}^FS

^FO20,177
^A0N,20,18
^FB166,1,0,C
^FD{sn}^FS
^XZ',
        1,
        GETDATE(),
        N'claude-code'
    );
END
GO
