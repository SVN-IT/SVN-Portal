using System.Diagnostics;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Sigma_Dashboard.Models;
using Sigma_Dashboard.Services;
using Sigma_Dashboard.Services.Configurations;
using Sigma_Dashboard.Services.Helpers;

namespace Sigma_Dashboard.Controllers;

[AllowAnonymous]
public class HomeController : Controller
{
    AppConfig appConfig;
    HomeControllerHelper homeControllerHelper;
    AppSettingServices appSettingServices;
    public HomeController(HomeControllerHelper homeControllerHelper, AppConfig appConfig, AppSettingServices appSettingServices)
    {
        this.homeControllerHelper = homeControllerHelper;
        this.appConfig = appConfig;
        this.appSettingServices = appSettingServices;
    }

    public async Task<IActionResult> Index(DateTime date, string shift = "Day", string companyCode = "SVN", bool isManualLoad = false, int pageSize = 9)
    {
        PageDashboardViewModel pageDashboardViewModel = new PageDashboardViewModel();
        DashboardViewModel dashboardData = new DashboardViewModel();
        try
        {
            if (string.IsNullOrWhiteSpace(companyCode))
            {
                companyCode = !string.IsNullOrWhiteSpace(appConfig.DefaultCompany) ? appConfig.DefaultCompany : "SVN";
            }
            string storedProceduce = "SVN_Pro_CalTarget_Viindoo";
            string strdate = "20241220";
            string tableName = "SVN_Production_result_Viindoo";
            if (date == DateTime.MinValue)
            {
                date = DateTime.Now;
            }

            if (!isManualLoad)
            {
                if (date.Hour >= 20 || date.Hour < 8)
                {
                    shift = "Night";
                    if (date.Hour < 8)
                    {
                        date = date.AddDays(-1);
                    }
                }
                else
                {
                    shift = "Day";
                }
            }

            ViewBag.date = date;
            ViewBag.shift = shift;
            ViewBag.ControllerName = "Home";
            ViewBag.IndexPage = "Index";
            ViewBag.TitleName = $"Main Dashboard - {date.ToString("dd/MM/yyyy")}";
            ViewBag.PageSize = pageSize;
            ViewBag.AccessMode = "Dashboard";
            strdate = date.ToString("yyyyMMdd");

            int hours = 7;
            ViewBag.CompanyCode = companyCode;
            TempData.Remove("Hours");
            TempData["Hours"] = hours.ToString();
            TempData.Keep("Hours");

            dashboardData = await homeControllerHelper.SummaryData(strdate, storedProceduce, tableName, 3, shift, companyCode, hours);
            if (dashboardData != null) 
            {
                if (pageSize == 0)
                {
                    pageSize = dashboardData.BarChartData.Count;
                }
                for (int i = 0; i < dashboardData.BarChartData.Count; i += pageSize)
                {
                    var slide = new DashboardViewModel();
                    slide.Sections = dashboardData.Sections;
                    slide.BarChartData = dashboardData.BarChartData.Skip(i).Take(pageSize).ToList();

                    pageDashboardViewModel.DashboardData.Add(slide);
                }
            }

        }
        catch 
        {
            pageDashboardViewModel = new PageDashboardViewModel();
        }
        return View(pageDashboardViewModel);
    }

