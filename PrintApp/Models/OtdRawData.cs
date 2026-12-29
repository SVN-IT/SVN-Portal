using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace PrintApp.Models;

// Bảng CHUNG với hệ thống cũ của khách hàng (đang chứa data đồng bộ từ hệ thống CŨ, xem
// OtdRawDataAppendService cho phần Sakura tự ghi thêm vào) — Id/SyncDate/PageNumber/
// RawJsonContent/SyncTargetDate đã tồn tại sẵn, không migrate từ đây.
//   SyncTargetDate: ngày dữ liệu thuộc về (UNIT_SN trong RawJsonContent có PACKAGE_DATE = đúng
//                   ngày này).
//   PageNumber:     1 ngày có thể nhiều trang nếu vượt 1000 dòng — trang sau PageNumber+1.
//   RawJsonContent: nguyên văn JSON response format {header,body:{TotalPageCount,TotalRowCount,
//                   Data:[...],HANDLE_TIME,SERVER_TIME}} của ĐÚNG trang đó.
[Table("OTD_RawData")]
public class OtdRawData
{
    [Key]
    public int Id { get; set; }

    public DateTime SyncDate { get; set; }

    public int PageNumber { get; set; }

    public string RawJsonContent { get; set; } = "";

    public DateTime SyncTargetDate { get; set; }
}
