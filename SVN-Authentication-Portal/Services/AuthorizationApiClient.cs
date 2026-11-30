using Newtonsoft.Json;
using SVN_Authentication_Portal.Configurations;
using SVN_Authentication_Portal.Models;
using SVN_Authentication_Portal.Utilities;
using SVNShareLib;
using SVNShareLib.Response;
using System.Net.Http.Headers;
using System.Text;

namespace SVN_Authentication_Portal.Services
{
    public class AuthorizationApiClient
    {
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly AuthenticationAPIConfig _config;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public AuthorizationApiClient(
            IHttpClientFactory httpClientFactory,
            AuthenticationAPIConfig config,
            IHttpContextAccessor httpContextAccessor)
        {
            _httpClientFactory = httpClientFactory;
            _config = config;
            _httpContextAccessor = httpContextAccessor;
        }

        private HttpClient CreateClient()
        {
            var client = _httpClientFactory.CreateClient("AuthorizationApi");
            var jwtData = _httpContextAccessor.HttpContext?.Session.GetObject<JwtData>("JwtData");
            if (jwtData != null && !string.IsNullOrWhiteSpace(jwtData.AccessToken))
            {
                client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", jwtData.AccessToken);
            }
            return client;
        }

        public async Task<BODataProcessResult> PostRawAsync(string relativeUrl, object? payload = null)
        {
            try
            {
                using var client = CreateClient();
                var json = payload == null ? "{}" : JsonConvert.SerializeObject(payload);
                using var content = new StringContent(json, Encoding.UTF8, "application/json");
                using var response = await client.PostAsync(relativeUrl, content);
                var body = await response.Content.ReadAsStringAsync();

                if (string.IsNullOrWhiteSpace(body))
                {
                    return new BODataProcessResult
                    {
                        OK = response.IsSuccessStatusCode,
                        Message = response.IsSuccessStatusCode ? string.Empty : $"HTTP {(int)response.StatusCode} {response.ReasonPhrase}"
                    };
                }

                var result = JsonConvert.DeserializeObject<BODataProcessResult>(body);
                if (result == null)
                {
                    return new BODataProcessResult
                    {
                        OK = false,
                        Message = $"Không thể đọc phản hồi từ API ({(int)response.StatusCode})"
                    };
                }
                return result;
            }
            catch (Exception ex)
            {
                return new BODataProcessResult
                {
                    OK = false,
                    Message = $"Lỗi kết nối API: {ex.Message}"
                };
            }
        }

        public async Task<ApiResult<T>> PostAsync<T>(string relativeUrl, object? payload = null)
        {
            var raw = await PostRawAsync(relativeUrl, payload);
            var res = new ApiResult<T>
            {
                OK = raw.OK,
                Message = raw.Message,
                TotalCount = raw.ErrorNumber
            };

            if (raw.Content != null)
            {
                try
                {
                    res.Data = JsonConvert.DeserializeObject<T>(raw.Content.ToString() ?? string.Empty);
                }
                catch (Exception ex)
                {
                    res.OK = false;
                    res.Message = $"Lỗi parse dữ liệu: {ex.Message}";
                }
            }

            return res;
        }

        // Companies
        public Task<ApiResult<List<CompanyDto>>> GetCompaniesAsync() =>
            PostAsync<List<CompanyDto>>(_config.GetCompaniesURL);

        // Applications
        public Task<ApiResult<List<ApplicationDto>>> GetApplicationsAsync() =>
            PostAsync<List<ApplicationDto>>(_config.GetApplicationsURL);

        public Task<BODataProcessResult> CreateApplicationAsync(ApplicationDto dto) =>
            PostRawAsync(_config.CreateApplicationURL, dto);

        public Task<BODataProcessResult> UpdateApplicationAsync(ApplicationDto dto) =>
            PostRawAsync(_config.UpdateApplicationURL, dto);

        public Task<BODataProcessResult> DeleteApplicationAsync(ApplicationDto dto) =>
            PostRawAsync(_config.DeleteApplicationURL, dto);

        // CompanyApplications
        public Task<ApiResult<List<CompanyApplicationDto>>> GetCompanyApplicationsAsync() =>
            PostAsync<List<CompanyApplicationDto>>(_config.GetCompanyApplicationsURL);

        public Task<BODataProcessResult> CreateCompanyApplicationAsync(CompanyApplicationDto dto) =>
            PostRawAsync(_config.CreateCompanyApplicationURL, dto);

        public Task<BODataProcessResult> UpdateCompanyApplicationAsync(CompanyApplicationDto dto) =>
            PostRawAsync(_config.UpdateCompanyApplicationURL, dto);

