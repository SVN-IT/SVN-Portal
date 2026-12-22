using ClosedXML.Excel;
using DocumentFormat.OpenXml.Spreadsheet;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Sigma_Dashboard.Models;
using Sigma_Dashboard.Services;
using Sigma_Dashboard.Services.Configurations;
using Sigma_Dashboard.Services.Helpers;
using System.Threading.Tasks;

namespace Sigma_Dashboard.Controllers
{
    [Authorize]
    public class DailyTargetController : Controller
    {
        AppConfig appConfig;
        DailyTargetControllerHelper controllerHelper;
        OperationRegistrationService operationRegistrationService;
        IPermissionService permissionService;

        public DailyTargetController(
            AppConfig appConfig, 
            DailyTargetControllerHelper controllerHelper,
            IPermissionService permissionService,
            OperationRegistrationService operationRegistrationService)
        {
            this.appConfig = appConfig;
            this.controllerHelper = controllerHelper;
            this.operationRegistrationService = operationRegistrationService;
            this.permissionService = permissionService;
        }
        public async Task<IActionResult> Index(DateTime date, string shift = "Day", string companyCode = "SVN", bool isManualLoad = false)
        {
            if (!permissionService.HasRight("dailytarget", "read"))
            {
                return RedirectToAction("AccessDenied", "Account", new { permission = "read", right = "dailytarget" });
            }

            if (string.IsNullOrWhiteSpace(companyCode))
            {
                companyCode = appConfig.DefaultCompany;
            }
            if (date == DateTime.MinValue)
            {
                date = DateTime.Now;
            }

            if (!isManualLoad)
            {
                if (date.Hour >= 20)
                {
                    shift = "Night";
                }
                else
                {
                    shift = "Day";
                }
            }
            ViewBag.date = date;
            ViewBag.stringDate = date.ToString("yyyyMMdd");
            ViewBag.shift = shift;
            ViewBag.ControllerName = "DailyTarget";
            ViewBag.IndexPage = "Index";
            ViewBag.TitleName = $"Daily Target"; //date.ToString("dd/MM/yyyy")
            ViewBag.CompanyCode = companyCode;
            ViewBag.AccessMode = "PMC";
            List<DailyTargetViewModel> viewModels = new List<DailyTargetViewModel>();
            try
            {
                viewModels = await controllerHelper.GetDailyTargetData(date, shift, companyCode);
                if (viewModels != null && viewModels.Count != 0)
                {
                    if (!string.IsNullOrWhiteSpace(companyCode))
                    {
                        switch (companyCode)
                        {
                            case "SM":
                                // Lọc các item có đuôi (SM)
                                viewModels = viewModels.Where(x => x.Operation.Contains("(SM)")).ToList();
                                break;

                            case "ITA":
                                // Lọc các item có đuôi (ITA)
                                viewModels = viewModels.Where(x => x.Operation.Contains("(ITA)")).ToList();
                                break;

                            case "BT":
                                // Lọc các item có đuôi (BT)
                                viewModels = viewModels.Where(x => x.Operation.EndsWith("(BT)")).ToList();
                                break;

                            case "SVN":
                                // Lọc các item KHÔNG chứa (SM) và KHÔNG chứa (ITA)
                                viewModels = viewModels.Where(x => !x.Operation.Contains("(SM)") && !x.Operation.Contains("(ITA)")).ToList();
                                break;
                        }
                    }
                }

                List<string> operationList = await controllerHelper.GetOperationList(companyCode);
                ViewBag.OperationList = operationList ?? new List<string>();
            }
            catch
            {

            }
            return View(viewModels);
        }

