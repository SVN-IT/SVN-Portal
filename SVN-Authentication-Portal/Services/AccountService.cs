using Newtonsoft.Json;
using SVN_Authentication_Portal.Configurations;
using SVN_Authentication_Portal.Models;
using SVNShareLib.Response;

namespace SVN_Authentication_Portal.Services
{
    public class AccountService
    {
        private readonly AuthorizationApiClient _apiClient;
        private readonly AuthenticationAPIConfig _serviceConfig;
        private readonly AppConfig _appConfig;
        private readonly SVNSignInManager _signInManager;

        public AccountService(
            AuthorizationApiClient apiClient,
            AuthenticationAPIConfig serviceConfig,
            AppConfig appConfig,
            SVNSignInManager signInManager)
        {
            _apiClient = apiClient;
            _serviceConfig = serviceConfig;
            _appConfig = appConfig;
            _signInManager = signInManager;
        }

        public async Task<(bool Ok, string Message)> LoginAsync(LoginViewModel viewModel)
        {
            var companyId = viewModel.CompanyID > 0 ? viewModel.CompanyID : _appConfig.CompanyID;
            var model = new LoginModel
            {
                AppID = viewModel.AppID,
                CompanyID = companyId,
                KeepLogined = viewModel.KeepLogined,
                Password = viewModel.Pwd,
                UserName = viewModel.UserName,
                UserType = "UserID"
            };

            var response = await _apiClient.PostRawAsync(_serviceConfig.LoginURL, model);
            if (!response.OK || response.Content == null)
            {
                return (false, string.IsNullOrWhiteSpace(response.Message)
                    ? "Tên đăng nhập hoặc mật khẩu không đúng."
                    : response.Message);
            }

            var loginInfo = JsonConvert.DeserializeObject<LoginInfo>(response.Content.ToString() ?? string.Empty);
            if (loginInfo == null || string.IsNullOrWhiteSpace(loginInfo.JwtData?.AccessToken))
            {
                return (false, "Không nhận được token hợp lệ từ AuthorizationApiService.");
            }

            // Resolve CompanyAppID and App info for the selected AppID
            var appsRes = await _apiClient.GetApplicationsAsync();
            var app = appsRes.Data?.FirstOrDefault(a => a.ID == viewModel.AppID);

            var compAppsRes = await _apiClient.GetCompanyApplicationsAsync();
            var compApp = compAppsRes.Data?.FirstOrDefault(c => c.CompanyID == companyId && c.AppID == viewModel.AppID);

            var activeApp = new ActiveAppContext
            {
                AppID = viewModel.AppID,
                CompanyID = companyId,
                CompanyAppID = compApp?.ID ?? 0,
                AppNumber = app?.Number ?? $"APP-{viewModel.AppID}",
                AppName = app?.Name ?? $"App #{viewModel.AppID}"
            };

            var userInfo = new SVNUserInfo
            {
                LoginInfo = loginInfo,
                KeepLogined = viewModel.KeepLogined
            };

            await _signInManager.SignInAsync(userInfo, activeApp);
            return (true, string.Empty);
        }

        public async Task LogoutAsync()
        {
            var userIdStr = _signInManager.GetUserID();
            var loginIdStr = _signInManager.GetClaim("loginid");
            if (int.TryParse(userIdStr, out var userId))
            {
                Guid.TryParse(loginIdStr, out var loginId);
                await _apiClient.PostRawAsync(_serviceConfig.LogoutURL, new
                {
                    UserID = userId,
                    LoginID = loginId
                });
            }

            await _signInManager.SignOutAsync();
        }
    }
}