    public async Task<IActionResult> ChartPageByOperation(string masterOperation, DateTime date, string shift = "Day", string companyCode = "SVN", bool isManualLoad = false, int pageSize = 9)
    {
        PageDashboardViewModel pageDashboardViewModel = new PageDashboardViewModel();
        DashboardViewModel dashboardData = new DashboardViewModel();
        try
        {
            if (string.IsNullOrWhiteSpace(companyCode))
            {
                companyCode = !string.IsNullOrWhiteSpace(appConfig.DefaultCompany) ? appConfig.DefaultCompany : "SVN";
            }
            if (string.IsNullOrWhiteSpace(masterOperation))
            {
                masterOperation = "All";
            }
            string storedProceduce = "SVN_Pro_CalTarget_Viindoo";
            string strdate = "20241220";
            string tableName = "SVN_Production_result_Viindoo";
            if (date == DateTime.MinValue)
            {
                date = DateTime.Now;
            }
            if (!isManualLoad)
            {
                if (date.Hour >= 20 || date.Hour < 8)
                {
                    shift = "Night";
                    if (date.Hour < 8)
                    {
                        date = date.AddDays(-1);
                    }
                }
                else
                {
                    shift = "Day";
                }
            }
            string displayMasterOper = await homeControllerHelper.MapProjectDisplayNameAsync(masterOperation);
            ViewBag.date = date;
            ViewBag.shift = shift;
            ViewBag.ControllerName = "Home";
            ViewBag.IndexPage = "ChartPageByOperation";
            ViewBag.TitleName = $"Dashboard - {displayMasterOper} - {date.ToString("dd/MM/yyyy")}";
            ViewBag.PageSize = pageSize;
            ViewBag.AccessMode = "Dashboard";
            strdate = date.ToString("yyyyMMdd");
            int hours = 7;
            ViewBag.CompanyCode = companyCode;
            ViewBag.SelectedMasterOperation = displayMasterOper;
            TempData.Remove("Hours");
            TempData["Hours"] = hours.ToString();
            TempData.Keep("Hours");
            dashboardData = await homeControllerHelper.SummaryData(strdate, storedProceduce, tableName, 3, shift, companyCode, hours, masterOperation);
            if (dashboardData != null)
            {
                if(pageSize == 0)
                {
                    pageSize = dashboardData.BarChartData.Count;
                }
                for (int i = 0; i < dashboardData.BarChartData.Count; i += pageSize)
                {
                    var slide = new DashboardViewModel();
                    slide.Sections = dashboardData.Sections;
                    slide.BarChartData = dashboardData.BarChartData.Skip(i).Take(pageSize).ToList();

                    pageDashboardViewModel.DashboardData.Add(slide);
                }
            }
        }
        catch
        {
            pageDashboardViewModel = new PageDashboardViewModel();
        }
        return View(pageDashboardViewModel);
    }

    [HttpGet]
    public async Task<IActionResult> GetFullDashboardData(DateTime? date, string shift = "Day", string companyCode = "SVN", bool isManualLoad = true, string masterOperation = "All")
    {
        // 1. Xử lý logic mặc định giống hệt trong ảnh
        DateTime searchDate = date ?? DateTime.Now;

        if (string.IsNullOrWhiteSpace(companyCode))
            companyCode = !string.IsNullOrWhiteSpace(appConfig.DefaultCompany) ? appConfig.DefaultCompany : "SVN";

        if (string.IsNullOrWhiteSpace(masterOperation))
            masterOperation = "All";

        if (!isManualLoad)
        {
            if (searchDate.Hour >= 20 || searchDate.Hour < 8)
            {
                shift = "Night";
                if (searchDate.Hour < 8)
                {
                    searchDate = searchDate.AddDays(-1);
                }
            }
            else
            {
                shift = "Day";
            }
        }

        string strdate = searchDate.ToString("yyyyMMdd");
        string storedProcedure = "SVN_Pro_CalTarget_Viindoo";
        string tableName = "SVN_Production_result_Viindoo";
        int hours = 7;

        // 2. Gọi Helper để lấy dữ liệu cho ViewModel
        DashboardViewModel model = await homeControllerHelper.SummaryData(strdate, storedProcedure, tableName, 3, shift, companyCode, hours, masterOperation);

        // dùng để test
        //foreach (var item in model.BarChartData)
        //{
        //    if (item.Operation == "Injection_POP")
        //    {
        //        item.ActualData = [100, 0, 0, 0, 0];
        //    }
        //    if(item.Operation == "Astro-WSS04-60001")
        //    {
        //        item.ActualData = [400, 0, 0, 0, 0];
        //    }
        //}

        // 3. Trả về JSON
        return Json(model);
    }

    [HttpGet]
    public async Task<IActionResult> GetDarkMode()
    {
        bool isDarkMode = await appSettingServices.GetDarkModeAsync();
        return Json(new { isDarkMode });
    }

    [HttpPost]
    public async Task<IActionResult> SetDarkMode(bool isDark)
    {
        bool success = await appSettingServices.SetDarkModeAsync(isDark);
        return Json(new { success, isDarkMode = isDark });
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