        // 1. ACTION THÊM MỚI (Nhận dữ liệu JSON)
        [HttpPost]
        public async Task<IActionResult> Create([FromBody] DailyTargetViewModel model)
        {
            try
            {
                if (!permissionService.HasRight("dailytarget", "create"))
                {
                    return Json(new { success = false, message = "You don't have Create permission" });
                }

                if (model == null || string.IsNullOrEmpty(model.Operation))
                {
                    return Json(new { success = false, message = "Data invalid" });
                }

                model.Operation = OperationRegistrationService.CleanOperationName(model.Operation);
                var regResult = await operationRegistrationService.EnsureOperationsExistAsync(new[] { model.Operation });
                if (!regResult.Success && regResult.Errors.ContainsKey(model.Operation))
                {
                    return Json(new { success = false, message = regResult.Errors[model.Operation] });
                }

                var result = await controllerHelper.InsertData(model);
                string message = result.Message;
                if (regResult.CreatedOperations.Count > 0)
                {
                    message += $" (Đã tự động khởi tạo công đoạn mới: {model.Operation})";
                }

                return Json(new { success = result.OK, message = message });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        // 2. ACTION CẬP NHẬT (Nhận dữ liệu JSON)
        [HttpPost]
        public async Task<IActionResult> Edit([FromBody] DailyTargetViewModel model)
        {
            try
            {
                if (!permissionService.HasRight("dailytarget", "update"))
                {
                    return Json(new { success = false, message = "You don't have Update permission" });
                }

                if (model == null || string.IsNullOrEmpty(model.Operation))
                {
                    return Json(new { success = false, message = "Data invalid" });
                }

                model.Operation = OperationRegistrationService.CleanOperationName(model.Operation);
                var result = await controllerHelper.UpdateData(model);

                return Json(new { success = result.OK, message = result.Message });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        // 3. ACTION XÓA (Nhận Key đơn lẻ)
        [HttpPost]
        public async Task<IActionResult> Delete(string operation, string datetime, string shift)
        {
            try
            {
                if (!permissionService.HasRight("dailytarget", "delete"))
                {
                    return Json(new { success = false, message = "You don't have Delete permission" });
                }

                if (string.IsNullOrEmpty(operation))
                {
                    return Json(new { success = false, message = "Data invalid" });
                }

                var result = await controllerHelper.DeleteData(datetime, operation, shift); 

                return Json(new { success = true, message = "Delete success" });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        [HttpPost]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> ImportExcel([FromBody] ExcelUploadRequest request)
        {
            try
            {
                if (!permissionService.HasRight("dailytarget", "update"))
                {
                    return Json(new { success = false, message = "You don't have Import Excel permission" });
                }

                if (request == null || string.IsNullOrEmpty(request.FileBase64))
                {
                    return Json(new { success = false, message = "Can't get data from Excel file." });
                }

                // 1. Giải mã chuỗi Base64 ngược thành mảng byte thô trên RAM
                byte[] fileBytes = Convert.FromBase64String(request.FileBase64);

                // 2. Kiểm tra ngày tháng an toàn
                bool isToday = true;
                string stringDate = request.StringDate?.Trim();
                if (DateTime.TryParseExact(stringDate, "yyyyMMdd",
                                           System.Globalization.CultureInfo.InvariantCulture,
                                           System.Globalization.DateTimeStyles.None,
                                           out DateTime parsedDate))
                {
                    if (parsedDate < DateTime.Today) isToday = false;
                }
                else
                {
                    isToday = false;
                }

                if (!isToday)
                {
                    return Json(new { success = false, message = $"Can't input data for last date (Date: {stringDate})." });
                }

                var listTargets = new List<DailyTargetViewModel>();
                bool hasError = false;
                var rowOperationMap = new Dictionary<int, string>();
                OperationRegistrationService.OperationValidationResult opValidation = null;

                using (var stream = new MemoryStream(fileBytes))
                {
                    // Khởi tạo Workbook của ClosedXML
                    using (var workbook = new XLWorkbook(stream))
                    {
                        // Lấy Worksheet đầu tiên (ClosedXML có thể lấy theo tên hoặc theo vị trí thứ tự)
                        var worksheet = workbook.Worksheets.First();

                        // Lấy dòng cuối cùng có chứa dữ liệu
                        int rowCount = worksheet.LastRowUsed()?.RowNumber() ?? 0;

                        if (rowCount < 3)
                        {
                            return Json(new { success = false, message = "Excel file is empty or have no data" });
                        }

                        // Vòng lặp quét dữ liệu từ dòng 3
                        for (int row = 3; row <= rowCount; row++)
                        {
                            var rowErrors = new List<string>();

                            // Đọc dữ liệu thô và làm sạch tên Operation (chuẩn hóa khoảng trắng, gạch nối, dấu ngoặc)
                            string rawOperation = worksheet.Cell(row, 1).GetValue<string>();
                            string operation = OperationRegistrationService.CleanOperationName(rawOperation);
                            string dailyPlanRaw = worksheet.Cell(row, 2).GetValue<string>()?.Trim();
                            string uphRaw = worksheet.Cell(row, 3).GetValue<string>()?.Trim();
                            string upphRaw = worksheet.Cell(row, 4).GetValue<string>()?.Trim();
                            string laborRaw = worksheet.Cell(row, 5).GetValue<string>()?.Trim();
                            string dateTime = worksheet.Cell(row, 6).GetValue<string>()?.Trim();
                            string defectRaw = worksheet.Cell(row, 7).GetValue<string>()?.Trim();
                            string workingTimeRaw = worksheet.Cell(row, 8).GetValue<string>()?.Trim();
                            string shift = worksheet.Cell(row, 9).GetValue<string>()?.Trim();

                            // --- VALIDATION LOGIC ---
                            if (string.IsNullOrWhiteSpace(operation))
                            {
                                rowErrors.Add("Operation col is Empty");
                            }
                            else
                            {
                                rowOperationMap[row] = operation;
                            }

                            // KIỂM TRA NGÀY THÁNG HỢP LỆ VÀ ĐỒNG BỘ VỚI VIEW
                            if (string.IsNullOrWhiteSpace(dateTime))
                            {
                                rowErrors.Add("Date_time col is Empty");
                            }
                            else if (!string.IsNullOrWhiteSpace(stringDate))
                            {
                                if (DateTime.TryParseExact(dateTime, "yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out DateTime rowDateTime))
                                {
                                    if (DateTime.TryParseExact(stringDate, "yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out DateTime curDateTime))
                                    {
                                        if (rowDateTime < curDateTime)
                                        {
                                            rowErrors.Add($"Datetime '{dateTime}' is invalid (must be >= '{stringDate}').");
                                        }
                                    }
                                }
                                else
                                {
                                    rowErrors.Add($"Datetime '{dateTime}' is invalid format (yyyyMMdd).");
                                }
                            }

                            if (string.IsNullOrWhiteSpace(shift))
                            {
                                rowErrors.Add("Shift (day/night) col is empty");
                            }
                            else if (shift.ToLower() != "day" && shift.ToLower() != "night")
                            {
                                // Bắt buộc giá trị cột Shift phải thuộc 1 trong 2 từ khóa cố định
                                rowErrors.Add($"Shift '{shift}' not valid (Must input 'day' or 'night').");
                            }

                            double dailyPlan = 0, uph = 0, upph = 0, labor = 0, defect = 0, workingTime = 0;

                            if (!string.IsNullOrWhiteSpace(dailyPlanRaw) && !double.TryParse(dailyPlanRaw, out dailyPlan)) rowErrors.Add("Daily_plan pls input number.");
                            if (!string.IsNullOrWhiteSpace(uphRaw) && !double.TryParse(uphRaw, out uph)) rowErrors.Add("UPH pls input number.");
                            if (!string.IsNullOrWhiteSpace(upphRaw) && !double.TryParse(upphRaw, out upph)) rowErrors.Add("UPPH pls input number.");
                            if (!string.IsNullOrWhiteSpace(laborRaw) && !double.TryParse(laborRaw, out labor)) rowErrors.Add("Labor pls input number.");
                            if (!string.IsNullOrWhiteSpace(defectRaw) && !double.TryParse(defectRaw, out defect)) rowErrors.Add("Defect pls input number.");
                            if (!string.IsNullOrWhiteSpace(workingTimeRaw) && !double.TryParse(workingTimeRaw, out workingTime)) rowErrors.Add("Workingtime pls input number.");

                            // Nếu dòng này có lỗi -> Ghi chú trực tiếp vào cột 10 (Cột J)
                            if (rowErrors.Any())
                            {
                                hasError = true;
                                var errorCell = worksheet.Cell(row, 10);
                                errorCell.Value = string.Join(" | ", rowErrors);
                                errorCell.Style.Font.SetFontColor(XLColor.Red); // Chữ màu đỏ báo lỗi
                            }
                            else
                            {
                                // Nếu không có lỗi, nạp tạm vào list chờ lưu DB
                                listTargets.Add(new DailyTargetViewModel
                                {
                                    Operation = operation,
                                    Daily_plan = dailyPlan,
                                    UPH = uph,
                                    UPPH = upph,
                                    Labor = labor,
                                    Date_time = dateTime,
                                    Defect = defect,
                                    Workingtime = workingTime,
                                    Shift = shift
                                });
                            }
                        }

                        // --- THẨM ĐỊNH CÔNG ĐOẠN MỚI TRONG HỆ THỐNG & ERP ---
                        var distinctOperations = rowOperationMap.Values.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                        opValidation = await operationRegistrationService.ValidateOperationsAsync(distinctOperations);

                        if (!opValidation.IsValid)
                        {
                            hasError = true;
                            for (int row = 3; row <= rowCount; row++)
                            {
                                if (rowOperationMap.TryGetValue(row, out string op) && opValidation.Errors.TryGetValue(op, out string opError))
                                {
                                    var errorCell = worksheet.Cell(row, 10);
                                    string existingErr = errorCell.GetValue<string>()?.Trim();
                                    errorCell.Value = string.IsNullOrEmpty(existingErr) ? opError : $"{existingErr} | {opError}";
                                    errorCell.Style.Font.SetFontColor(XLColor.Red);
                                }
                            }
                        }

                        // THÀNH PHẦN XUẤT LỖI: Nếu phát hiện bất kỳ dòng nào lỗi hoặc công đoạn không tìm thấy trong ERP
                        if (hasError)
                        {
                            var headerCell = worksheet.Cell(2, 10);
                            headerCell.Value = "Options (Details Import Error)";
                            headerCell.Style.Font.SetBold(true).Font.SetFontColor(XLColor.DarkRed);
                            worksheet.Column(10).AdjustToContents();

                            using (var errorStream = new MemoryStream())
                            {
                                workbook.SaveAs(errorStream);

                                // Chuyển file lỗi thành chuỗi text mã hóa trả lại cho AJAX xử lý
                                string base64File = Convert.ToBase64String(errorStream.ToArray());

                                return Json(new
                                {
                                    success = false,
                                    hasExcelError = true,
                                    fileBase64 = base64File,
                                    fileName = "Import_DailyTarget_Errors.xlsx",
                                    message = "Import failed! Data invalid or missing products in ERP. System exported detailed error file."
                                });
                            }
                        }

                        // NẾU TOÀN BỘ FILE HỢP LỆ VÀ CÓ CÔNG ĐOẠN MỚI: TIẾN HÀNH TỰ ĐỘNG KHỞI TẠO CÔNG ĐOẠN VÀO HỆ THỐNG
                        if (opValidation.HasNewOperations)
                        {
                            await operationRegistrationService.CommitNewOperationsAsync(opValidation);
                        }
                    }
                }

                // --- LƯU VÀO CƠ SỞ DỮ LIỆU (Chỉ chạy khi toàn bộ file không có lỗi nào) ---
                try
                {
                    var result = await controllerHelper.InsertAndUpdateData(listTargets);
                    string successMsg = result.Message;
                    if (opValidation != null && opValidation.HasNewOperations)
                    {
                        string newOpsStr = string.Join(", ", opValidation.PreparedOperInfo.Select(x => x.Operation));
                        successMsg += $" (Đã tự động khởi tạo {opValidation.PreparedOperInfo.Count} công đoạn mới: {newOpsStr})";
                    }

                    return Json(new { success = result.OK, message = successMsg });
                }
                catch (Exception ex)
                {
                    return Json(new { success = false, message = "System error: " + ex.Message });
                }
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "System error: " + ex.Message });
            }
        }
    }
}
