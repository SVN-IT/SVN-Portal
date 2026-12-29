using System.Text.Json.Serialization;

namespace PrintApp.Models;

// DTO cho 2 API khách hàng bên ngoài gọi vào (thay thế API cũ của họ tại
// www.otdmes.com.cn:60019/Interface/ExtApi/...) — tên field JSON PHẢI giữ nguyên y hệt hệ thống
// cũ (kể cả casing không nhất quán: CLIENT_TIME viết hoa, StartDate/EndDate PascalCase) để khách
// hàng không cần sửa gì phía client khi trỏ sang server mới.
public class SigmaProductDataByDateRequest
{
    [JsonPropertyName("CLIENT_TIME")]
    public string? ClientTime { get; set; }

    [JsonPropertyName("StartDate")]
    [JsonConverter(typeof(FlexibleDateTimeConverter))]
    public DateTime? StartDate { get; set; }

    [JsonPropertyName("EndDate")]
    [JsonConverter(typeof(FlexibleDateTimeConverter))]
    public DateTime? EndDate { get; set; }

    // Phân trang THẬT (theo tài liệu IT/khách hàng cung cấp) — Pagination = số trang (1-based),
    // RowsPerPage = số dòng/trang do CLIENT tự chọn (không cố định 1000 như suy đoán ban đầu nữa).
    // Không truyền -> mặc định trang 1, 1000 dòng/trang (giữ tương thích các lần gọi cũ trước khi
    // có field này).
    [JsonPropertyName("Pagination")]
    public int? Pagination { get; set; }

    [JsonPropertyName("RowsPerPage")]
    public int? RowsPerPage { get; set; }
}

public class SigmaProductDataByAsnRequest
{
    [JsonPropertyName("CLIENT_TIME")]
    public string? ClientTime { get; set; }

    [JsonPropertyName("ASN")]
    public string? Asn { get; set; }

    // IT/khách hàng yêu cầu giữ nguyên 2 field này trong body cho đúng contract — nhận vào nhưng
    // KHÔNG dùng (đã test thực tế: hệ thống cũ cũng bỏ qua, truyền giá trị gì cũng ra kết quả giống
    // nhau). Field phân trang THẬT là Pagination/RowsPerPage bên dưới.
    [JsonPropertyName("TotalPageCount")]
    public int? TotalPageCount { get; set; }

    [JsonPropertyName("TotalRowCount")]
    public int? TotalRowCount { get; set; }

    // Không truyền -> giữ hành vi cũ (trả HẾT, không giới hạn) để không phá các lần gọi trước khi
    // có field này. Có truyền -> phân trang thật giống API SigmaProductDataBySakura.
    [JsonPropertyName("Pagination")]
    public int? Pagination { get; set; }

    [JsonPropertyName("RowsPerPage")]
    public int? RowsPerPage { get; set; }
}

public class SigmaProductDataItem
{
    [JsonPropertyName("UNIT_SN")]
    public string UNIT_SN { get; set; } = "";

    [JsonPropertyName("SKU")]
    public string SKU { get; set; } = "";

    [JsonPropertyName("PACKAGE_DATE")]
    public string PACKAGE_DATE { get; set; } = "";

    [JsonPropertyName("PALLET_NO")]
    public string PALLET_NO { get; set; } = "";

    [JsonPropertyName("CARTON_NO")]
    public string CARTON_NO { get; set; } = "";

    [JsonPropertyName("ASN")]
    public string ASN { get; set; } = "";

    [JsonPropertyName("DELIVERY_REFERENCE")]
    public string DELIVERY_REFERENCE { get; set; } = "";

    [JsonPropertyName("RM_PO")]
    public string RM_PO { get; set; } = "";

    [JsonPropertyName("SHIPPING_DATE")]
    public string SHIPPING_DATE { get; set; } = "";

    [JsonPropertyName("SLEEVE_SKU_LABEL_SCAN")]
    public string SLEEVE_SKU_LABEL_SCAN { get; set; } = "";

    [JsonPropertyName("MAGNET_MIDDLE_PANEL_1")]
    public string MAGNET_MIDDLE_PANEL_1 { get; set; } = "";

    [JsonPropertyName("MAGNET_MIDDLE_PANEL_2")]
    public string MAGNET_MIDDLE_PANEL_2 { get; set; } = "";

    [JsonPropertyName("PRODUCTION_DATE")]
    public string PRODUCTION_DATE { get; set; } = "";
}

public class SigmaProductDataBody
{
    [JsonPropertyName("TotalPageCount")]
    public int TotalPageCount { get; set; }

    [JsonPropertyName("TotalRowCount")]
    public int TotalRowCount { get; set; }

    [JsonPropertyName("Data")]
    public List<SigmaProductDataItem> Data { get; set; } = new();

    [JsonPropertyName("HANDLE_TIME")]
    public string? HANDLE_TIME { get; set; }

    [JsonPropertyName("SERVER_TIME")]
    public string SERVER_TIME { get; set; } = "";
}

public class SigmaProductDataHeader
{
    [JsonPropertyName("code")]
    public int Code { get; set; }

    [JsonPropertyName("desc")]
    public string Desc { get; set; } = "";
}

public class SigmaProductDataResponse
{
    [JsonPropertyName("header")]
    public SigmaProductDataHeader Header { get; set; } = new();

    [JsonPropertyName("body")]
    public SigmaProductDataBody? Body { get; set; }
}
