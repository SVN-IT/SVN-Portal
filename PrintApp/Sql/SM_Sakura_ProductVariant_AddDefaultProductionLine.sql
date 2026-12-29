-- Thêm cột DefaultProductionLine vào SM_Sakura_ProductVariant — Production Line mặc định của
-- từng màu (VD Shibo Leather luôn dùng line "1", các màu còn lại dùng "0").
-- Frontend (QrSn.cshtml) đọc qua /api/sakura/config/variants, không cần hardcode trong JS.
-- Run against svn_pentaho, SAU SM_Sakura_ProductVariant_CreateTable.sql.

XProduction Linet
