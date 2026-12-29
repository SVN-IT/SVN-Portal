using Microsoft.AspNetCore.Mvc;
using PrintApp.Models;
using PrintApp.Services;

namespace PrintApp.Controllers;

// API cho khách hàng bên ngoài gọi vào — thay thế API cũ của họ tại
// www.otdmes.com.cn:60019/Interface/ExtApi/... . Path giữ NGUYÊN Y HỆT hệ thống cũ để khách hàng
// chỉ cần đổi domain/port, không cần sửa code phía họ. Cả 2 API cùng hỗ trợ phân trang thật qua
// Pagination (số trang)/RowsPerPage (số dòng/trang) theo tài liệu IT/khách hàng cung cấp — không
// truyền thì giữ hành vi mặc định cũ (xem SigmaProductDataService). Không dùng cookie auth
// (SakuraController) — xác thực bằng header X-API-KEY riêng, xem IsApiKeyValid().
public class ExtApiController : Controller
{
    private readonly SigmaProductDataService _sigma;
    private readonly IConfiguration _config;

    public ExtApiController(SigmaProductDataService sigma, IConfiguration config)
    {
        _sigma = sigma;
        _config = config;
    }

    private bool IsApiKeyValid()
    {
        var expected = _config["Sakura:ExtApi:ApiKey"];
        return !string.IsNullOrEmpty(expected)
            && Request.Headers.TryGetValue("X-API-KEY", out var got)
            && string.Equals(got, expected, StringComparison.Ordinal);
    }

    private static SigmaProductDataResponse ErrorResponse(int code, string desc) =>
        new() { Header = new SigmaProductDataHeader { Code = code, Desc = desc }, Body = null };

    [HttpPost("/Interface/ExtApi/SigmaProductDataBySakura")]
    public async Task<IActionResult> SigmaProductDataBySakura([FromBody] SigmaProductDataByDateRequest? req)
    {
        if (!IsApiKeyValid())
            return Unauthorized(ErrorResponse(401, "Invalid X-API-KEY"));
        if (req == null || req.StartDate == null || req.EndDate == null)
            return BadRequest(ErrorResponse(400, "Missing StartDate/EndDate"));

        // Không truyền Pagination/RowsPerPage -> mặc định trang 1, 1000 dòng/trang (giữ tương thích
        // các lần gọi cũ trước khi có 2 field này). Giới hạn RowsPerPage tối đa 5000 để tránh client
        // lỡ truyền số khổng lồ làm nặng server.
        int page = req.Pagination is > 0 ? req.Pagination.Value : 1;
        int rowsPerPage = req.RowsPerPage is > 0 ? Math.Min(req.RowsPerPage.Value, 5000) : 1000;

        var result = await _sigma.BuildByDateRangeAsync(req.StartDate.Value, req.EndDate.Value, page, rowsPerPage);
        return Ok(result);
    }

    [HttpPost("/Interface/ExtApi/SigmaProductDataBySakuraAsn")]
    public async Task<IActionResult> SigmaProductDataBySakuraAsn([FromBody] SigmaProductDataByAsnRequest? req)
    {
        if (!IsApiKeyValid())
            return Unauthorized(ErrorResponse(401, "Invalid X-API-KEY"));
        if (req == null || string.IsNullOrWhiteSpace(req.Asn))
            return BadRequest(ErrorResponse(400, "Missing ASN"));

        // Không truyền Pagination/RowsPerPage -> giữ hành vi cũ (trả hết, không giới hạn). Giới hạn
        // RowsPerPage tối đa 5000 nếu có truyền, tránh client lỡ truyền số khổng lồ làm nặng server.
        int? page = req.Pagination is > 0 ? req.Pagination : null;
        int? rowsPerPage = req.RowsPerPage is > 0 ? Math.Min(req.RowsPerPage.Value, 5000) : null;

        var result = await _sigma.BuildByAsnAsync(req.Asn.Trim(), page, rowsPerPage);
        return Ok(result);
    }
}
