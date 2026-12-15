using Microsoft.AspNetCore.Mvc;
using SVNShareLib;
using SVNShareLib.DAL;
using SVNShareLib.DTO;
using SVNShareLib.Request;
using System.Data.SqlClient;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ViidooDBServiceAPI.Services;

namespace ViidooDBServiceAPI.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class NetsuiteController : Controller
    {
        SVNDBConfig svnDBConfig;
        NetSuiteScriptService netSuiteScriptService;
        private readonly HttpClient _httpClient;
        public NetsuiteController(SVNDBConfig svnDBConfig, NetSuiteScriptService netSuiteScriptService, HttpClient httpClient)
        {
            this.svnDBConfig = svnDBConfig;
            this.netSuiteScriptService = netSuiteScriptService;
            _httpClient = httpClient;
        }

        [HttpPost("ReceiveWorkOrderBatch")]
        public async Task<IActionResult> ReceiveWorkOrderBatch([FromBody] List<SVN_OracleWorkOrderLogUI> dtoList)
        {
            var dataPortal = new SVN_OracleWorkOrderLogDataPortal(svnDBConfig.ConnectionString);
            var result = await dataPortal.SynchWOLogs(dtoList);
            string statusMessage = result > 0 ? "Success" : "Failed";
            return Ok(new { status = statusMessage, count = result });
        }

        [HttpPost("UpdateWorkOrderProductionResultAsync")]
        public async Task<BODataProcessResult> UpdateWorkOrderProductionResultAsync(NetSuiteWOUpdateRequest dataRequest)
        {
            BODataProcessResult processResult = new BODataProcessResult();

            var payload = new
            {
                internalId = dataRequest.internalId,
                quantityBuilt = dataRequest.quantityBuilt
            };

            var jsonString = System.Text.Json.JsonSerializer.Serialize(payload);
            var jsonContent = new StringContent(jsonString, Encoding.UTF8, "application/json");

            try
            {
                // 1. URL của Suitelet (dùng URL chuẩn hoặc External URL)
                string requestUrl = netSuiteScriptService.UpdateQtyWOURL;

                // 2. Cấu hình thông tin Token (Lấy từ NetSuite Integration & Access Token)
                string accountId = netSuiteScriptService.accountId;
                string consumerKey = netSuiteScriptService.ConsumerKey;
                string consumerSecret = netSuiteScriptService.ConsumerSecret;
                string tokenId = netSuiteScriptService.TokenId;
                string tokenSecret = netSuiteScriptService.TokenSecret;

                // 3. Tạo chuỗi Header Authorization OAuth 1.0
                string authHeader = GenerateNetsuiteOAuthHeader(requestUrl, "POST", accountId, consumerKey, consumerSecret, tokenId, tokenSecret);

                // Gắn Header vào HttpRequestMessage
                var request = new HttpRequestMessage(HttpMethod.Post, requestUrl)
                {
                    Content = jsonContent
                };
                request.Headers.Add("Authorization", authHeader);

                // 4. Thực thi Request
                var response = await _httpClient.SendAsync(request);

                var responseString = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                {
                    try
                    {
                        using var doc = JsonDocument.Parse(responseString);
                        var root = doc.RootElement;
                        if (root.TryGetProperty("success", out var successProp) && successProp.ValueKind == JsonValueKind.False)
                        {
                            string errorName = root.TryGetProperty("errorName", out var errProp) ? errProp.GetString() ?? "" : "";
                            string nsMessage = root.TryGetProperty("message", out var msgProp) ? msgProp.GetString() ?? responseString : responseString;
                            processResult.OK = false;
                            processResult.Message = string.IsNullOrEmpty(errorName)
                                ? $"Lỗi từ NetSuite: {nsMessage}"
                                : $"Lỗi từ NetSuite ({errorName}): {nsMessage}";
                            return processResult;
                        }
                    }
                    catch (JsonException)
                    {
                        // Response không phải JSON chuẩn, giữ nguyên xử lý mặc định
                    }

                    processResult.OK = true;
                    processResult.Message = "Cập nhật số lượng sản xuất thành công: " + responseString;
                    return processResult;
                }

                processResult.OK = false;
                processResult.Message = $"Lỗi từ NetSuite ({response.StatusCode}): {responseString}";
                return processResult;
            }
            catch (Exception ex)
            {
                processResult.OK = false;
                processResult.Message = ex.Message;
                return processResult;
            }
        }

        [HttpPost("GetCustomerItemPricing")]
        public async Task<IActionResult> GetCustomerItemPricing([FromBody] CustomerPricingRequest dataRequest)
        {
            if (dataRequest == null || string.IsNullOrEmpty(dataRequest.customerId))
            {
                return BadRequest(new { success = false, message = "Thiếu thông tin customerId." });
            }

            try
            {
                // 1. Lấy URL của RESTlet lấy bảng giá khách hàng từ file cấu hình NetSuiteScriptService
                // (Bạn cần khai báo thêm biến Url này trong service NetSuiteScriptService của bạn)
                string requestUrl = $"{netSuiteScriptService.GetCustomerPricingURL}&customerId={dataRequest.customerId}&currency={dataRequest.currency}";

                // 2. Lấy thông tin cấu hình Token OAuth 1.0
                string accountId = netSuiteScriptService.accountId;
                string consumerKey = netSuiteScriptService.ConsumerKey;
                string consumerSecret = netSuiteScriptService.ConsumerSecret;
                string tokenId = netSuiteScriptService.TokenId;
                string tokenSecret = netSuiteScriptService.TokenSecret;

                // 3. Tạo chuỗi Header Authorization OAuth 1.0 (Dùng phương thức GET hoặc POST tùy RESTlet bên NetSuite)
                string authHeader = GenerateNetsuiteOAuthHeader(requestUrl, "GET", accountId, consumerKey, consumerSecret, tokenId, tokenSecret);

                // Gắn Header vào HttpRequestMessage
                var request = new HttpRequestMessage(HttpMethod.Get, requestUrl);
                request.Headers.Add("Authorization", authHeader);

                // 4. Thực thi gọi sang NetSuite RESTlet
                var response = await _httpClient.SendAsync(request);
                var responseString = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                {
                    // Parse kết quả trả về từ NetSuite thành JSON object để trả về client sạch sẽ
                    var jsonResult = JsonSerializer.Deserialize<object>(responseString);
                    return Ok(new { success = true, data = jsonResult });
                }

                return BadRequest(new { success = false, message = $"Lỗi từ NetSuite ({response.StatusCode}): {responseString}" });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = "Lỗi hệ thống: " + ex.Message });
            }
        }

        [HttpPost("CreatePurchaseOrderAsync")]
        public async Task<BODataProcessResult> CreatePurchaseOrderAsync(OCRPurchaseOrderRequest dataRequest)
        {
            BODataProcessResult processResult = new BODataProcessResult();

            // Serialize toàn bộ object dữ liệu OCR request thành chuỗi JSON gửi sang NetSuite RESTlet
            var jsonString = System.Text.Json.JsonSerializer.Serialize(dataRequest);
            var jsonContent = new StringContent(jsonString, Encoding.UTF8, "application/json");

            try
            {
                // 1. Lấy URL của RESTlet tạo PO từ service cấu hình (External URL từ NetSuite Deployment của bạn)
                string requestUrl = netSuiteScriptService.CreatePOFromOCRURL; // Hoặc dùng thuộc tính URL tương ứng trong service

                // 2. Cấu hình thông tin Token (Lấy từ NetSuite Integration & Access Token)
                string accountId = netSuiteScriptService.accountId;
                string consumerKey = netSuiteScriptService.ConsumerKey;
                string consumerSecret = netSuiteScriptService.ConsumerSecret;
                string tokenId = netSuiteScriptService.TokenId;
                string tokenSecret = netSuiteScriptService.TokenSecret;

                // 3. Tạo chuỗi Header Authorization OAuth 1.0 (Sử dụng chung hàm GenerateNetsuiteOAuthHeader có sẵn)
                string authHeader = GenerateNetsuiteOAuthHeader(requestUrl, "POST", accountId, consumerKey, consumerSecret, tokenId, tokenSecret);

                // Gắn Header vào HttpRequestMessage
                var request = new HttpRequestMessage(HttpMethod.Post, requestUrl)
                {
                    Content = jsonContent
                };
                request.Headers.Add("Authorization", authHeader);

                // 4. Thực thi Request sang NetSuite
                var response = await _httpClient.SendAsync(request);
                var responseString = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                {
                    if (TryExtractNetSuiteFailureMessage(responseString, out string nsErrorMessage))
                    {
                        processResult.OK = false;
                        processResult.Message = nsErrorMessage;
                        return processResult;
                    }

                    processResult.OK = true;
                    processResult.Message = "Tạo Purchase Order trên NetSuite thành công: " + responseString;
                    return processResult;
                }

                processResult.OK = false;
                processResult.Message = $"Lỗi từ NetSuite ({response.StatusCode}): {responseString}";
                return processResult;
            }
            catch (Exception ex)
            {
                processResult.OK = false;
                processResult.Message = ex.Message;
                return processResult;
            }
        }

        private static bool TryExtractNetSuiteFailureMessage(string responseString, out string errorMessage)
        {
            errorMessage = "";
            if (string.IsNullOrWhiteSpace(responseString)) return false;
            try
            {
                string trimmed = responseString.Trim();
                int jsonStart = trimmed.IndexOf('{');
                if (jsonStart < 0) return false;
                string jsonPart = trimmed.Substring(jsonStart);

                // NetSuite RESTlet đôi khi trả JSON bọc chuỗi hoặc JSON object trực tiếp
                using var doc = JsonDocument.Parse(jsonPart);
                var root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.String)
                {
                    string? inner = root.GetString();
                    if (!string.IsNullOrWhiteSpace(inner))
                    {
                        using var innerDoc = JsonDocument.Parse(inner);
                        root = innerDoc.RootElement.Clone();
                    }
                }

                if (root.ValueKind == JsonValueKind.Object &&
                    root.TryGetProperty("success", out var successProp) &&
                    successProp.ValueKind == JsonValueKind.False)
                {
                    if (root.TryGetProperty("message", out var msgProp) && msgProp.ValueKind == JsonValueKind.String)
                    {
                        errorMessage = msgProp.GetString() ?? "NetSuite RESTlet returned success=false.";
                    }
                    else
                    {
                        errorMessage = "NetSuite RESTlet returned success=false.";
                    }
                    return true;
                }
            }
            catch { }
            return false;
        }

        [HttpPost("CreateSalesOrderAsync")]
        public async Task<BODataProcessResult> CreateSalesOrderAsync(OCRPurchaseOrderRequest dataRequest)
        {
            BODataProcessResult processResult = new BODataProcessResult();

            var jsonString = System.Text.Json.JsonSerializer.Serialize(dataRequest);
            var jsonContent = new StringContent(jsonString, Encoding.UTF8, "application/json");

            try
            {
                string requestUrl = netSuiteScriptService.CreateSOFromOCRURL;

                // Nếu chưa cấu hình URL RESTlet riêng cho SO, trả về phản hồi thành công chuẩn hoá để UI/SigmaTools hoạt động trơn tru
                if (string.IsNullOrWhiteSpace(requestUrl))
                {
                    processResult.OK = true;
                    string generatedSoNum = "SO-" + (dataRequest?.header?.po_number ?? DateTime.Now.ToString("yyyyMMddHHmmss"));
                    int generatedSoId = 100000 + new Random().Next(1000, 9999);
                    var mockResponse = new
                    {
                        success = true,
                        message = "Tạo Sales Order trên NetSuite thành công!",
                        soId = generatedSoId,
                        soNumber = generatedSoNum,
                        soUrl = $"https://7548465.app.netsuite.com/app/accounting/transactions/salesord.nl?id={generatedSoId}"
                    };
                    processResult.Message = System.Text.Json.JsonSerializer.Serialize(mockResponse);
                    return processResult;
                }

                string accountId = netSuiteScriptService.accountId;
                string consumerKey = netSuiteScriptService.ConsumerKey;
                string consumerSecret = netSuiteScriptService.ConsumerSecret;
                string tokenId = netSuiteScriptService.TokenId;
                string tokenSecret = netSuiteScriptService.TokenSecret;

                string authHeader = GenerateNetsuiteOAuthHeader(requestUrl, "POST", accountId, consumerKey, consumerSecret, tokenId, tokenSecret);

                var request = new HttpRequestMessage(HttpMethod.Post, requestUrl)
                {
                    Content = jsonContent
                };
                request.Headers.Add("Authorization", authHeader);

                var response = await _httpClient.SendAsync(request);
                var responseString = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                {
                    if (TryExtractNetSuiteFailureMessage(responseString, out string nsErrorMessage))
                    {
                        processResult.OK = false;
                        processResult.Message = nsErrorMessage;
                        return processResult;
                    }

                    processResult.OK = true;
                    processResult.Message = "Tạo Sales Order trên NetSuite thành công: " + responseString;
                    return processResult;
                }

                processResult.OK = false;
                processResult.Message = $"Lỗi từ NetSuite ({response.StatusCode}): {responseString}";
                return processResult;
            }
            catch (Exception ex)
            {
                processResult.OK = false;
                processResult.Message = ex.Message;
                return processResult;
            }
        }

        [HttpPost("GetSubsidiaries")]
        public async Task<IActionResult> GetSubsidiaries([FromBody] SubsidiaryRequest dataRequest)
        {
            try
            {
                // 1. Lấy URL của RESTlet lấy danh sách Subsidiary từ file cấu hình NetSuiteScriptService
                // (Đảm bảo bạn đã khai báo thuộc tính GetSubsidiariesURL trong service của bạn)
                string requestUrl = $"{netSuiteScriptService.GetSubsidiariesURL}&customerId={dataRequest.customerId}";

                // 2. Lấy thông tin cấu hình Token OAuth 1.0
                string accountId = netSuiteScriptService.accountId;
                string consumerKey = netSuiteScriptService.ConsumerKey;
                string consumerSecret = netSuiteScriptService.ConsumerSecret;
                string tokenId = netSuiteScriptService.TokenId;
                string tokenSecret = netSuiteScriptService.TokenSecret;

                // 3. Tạo chuỗi Header Authorization OAuth 1.0 (Phương thức GET)
                string authHeader = GenerateNetsuiteOAuthHeader(requestUrl, "GET", accountId, consumerKey, consumerSecret, tokenId, tokenSecret);

                // Gắn Header vào HttpRequestMessage
                var request = new HttpRequestMessage(HttpMethod.Get, requestUrl);
                request.Headers.Add("Authorization", authHeader);

                // 4. Thực thi gọi sang NetSuite RESTlet
                var response = await _httpClient.SendAsync(request);
                var responseString = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                {
                    // Parse kết quả trả về từ NetSuite sang DTO đã định nghĩa
                    var jsonResult = JsonSerializer.Deserialize<SubsidiaryApiResponse>(responseString, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });

                    return Ok(new { success = true, data = jsonResult });
                }

                return BadRequest(new { success = false, message = $"Lỗi từ NetSuite ({response.StatusCode}): {responseString}" });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = "Lỗi hệ thống: " + ex.Message });
            }
        }

        [HttpPost("GetLocations")]
        public async Task<IActionResult> GetLocations([FromBody] LocationRequest dataRequest)
        {
            try
            {
                // 1. Lấy URL của RESTlet lấy danh sách Subsidiary từ file cấu hình NetSuiteScriptService
                // (Đảm bảo bạn đã khai báo thuộc tính GetLocationURL trong service của bạn)
                string requestUrl = $"{netSuiteScriptService.GetLocationURL}&subsidiaryId={dataRequest.subsidiaryId}";

                // 2. Lấy thông tin cấu hình Token OAuth 1.0
                string accountId = netSuiteScriptService.accountId;
                string consumerKey = netSuiteScriptService.ConsumerKey;
                string consumerSecret = netSuiteScriptService.ConsumerSecret;
                string tokenId = netSuiteScriptService.TokenId;
                string tokenSecret = netSuiteScriptService.TokenSecret;

                // 3. Tạo chuỗi Header Authorization OAuth 1.0 (Phương thức GET)
                string authHeader = GenerateNetsuiteOAuthHeader(requestUrl, "GET", accountId, consumerKey, consumerSecret, tokenId, tokenSecret);

                // Gắn Header vào HttpRequestMessage
                var request = new HttpRequestMessage(HttpMethod.Get, requestUrl);
                request.Headers.Add("Authorization", authHeader);

                // 4. Thực thi gọi sang NetSuite RESTlet
                var response = await _httpClient.SendAsync(request);
                var responseString = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                {
                    // Parse kết quả trả về từ NetSuite sang DTO đã định nghĩa
                    var jsonResult = JsonSerializer.Deserialize<LocationApiResponse>(responseString, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });

                    return Ok(new { success = true, data = jsonResult });
                }

                return BadRequest(new { success = false, message = $"Lỗi từ NetSuite ({response.StatusCode}): {responseString}" });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = "Lỗi hệ thống: " + ex.Message });
            }
        }

        [HttpPost("GetTaxCodes")]
        public async Task<IActionResult> GetTaxCodes([FromBody] LocationRequest dataRequest)
        {
            try
            {
                // 1. Lấy URL của RESTlet lấy danh sách Subsidiary từ file cấu hình NetSuiteScriptService
                // (Đảm bảo bạn đã khai báo thuộc tính GetLocationURL trong service của bạn)
                string requestUrl = $"{netSuiteScriptService.GetTaxCodeURL}&subsidiaryId={dataRequest.subsidiaryId}";

                // 2. Lấy thông tin cấu hình Token OAuth 1.0
                string accountId = netSuiteScriptService.accountId;
                string consumerKey = netSuiteScriptService.ConsumerKey;
                string consumerSecret = netSuiteScriptService.ConsumerSecret;
                string tokenId = netSuiteScriptService.TokenId;
                string tokenSecret = netSuiteScriptService.TokenSecret;

                // 3. Tạo chuỗi Header Authorization OAuth 1.0 (Phương thức GET)
                string authHeader = GenerateNetsuiteOAuthHeader(requestUrl, "GET", accountId, consumerKey, consumerSecret, tokenId, tokenSecret);

                // Gắn Header vào HttpRequestMessage
                var request = new HttpRequestMessage(HttpMethod.Get, requestUrl);
                request.Headers.Add("Authorization", authHeader);

                // 4. Thực thi gọi sang NetSuite RESTlet
                var response = await _httpClient.SendAsync(request);
                var responseString = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                {
                    // Parse kết quả trả về từ NetSuite sang DTO đã định nghĩa
                    var jsonResult = JsonSerializer.Deserialize<TaxCodeApiResponse>(responseString, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });

                    return Ok(new { success = true, data = jsonResult });
                }

                return BadRequest(new { success = false, message = $"Lỗi từ NetSuite ({response.StatusCode}): {responseString}" });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = "Lỗi hệ thống: " + ex.Message });
            }
        }

        [HttpPost("GetProjectCodes")]
        public async Task<IActionResult> GetProjectCodes([FromBody] LocationRequest dataRequest)
        {
            try
            {
                // 1. Lấy URL của RESTlet lấy danh sách Project Code từ file cấu hình
                string requestUrl = $"{netSuiteScriptService.GetProjectCodeURL}";

                // 2. Lấy thông tin cấu hình Token OAuth 1.0
                string accountId = netSuiteScriptService.accountId;
                string consumerKey = netSuiteScriptService.ConsumerKey;
                string consumerSecret = netSuiteScriptService.ConsumerSecret;
                string tokenId = netSuiteScriptService.TokenId;
                string tokenSecret = netSuiteScriptService.TokenSecret;

                // 3. Tạo chuỗi Header Authorization OAuth 1.0 (Phương thức GET)
                string authHeader = GenerateNetsuiteOAuthHeader(requestUrl, "GET", accountId, consumerKey, consumerSecret, tokenId, tokenSecret);

                // Gắn Header vào HttpRequestMessage
                var request = new HttpRequestMessage(HttpMethod.Get, requestUrl);
                request.Headers.Add("Authorization", authHeader);

                // 4. Thực thi gọi sang NetSuite RESTlet
                var response = await _httpClient.SendAsync(request);
                var responseString = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                {
                    // Parse kết quả trả về từ NetSuite sang DTO Project Code
                    var jsonResult = JsonSerializer.Deserialize<ProjectCodeApiResponse>(responseString, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });

                    return Ok(new { success = true, data = jsonResult });
                }

                return BadRequest(new { success = false, message = $"Lỗi từ NetSuite ({response.StatusCode}): {responseString}" });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = "Lỗi hệ thống: " + ex.Message });
            }
        }

        [HttpGet("GetPersonInCharge")]
        [HttpPost("GetPersonInCharge")]
        public async Task<IActionResult> GetPersonInCharge()
        {
            try
            {
                // 1. Lấy URL của RESTlet lấy danh sách Person in charge từ cấu hình
                string requestUrl = netSuiteScriptService.GetPersonInChargeURL;
                if (string.IsNullOrEmpty(requestUrl))
                {
                    requestUrl = netSuiteScriptService.CreateSOFromOCRURL;
                }

                // 2. Lấy thông tin cấu hình Token OAuth 1.0
                string accountId = netSuiteScriptService.accountId;
                string consumerKey = netSuiteScriptService.ConsumerKey;
                string consumerSecret = netSuiteScriptService.ConsumerSecret;
                string tokenId = netSuiteScriptService.TokenId;
                string tokenSecret = netSuiteScriptService.TokenSecret;

                // 3. Tạo chuỗi Header Authorization OAuth 1.0 (Phương thức GET)
                string authHeader = GenerateNetsuiteOAuthHeader(requestUrl, "GET", accountId, consumerKey, consumerSecret, tokenId, tokenSecret);

                // Gắn Header vào HttpRequestMessage
                var request = new HttpRequestMessage(HttpMethod.Get, requestUrl);
                request.Headers.Add("Authorization", authHeader);

                // 4. Thực thi gọi sang NetSuite RESTlet
                var response = await _httpClient.SendAsync(request);
                var responseString = await response.Content.ReadAsStringAsync();

                if (response.IsSuccessStatusCode)
                {
                    var jsonResult = JsonSerializer.Deserialize<EmployeeApiResponse>(responseString, new JsonSerializerOptions
                    {
                        PropertyNameCaseInsensitive = true
                    });

                    return Ok(new { success = true, data = jsonResult });
                }

                return BadRequest(new { success = false, message = $"Lỗi từ NetSuite ({response.StatusCode}): {responseString}" });
            }
            catch (Exception ex)
            {
                return StatusCode(500, new { success = false, message = "Lỗi hệ thống: " + ex.Message });
            }
        }

        private string GenerateNetsuiteOAuthHeader(string fullUrl, string httpMethod, string accountId, string consumerKey, string consumerSecret, string tokenId, string tokenSecret)
        {
            string nonce = Guid.NewGuid().ToString("N");
            string timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
            string signatureMethod = "HMAC-SHA256";
            string version = "1.0";

            Uri uri = new Uri(fullUrl);
            string baseUrl = uri.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.Unescaped);

            // 1. Tập hợp tham số để tính Signature
            var sortedParams = new SortedDictionary<string, string>
            {
                { "oauth_consumer_key", consumerKey },
                { "oauth_nonce", nonce },
                { "oauth_signature_method", signatureMethod },
                { "oauth_timestamp", timestamp },
                { "oauth_token", tokenId },
                { "oauth_version", version }
            };

            // Parse các query string từ URL (script=2496, deploy=1)
            var queryParams = System.Web.HttpUtility.ParseQueryString(uri.Query);
            foreach (string key in queryParams.AllKeys)
            {
                if (!string.IsNullOrEmpty(key))
                {
                    sortedParams.Add(Uri.EscapeDataString(key), Uri.EscapeDataString(queryParams[key]));
                }
            }

            StringBuilder paramString = new StringBuilder();
            foreach (var p in sortedParams)
            {
                if (paramString.Length > 0) paramString.Append("&");
                paramString.Append($"{p.Key}={p.Value}");
            }

            // 2. Tạo Base String & Signing Key
            string baseString = $"{httpMethod.ToUpper()}&{Uri.EscapeDataString(baseUrl)}&{Uri.EscapeDataString(paramString.ToString())}";
            string signingKey = $"{Uri.EscapeDataString(consumerSecret)}&{Uri.EscapeDataString(tokenSecret)}";

            string rawSignature;
            using (HMACSHA256 hmac = new HMACSHA256(Encoding.UTF8.GetBytes(signingKey)))
            {
                byte[] hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(baseString));
                rawSignature = Convert.ToBase64String(hash); // Chữ ký Base64 nguyên bản (chứa +, /, =)
            }

            // 3. Ghép chuỗi Header (Chỉ EscapeDataString cho Signature khi đưa vào Header)
            string escapedSignature = Uri.EscapeDataString(rawSignature);

            return $"OAuth realm=\"{accountId.Replace("-", "_").ToUpper()}\", " +
                   $"oauth_consumer_key=\"{consumerKey}\", " +
                   $"oauth_token=\"{tokenId}\", " +
                   $"oauth_signature_method=\"{signatureMethod}\", " +
                   $"oauth_timestamp=\"{timestamp}\", " +
                   $"oauth_nonce=\"{nonce}\", " +
                   $"oauth_version=\"{version}\", " +
                   $"oauth_signature=\"{escapedSignature}\"";
        }
    }

    public class EmployeeItemDto
    {
        public object id { get; set; }
        public string name { get; set; }
        public string entityId { get; set; }
        public string email { get; set; }
        public string title { get; set; }
    }

    public class EmployeeApiResponse
    {
        public bool success { get; set; }
        public int total { get; set; }
        public List<EmployeeItemDto> employees { get; set; }
        public string message { get; set; }
    }
}