        public Task<BODataProcessResult> DeleteCompanyApplicationAsync(CompanyApplicationDto dto) =>
            PostRawAsync(_config.DeleteCompanyApplicationURL, dto);

        // AppObjects
        public Task<ApiResult<List<AppObjectDto>>> GetAppObjectsAsync(int companyAppId) =>
            PostAsync<List<AppObjectDto>>(_config.GetAppObjectsURL, new RequestModelDto { ID = companyAppId });

        public Task<ApiResult<AppObjectDto>> GetAppObjectByIdAsync(int id) =>
            PostAsync<AppObjectDto>(_config.GetAppObjectByIDURL, new RequestModelDto { ID = id });

        public Task<BODataProcessResult> CreateAppObjectAsync(AppObjectDto dto) =>
            PostRawAsync(_config.CreateAppObjectURL, dto);

        public Task<BODataProcessResult> UpdateAppObjectAsync(AppObjectDto dto) =>
            PostRawAsync(_config.UpdateAppObjectURL, dto);

        public Task<BODataProcessResult> DeleteAppObjectAsync(AppObjectDto dto) =>
            PostRawAsync(_config.DeleteAppObjectURL, dto);

        // AppRoles
        public Task<ApiResult<List<AppRoleDto>>> GetAppRolesAsync(int companyAppId, int pageIndex = 0, int pageSize = 0, string? searchText = null) =>
            PostAsync<List<AppRoleDto>>(_config.GetAppRolesURL, new PagedRequestDto
            {
                CompanyAppID = companyAppId,
                PageIndex = pageIndex,
                PageSize = pageSize,
                SearchText = searchText
            });

        public Task<ApiResult<AppRoleDto>> GetAppRoleByNumberAsync(int companyAppId, string number) =>
            PostAsync<AppRoleDto>(_config.GetAppRoleURL, new RequestModelDto { ID = companyAppId, Number = number });

        public Task<BODataProcessResult> CreateAppRoleAsync(AppRoleDto dto) =>
            PostRawAsync(_config.CreateAppRoleURL, dto);

        public Task<BODataProcessResult> UpdateAppRoleAsync(AppRoleDto dto) =>
            PostRawAsync(_config.UpdateAppRoleURL, dto);

        public Task<BODataProcessResult> DeleteAppRoleAsync(AppRoleDto dto) =>
            PostRawAsync(_config.DeleteAppRoleURL, dto);

        // RoleRights
        public Task<ApiResult<List<RoleRightDto>>> GetRoleRightsAsync() =>
            PostAsync<List<RoleRightDto>>(_config.GetRoleRightsURL);

        public Task<BODataProcessResult> CreateRoleRightAsync(RoleRightDto dto) =>
            PostRawAsync(_config.CreateRoleRightURL, dto);

        public Task<BODataProcessResult> UpdateRoleRightAsync(RoleRightDto dto) =>
            PostRawAsync(_config.UpdateRoleRightURL, dto);

        public Task<BODataProcessResult> DeleteRoleRightAsync(RoleRightDto dto) =>
            PostRawAsync(_config.DeleteRoleRightURL, dto);

        // AppUsers
        public Task<ApiResult<List<AppUserDto>>> GetAppUsersAsync(int companyAppId, int pageIndex = 0, int pageSize = 0, string? searchText = null) =>
            PostAsync<List<AppUserDto>>(_config.GetAppUsersURL, new PagedRequestDto
            {
                CompanyAppID = companyAppId,
                PageIndex = pageIndex,
                PageSize = pageSize,
                SearchText = searchText
            });

        public Task<ApiResult<AppUserDto>> GetAppUserByIdAsync(int id) =>
            PostAsync<AppUserDto>(_config.GetAppUserByIDURL, new RequestModelDto { ID = id });

        public Task<BODataProcessResult> CreateAppUserAsync(AppUserDto dto) =>
            PostRawAsync(_config.CreateAppUserURL, dto);

        public Task<BODataProcessResult> UpdateAppUserAsync(AppUserDto dto) =>
            PostRawAsync(_config.UpdateAppUserURL, dto);

        public Task<BODataProcessResult> MarkDeleteAppUserAsync(AppUserDto dto) =>
            PostRawAsync(_config.MarkDeleteAppUserURL, dto);

        public Task<BODataProcessResult> AdminChangePassAsync(ChangePwdRequestDto dto) =>
            PostRawAsync(_config.AdminChangePassURL, dto);
    }
}
