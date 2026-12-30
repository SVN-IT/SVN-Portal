using Sigma_Dashboard.Models;
using Sigma_Dashboard.Services.Configurations;
using SVNShareLib.DAL;
using SVNShareLib.DAL.NewDashboard;
using SVNShareLib.DTO;
using SVNShareLib.DTO.NewDashboard;
using System;
using System.Globalization;

namespace Sigma_Dashboard.Services.Helpers
{
    public class HomeControllerHelper
    {
        string connectionString;
        string checkListConnection;
        DBConfiguration dBConfiguration;
        AppSettingServices appSettingServices;
        SectionTimeServices sectionTimeServices;
        public HomeControllerHelper(DBConfiguration dBConfiguration, 
            AppSettingServices appSettingServices, 
            SectionTimeServices sectionTimeServices)
        {
            this.dBConfiguration = dBConfiguration;
            connectionString = dBConfiguration.GetConnectionString();
            checkListConnection = dBConfiguration.CheckListConnectionString;
            this.appSettingServices = appSettingServices;
            this.sectionTimeServices = sectionTimeServices;
        }

        public async Task<DashboardViewModel> SummaryData(string date, string storedProceduce, string tableName, int topDefect, string shift, string companyCode, int hours = 7, string masterOperation = "All")
        {
            hours = await GetLocalHourByCompanyCode(companyCode);
            // Model hiển thị dữ liệu trên dashboard
            DashboardViewModel dashboardData = new DashboardViewModel();

            // UI lấy dữ liệu từ database
            List<SVN_production_result_v1UI> dataUI = new List<SVN_production_result_v1UI>();
            List<SVN_target_v1UI> targetDataUI = new List<SVN_target_v1UI>(); // khai báo lớp dto để hứng dữ liệu
            List<SVN_Defect_record_v1UI> defect_RecordUI = new List<SVN_Defect_record_v1UI>();
            List<SVN_quantity_reason_v1UI> quantity_ReasonUI = new List<SVN_quantity_reason_v1UI>();

            var targetdataportal = new SVN_Target_v1DataPortal(connectionString); // gọi dataportal để sử dụng
            var defectdataportal = new SVN_Defect_record_v1DataPortal(connectionString);
            var quntityreasondataportal = new SVN_quantity_reason_v1DataPortal(connectionString);
            var svnqachecklistreportdataportal = new SVNQACheckListReport_v1DataPortal(checkListConnection);
            var mrp_productionDataPortal = new mrp_productionDataPortal(connectionString);
            var svn_equipment_StatusDataPortal = new SVN_Equipment_Status_UpdateDataPortal(connectionString);
            var productionResultDataPortal = new SVN_production_result_v1DataPortal(connectionString);

            OperInfoConfig operInfoConfig = await appSettingServices.GetOperInfoConfig(); // Lấy cấu hình các operation từ appsettings
            List<OperInfo> opers = operInfoConfig.OperInfo; // Lấy danh sách các operation từ appsettings

            var projectNameMappingPortal = new SVN_Project_Name_MappingDataPortal(connectionString);
            var projectNameMappings = await projectNameMappingPortal.ReadActiveMappings();

            //Lọc operation theo company code và master operation nếu có
            opers = GetOpersByCompanyCode(opers, companyCode, masterOperation, projectNameMappings);

            List<SectionConfig> sectionConfigs = await appSettingServices.GetSectionConfigs(); // Lấy danh sách section theo ca từ appsettings
            List<string> curSectionList = GetCurrentSectionConfig(shift, sectionConfigs, companyCode); // Lấy danh sách section theo ca hiện tại

            //Gắn section time vào DashboardViewModel
            dashboardData.Sections = curSectionList.ToArray();

            DateTime currentDate = DateTime.Now;
            try
            {
                currentDate = DateTime.ParseExact(date, "yyyyMMdd", null);
            }
            catch
            {
                currentDate = DateTime.Now;
            }

            try
            {
                targetDataUI = await targetdataportal.ReadList(date, shift.ToLower(), storedProceduce);//lấy dữ liệu target từ csdl 
                defect_RecordUI = await defectdataportal.ReadList(date); //lấy dữ liệu defect record từ csdl theo ngày
                quantity_ReasonUI = await quntityreasondataportal.ReadList(); //lấy dữ liệu quantity reason từ csdl (các mã lỗi và tên lỗi)
                dataUI = await productionResultDataPortal.ReadListByOperationsRunning(date, tableName); //lấy dữ liệu sản xuất thực tế theo ngày và theo các operation đang chạy hiện tại

                List<SVN_Downtime_Event_UI> allDowntimeEvents = new List<SVN_Downtime_Event_UI>();
                try
                {
                    DateTime workDate = DateTime.ParseExact(date, "yyyyMMdd", CultureInfo.InvariantCulture);
                    allDowntimeEvents = await svn_equipment_StatusDataPortal.GetDowntimeEventsByDate(workDate.ToString("yyyy-MM-dd"));
                }
                catch { }

                Dictionary<string, int> targetOrderMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

                // Lấy danh sách target nguyên bản trực tiếp từ bảng SVN_target (không qua stored procedure bị ORDER BY Operation)
                List<SVN_target_v1UI> rawTargets = null;
                try
                {
                    rawTargets = await targetdataportal.ReadListTargetByDate(date);
                }
                catch { }

                if (rawTargets != null && rawTargets.Count > 0)
                {
                    var rawTargetsInShift = rawTargets
                        .Where(x => x.Shift != null && x.Shift.Trim().Equals(shift.Trim(), StringComparison.OrdinalIgnoreCase))
                        .ToList();

                    var rawOrderList = rawTargetsInShift
                        .Where(x => !string.IsNullOrWhiteSpace(x.Operation))
                        .Select(x => x.Operation.Trim())
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    targetOrderMap = rawOrderList
                        .Select((op, index) => new { op, index })
                        .ToDictionary(x => x.op, x => x.index, StringComparer.OrdinalIgnoreCase);
                }

                if (targetDataUI != null && targetDataUI.Count > 0)
                {
                    targetDataUI = targetDataUI.Where(x => x.Shift.Trim().ToLower() == shift.ToLower()).ToList();

                    // Nếu chưa có targetOrderMap từ rawTargets thì fallback lấy từ targetDataUI
                    if (targetOrderMap.Count == 0)
                    {
                        var operHaveTarget = targetDataUI
                            .Where(x => !string.IsNullOrWhiteSpace(x.Operation))
                            .Select(x => x.Operation.Trim())
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .ToList();

                        targetOrderMap = operHaveTarget
                            .Select((op, index) => new { op, index })
                            .ToDictionary(x => x.op, x => x.index, StringComparer.OrdinalIgnoreCase);
                    }
                }

                if (targetOrderMap != null && targetOrderMap.Count > 0)
                {
                    // Lọc và sắp xếp opers theo đúng thứ tự của bảng SVN_target nguyên bản
                    opers = opers
                        .Where(x => !string.IsNullOrWhiteSpace(x.Operation) && targetOrderMap.ContainsKey(x.Operation.Trim()))
                        .OrderBy(x => targetOrderMap[x.Operation.Trim()])
                        .ToList();
                }
                else
                {
                    // Nếu ca/ngày này không có kế hoạch (target) thì không hiển thị danh sách mặc định toàn bộ opers
                    opers = new List<OperInfo>();
                }

                if (dataUI != null && dataUI.Count > 0)
                {
                    dataUI = dataUI.Where(x => x.Shift.Trim().ToLower() == shift.ToLower()).ToList(); //lọc dữ liệu thực tế theo ca hiện tại
                    //opers = opers.Where(x => x.Operation == "Spa regular(SM)").ToList(); //test
                    foreach (var item in opers) 
                    {
                        double workingTime = 0;
                        List<DefectData> defectDatas = new List<DefectData>();
                        BarChartData barChartData = new BarChartData();
                        barChartData.Operation = item.Operation;
                        barChartData.QCName = item.QCName;
                        barChartData.QCURL = item.QCURL;
                        barChartData.PDName = item.PDName;
                        barChartData.PDURL = item.PDURL;
                        barChartData.TechName = item.TechName;
                        barChartData.TechURL = item.TechURL;

                        string charID = item.Operation;
                        charID = charID.Replace("-", "");
                        if (charID.Contains("(SM)"))
                        {
                            charID = charID.Replace("(SM)", "");
                        }
                        if (charID.Contains("(BT)"))
                        {
                            charID = charID.Replace("(BT)", "");
                        }
                        if (charID.Contains("(ITA)"))
                        {
                            charID = charID.Replace("(ITA)", "");
                        }
                        barChartData.ChartID = charID;

                        //Lấy dữ liệu Hourly target của từng operation
                        var dataUIbyOperTarget = dataUI.FirstOrDefault(x => x.Operation == item.Operation && x.Type_value == "Target");
                        if (dataUIbyOperTarget != null)
                        {
                            barChartData.TargetLabel = $"Target total: {dataUIbyOperTarget.Time1 + dataUIbyOperTarget.Time2 + dataUIbyOperTarget.Time3 + dataUIbyOperTarget.Time4 + dataUIbyOperTarget.Time5}";
                            barChartData.TargetData = new double[] { dataUIbyOperTarget.Time1, dataUIbyOperTarget.Time2, dataUIbyOperTarget.Time3, dataUIbyOperTarget.Time4, dataUIbyOperTarget.Time5 };
                        }
                        else
                        {
                            barChartData.TargetLabel = $"Target total: 0";
                            barChartData.TargetData = new double[] { 0, 0, 0, 0, 0 };
                        }
                        var dataUIbyOperLine = dataUI.FirstOrDefault(x => x.Operation == item.Operation && x.Type_value == "Production Qty");
                        if (dataUIbyOperLine != null)
                        {
                            barChartData.ActualLabel = $"Actual total: {dataUIbyOperLine.Time1 + dataUIbyOperLine.Time2 + dataUIbyOperLine.Time3 + dataUIbyOperLine.Time4 + dataUIbyOperLine.Time5}";
                            barChartData.ActualData = new double[] { dataUIbyOperLine.Time1, dataUIbyOperLine.Time2, dataUIbyOperLine.Time3, dataUIbyOperLine.Time4, dataUIbyOperLine.Time5 };
                        }
                        else
                        {
                            barChartData.ActualLabel = $"Actual total: 0";
                            barChartData.ActualData = new double[] { 0, 0, 0, 0, 0 };
                        }

                        //add defect by category
                        if (quantity_ReasonUI != null && defect_RecordUI != null)
                        {
                            //var quantity_ReasonUI_by_oper = quantity_ReasonUI.Where(x => x.operation == item.Operation).Select(x =>
                            //{
                            //    string category = x.name;
                            //    int value = defect_RecordUI.Where(y => y.Operation == item.Operation && y.Defect_Code == x.code).Sum(y => y.Qty_NG);

                            //    DefectData defectData = new DefectData
                            //    {
                            //        Category = category,
                            //        Value = value
                            //    };
                            //    defectDatas.Add(defectData);

                            //    return x;
                            //}).ToList();
                            var quantity_ReasonUI_by_oper = quantity_ReasonUI.Where(x => x.operation == item.Operation).ToList();
                            //foreach(var itemReason in quantity_ReasonUI_by_oper)
                            //{
                            //    string category = itemReason.name;
                            //    int value = defect_RecordUI.Where(y => y.Operation == item.Operation && y.Defect_Code == itemReason.code).Sum(y => y.Qty_NG);
                            //    DefectData defectData = new DefectData
                            //    {
                            //        Category = category,
                            //        Value = value
                            //    };
                            //    defectDatas.Add(defectData);
                            //}
                            var defectRecordUI_by_oper = defect_RecordUI.Where(x => x.Operation == item.Operation).ToList();
                            defectDatas = defectRecordUI_by_oper
                                .Select(itemDefect => new
                                {
                                    itemDefect.Qty_NG,
                                    Reason = quantity_ReasonUI_by_oper.FirstOrDefault(x => string.Equals(x.code?.Trim(), itemDefect.Defect_Code?.Trim(), StringComparison.OrdinalIgnoreCase))
                                })
                                .Where(x => x.Reason != null && !string.IsNullOrWhiteSpace(x.Reason.name) && x.Qty_NG > 0)
                                .GroupBy(x => x.Reason!.name)
                                .Select(g => new DefectData
                                {
                                    Category = g.Key,
                                    Value = g.Sum(x => x.Qty_NG)
                                })
                                .ToList();
                        }

                        //get 5 ng lỡn nhất
                        if (defectDatas != null && defectDatas.Count > 0)
                        {
                            if (topDefect == 0)
                            {
                                defectDatas = defectDatas.OrderByDescending(x => x.Value).ToList();
                            }
                            else
                            {
                                defectDatas = defectDatas.OrderByDescending(x => x.Value).Take(topDefect).ToList();
                            }

                            List<string> defectLabel = new List<string>();
                            List<int> defectData = new List<int>();

                            defectDatas = defectDatas.Select(x =>
                            {
                                defectLabel.Add($"{x.Category}: {x.Value}");
                                defectData.Add(x.Value);
                                return x;
                            }).ToList();

                            barChartData.DefectLabel = defectLabel.ToArray();
                            barChartData.DefectData = defectData.ToArray();
                        }

                        //Lấy Daily target của từng operation
                        SVN_target_v1UI targetDataUIbyOper = new SVN_target_v1UI();
                        if(targetDataUI != null && targetDataUI.Count > 0)
                        {
                            targetDataUIbyOper = targetDataUI.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.Operation) && x.Operation.Trim().Equals(item.Operation.Trim(), StringComparison.OrdinalIgnoreCase));
                        }

                        double HPlanTarget = 0;
                        double UPHTarget = 0;
                        double UPPHTarget = 0;
                        double DefectTarget = 0;
                        double HPlanCurrent = 0;
                        double HPlanPercent = 0;
                        double UPHCurrent = 0;
                        double UPHPercent = 0;
                        double UPPHCurrent = 0;
                        double UPPHPercent = 0;
                        double DefectCurrent = 0;
                        double DefectPercent = 0;
                        List<SectionTime> effectiveSections = new List<SectionTime>();

                        if (targetDataUIbyOper != null)
                        {
                            HPlanTarget = targetDataUIbyOper.Daily_plan;
                            UPHTarget = targetDataUIbyOper.UPH;
                            UPPHTarget = targetDataUIbyOper.UPPH;
                            DefectTarget = targetDataUIbyOper.Defect;
                            //Lấy ra list section có target
                            DateTime curDateTime = DateTime.Now;
                            DateTime today = currentDate;
                            double gapTime = 0; // Khoảng thời gian trống gữa các ca

                            List<SectionTime> sectionTimes = new List<SectionTime>();
                            sectionTimes = sectionTimeServices.SplitSectionTime(dashboardData.Sections, barChartData.TargetData);

                            var listSection = sectionTimes.Where(x => x.Target != 0).ToList();

                            sectionTimes = sectionTimeServices.GetListSectionTime(listSection, today, currentDate);
                            effectiveSections = sectionTimes;

                            barChartData.IsWorkingTime = sectionTimes.FirstOrDefault(x => x.StartTime <= curDateTime && x.EndTime >= curDateTime) != null;

                            HPlanTarget = sectionTimeServices.GetTotalTargetUntilNow(sectionTimes, DateTime.Now);

                            var minStartSection = sectionTimes.FirstOrDefault() != null ? sectionTimes.FirstOrDefault().StartTime : DateTime.MinValue;
                            var maxEndSection = sectionTimes.LastOrDefault() != null ? sectionTimes.LastOrDefault().EndTime : DateTime.MinValue;

                            // Tính toán Working time thực tế
                            if (minStartSection != DateTime.MinValue &&
                                maxEndSection != DateTime.MinValue)
                            {
                                // Tính tổng giờ downtime thực tế trong khung giờ làm việc (bao gồm cả sự kiện đang diễn ra, loại bỏ giờ nghỉ giải lao / nghỉ trưa)
                                double Duration = 0;
                                if (allDowntimeEvents != null && allDowntimeEvents.Count > 0)
                                {
                                    var opEvents = allDowntimeEvents
                                        .Where(x => !string.IsNullOrEmpty(x.Operation) &&
                                                    (x.Operation.Trim().Equals(item.Operation.Trim(), StringComparison.OrdinalIgnoreCase) ||
                                                     (!string.IsNullOrEmpty(x.Code) && x.Code.Trim().Equals(item.Operation.Trim(), StringComparison.OrdinalIgnoreCase))))
                                        .Select(x => (x.StartTime, x.EndTime));

                                    double totalDowntimeMinutes = sectionTimeServices.CalculateMergedEffectiveMinutes(opEvents, sectionTimes);
                                    Duration = totalDowntimeMinutes / 60.0;
                                }
                                DateTime finishedTime = curDateTime;
                                DateTime startDatetime = minStartSection;
                                DateTime endDatetime = maxEndSection;

                                var equipmentStatusDetail = await svn_equipment_StatusDataPortal.GetDowntimeInfo(item.Operation, endDatetime);
                                if (equipmentStatusDetail != null && !string.IsNullOrWhiteSpace(equipmentStatusDetail.State) && equipmentStatusDetail.State != "Run")
                                {
                                    // Chỉ áp dụng cảnh báo bảo trì nếu bản ghi downtime nằm trong khung giờ của ca (startDatetime <= Datetime <= endDatetime)
                                    // và ca làm việc này chưa kết thúc (curDateTime <= endDatetime).
                                    // Nếu ca đã kết thúc trong quá khứ, không che biểu đồ lịch sử bằng overlay bảo trì.
                                    if (equipmentStatusDetail.Datetime < startDatetime || equipmentStatusDetail.Datetime > endDatetime || curDateTime > endDatetime)
                                    {
                                        barChartData.IsDowntime = true;
                                    }
                                    else
                                    {
                                        barChartData.IsDowntime = false;
                                        barChartData.DowntimeInfo = "Machine maintenance";
                                        if (!string.IsNullOrWhiteSpace(equipmentStatusDetail.EstimateTime))
                                        {
                                            try
                                            {
                                                DateTime endTime = DateTime.ParseExact(equipmentStatusDetail.Datetime.ToString("yyyy-MM-dd") + " " + equipmentStatusDetail.EstimateTime, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                                                barChartData.DowntimeInfo = $"Machine maintenance until {endTime}";
                                            }
                                            catch
                                            {
                                                barChartData.DowntimeInfo = $"Machine maintenance until {equipmentStatusDetail.EstimateTime}";
                                            }
                                        }
                                    }
                                }
                                else
                                {
                                    barChartData.IsDowntime = true;
                                }

                                barChartData.DowntimeStatus = $"Downtime: {Math.Round(Duration, 2)}h";

                                if (curDateTime < startDatetime)
                                {
                                    workingTime = 0;
                                }
                                else if (startDatetime < curDateTime && curDateTime < endDatetime)
                                {
                                    workingTime = sectionTimeServices.CalculateWorkingTime(item.Produce_id, startDatetime, finishedTime, minStartSection,
                                            curDateTime, sectionTimes, gapTime, Duration, hours);
                                }
                                else if (endDatetime < curDateTime)
                                {
                                    workingTime = targetDataUIbyOper.Workingtime;
                                }
                            }


                            //dữ liệu test
                            HPlanCurrent = targetDataUIbyOper.Total_Qty;
                            HPlanPercent = HPlanTarget != 0 ? Math.Round((HPlanCurrent / HPlanTarget) * 100, 2) : 0;
                            UPHCurrent = Math.Round(targetDataUIbyOper.Current_UPH, 2);

                            if (workingTime > 0)
                            {
                                UPHCurrent = Math.Round(targetDataUIbyOper.Total_Qty / workingTime, 2);
                            }

                            UPHPercent = UPHTarget != 0 ? Math.Round((UPHCurrent / UPHTarget) * 100, 2) : 0;
                            UPPHCurrent = Math.Round(targetDataUIbyOper.Current_UPPH, 2);

                            if (workingTime > 0)
                            {
                                UPPHCurrent = Math.Round(UPHCurrent / targetDataUIbyOper.MaxLabor, 2);
                            }

                            UPPHPercent = UPPHTarget != 0 ? Math.Round((UPPHCurrent / UPPHTarget) * 100, 2) : 0;

                            DefectTarget = Math.Round(targetDataUIbyOper.Defect * 100, 2);
                            DefectCurrent = Math.Round(targetDataUIbyOper.Total_Qty != 0 ? (targetDataUIbyOper.Total_NG_Qty / targetDataUIbyOper.Total_Qty) * 100 : 0, 2);
                            DefectPercent = Math.Round(targetDataUIbyOper.Total_Qty != 0 && targetDataUIbyOper.Defect != 0 ? (DefectCurrent / DefectTarget) * 100 : 0, 2);
                        }

                        // Lấy Top 5 Downtime trong ngày cho operation này (loại bỏ giờ nghỉ giải lao / nghỉ trưa)
                        if (allDowntimeEvents != null && allDowntimeEvents.Count > 0)
                        {
                            if ((effectiveSections == null || effectiveSections.Count == 0) && dashboardData.Sections != null && dashboardData.Sections.Length > 0)
                            {
                                var allSec = sectionTimeServices.SplitSectionTime(dashboardData.Sections, barChartData.TargetData);
                                effectiveSections = sectionTimeServices.GetListSectionTime(allSec, currentDate, currentDate);
                            }

                            var opDowntimes = allDowntimeEvents
                                .Where(x => !string.IsNullOrEmpty(x.Operation) &&
                                            (x.Operation.Trim().Equals(item.Operation.Trim(), StringComparison.OrdinalIgnoreCase) ||
                                             (!string.IsNullOrEmpty(x.Code) && x.Code.Trim().Equals(item.Operation.Trim(), StringComparison.OrdinalIgnoreCase))))
                                .Select(x => new
                                {
                                    x.IssCode,
                                    x.ErrorName,
                                    EffectiveMinutes = sectionTimeServices.CalculateEffectiveOverlapMinutes(x.StartTime, x.EndTime, effectiveSections)
                                })
                                .GroupBy(x => new { x.IssCode, x.ErrorName })
                                .Select(g => new
                                {
                                    g.Key.IssCode,
                                    g.Key.ErrorName,
                                    Occurrences = g.Count(),
                                    TotalMinutes = g.Sum(x => x.EffectiveMinutes)
                                })
                                .Where(x => x.TotalMinutes > 0)
                                .Select(g => new TopDowntimeItem
                                {
                                    Operation = item.Operation,
                                    IssCode = g.IssCode,
                                    ErrorName = g.ErrorName,
                                    Occurrences = g.Occurrences,
                                    TotalMinutes = Math.Round(g.TotalMinutes, 1),
                                    FormattedDuration = FormatDowntimeDuration(g.TotalMinutes)
                                })
                                .OrderByDescending(x => x.TotalMinutes)
                                .Take(5)
                                .ToList();

                            barChartData.TopDowntimes = opDowntimes;
                        }
                        barChartData.HourlyPlanData = HPlanCurrent + "/" + HPlanTarget;
                        barChartData.HourlyPlanPercent = $"{HPlanPercent}%";
                        barChartData.UPHData = UPHCurrent + "/" + UPHTarget;
                        barChartData.UPHPercent = $"{UPHPercent}%";
                        barChartData.UPPHData = UPPHCurrent + "/" + UPPHTarget;
                        barChartData.UPPHPercent = $"{UPPHPercent}%";
                        barChartData.DefectInfo = $"{DefectCurrent}%" + "/" + $"{DefectTarget}%";
                        barChartData.DefectPercent = $"{DefectPercent}%";

                        var dataUIbyOperManQty = dataUI.FirstOrDefault(x => x.Operation == item.Operation && x.Type_value == "Man Q'ty");
                        if(dataUIbyOperManQty != null)
                        {
                            barChartData.Line = "line 1";
                            //Thêm thông tin line nếu có vào operationName
                            if (!string.IsNullOrWhiteSpace(dataUIbyOperManQty.Product))
                            {
                                barChartData.Line = "line " + dataUIbyOperManQty.Product.Replace(".0", "");
                            }
                        }

                        barChartData.ChartTitle = SVN_Project_Name_MappingDataPortal.ApplyMapping($"{item.Operation} - {barChartData.Line}", projectNameMappings);

                        //add workingtime
                        barChartData.WorkingTimeStatus = $"Working time: {Math.Round(workingTime, 2)}h";

                        //add checklist status
                        string pdChecked = "🔴";
                        string mtChecked = "🔴";
                        string qcChecked = "🔴";
                        string pdConfirmed = "🔴";
                        string qcConfirmed = "🔴";
                        if (!item.Operation.Contains("(SM)") && !item.Operation.Contains("(ITA)") && !item.Operation.Contains("(BT)"))
                        {
                            var checklistData = await svnqachecklistreportdataportal.GetDataByDateAndOperation(date, item.StoreID);
                            if (checklistData != null && checklistData.Count != 0)
                            {
                                var newChecklistData = checklistData[0];
                                if (newChecklistData.RestaurantStaffs.Contains("PD checked"))
                                {
                                    pdChecked = "🟢";
                                }
                                if (newChecklistData.RestaurantStaffs.Contains("MT checked") || newChecklistData.RestaurantStaffs.Contains("ENG checked"))
                                {
                                    mtChecked = "🟢";
                                }
                                if (newChecklistData.RestaurantStaffs.Contains("QC checked"))
                                {
                                    qcChecked = "🟢";
                                }
                                if (newChecklistData.ConfirmStatus == "Y")
                                {
                                    pdConfirmed = "🟢";
                                }
                                if (newChecklistData.PointBSC >= 3)
                                {
                                    qcConfirmed = "🟢";
                                }
                            }
                        }
                        else 
                        {
                            pdChecked = "🟢";
                            mtChecked = "🟢";
                            qcChecked = "🟢";
                            pdConfirmed = "🟢";
                            qcConfirmed = "🟢";
                        }
                        barChartData.CheckListStatus = $"CheckList status: {pdChecked} PD - {mtChecked} MT - {qcChecked} QC checked | {pdConfirmed} PD - {qcConfirmed} QC confirmed";
                        if (pdChecked == "🟢" && mtChecked == "🟢" && qcChecked == "🟢" && pdConfirmed == "🟢" && qcConfirmed == "🟢")
                        {
                            barChartData.IsChecklist = true;
                        }
                        
                        
                        

                        dashboardData.BarChartData.Add(barChartData);
                    }

                    //Lọc lại các operation theo line
                    if (!string.IsNullOrWhiteSpace(masterOperation) && masterOperation != "All" && masterOperation.Contains("-line"))
                    {
                        dashboardData.BarChartData = dashboardData.BarChartData.Where(x => !string.IsNullOrEmpty(x.Line) && masterOperation.Contains(x.Line)).ToList();
                    }    

                    // Đảm bảo thứ tự hiển thị của BarChartData khớp đúng 100% với thứ tự target nguyên bản lấy ra từ bảng SVN_target
                    if (targetOrderMap != null && targetOrderMap.Count > 0)
                    {
                        dashboardData.BarChartData = dashboardData.BarChartData
                            .OrderBy(x => !string.IsNullOrWhiteSpace(x.Operation) && targetOrderMap.ContainsKey(x.Operation.Trim()) ? targetOrderMap[x.Operation.Trim()] : int.MaxValue)
                            .ToList();
                    }
                    
                }
            }
            catch (Exception ex)
            {
                // Log the exception (you can use a logging framework like Serilog, NLog, etc.)
                Console.WriteLine($"An error occurred while fetching summary data: {ex.Message}");
            }
            return dashboardData;
        }

        #region Private methods
        private List<string> GetCurrentSectionConfig(string section, List<SectionConfig> sectionConfig, string companyCode)
        {
            List<string> curSectionList = new List<string>();
            //Lấy ra list ca làm việc theo ca ngày hoặc đêm, và company code
            if (sectionConfig != null && sectionConfig.Count > 0)
            {
                var sectionByCompany = sectionConfig.FirstOrDefault(x => x.CompanyCode == companyCode);
                if (sectionByCompany != null)
                {
                    if (section == "Day")
                    {
                        curSectionList = sectionByCompany.DaySection.Split(",").ToList();
                    }
                    else if (section == "Night")
                    {
                        curSectionList = sectionByCompany.NightSection.Split(",").ToList();
                    }
                }
            }
            return curSectionList;
        }

        private async Task<int> GetLocalHourByCompanyCode(string companyCode)
        {
            int hours = 7;
            //Lấy ra list ca làm việc theo ca ngày hoặc đêm, và company code
            var sectionConfig = await appSettingServices.GetSectionConfigs();
            if (sectionConfig != null && sectionConfig.Count > 0)
            {
                var sectionByCompany = sectionConfig.FirstOrDefault(x => x.CompanyCode == companyCode);
                if (sectionByCompany != null)
                {
                    hours = sectionByCompany.Hour;
                }
            }
            return hours;
        }

        /// <summary>
        /// Hàm lấy operation theo company code
        /// Nếu MasterOperation có tồn tại thì lấy theo operation
        /// </summary>
        /// <param name="opers"></param>
        /// <param name="companyCode"></param>
        /// <returns></returns>
        public async Task<string> MapProjectDisplayNameAsync(string? input)
        {
            var mappings = await new SVN_Project_Name_MappingDataPortal(connectionString).ReadActiveMappings();
            return SVN_Project_Name_MappingDataPortal.ApplyMapping(input, mappings);
        }

        private List<OperInfo> GetOpersByCompanyCode(List<OperInfo> opers, string companyCode, string masterOperation = "All", List<SVNShareLib.DTO.SVN_Project_Name_MappingUI>? projectNameMappings = null)
        {
            if (!string.IsNullOrWhiteSpace(companyCode))
            {
                switch (companyCode)
                {
                    case "SM":
                        // Lọc các item có đuôi (SM)
                        opers = opers.Where(x => x.Operation.EndsWith("(SM)")).ToList();
                        break;

                    case "ITA":
                        // Lọc các item có đuôi (ITA)
                        opers = opers.Where(x => x.Operation.EndsWith("(ITA)")).ToList();
                        break;

                    case "BT":
                        // Lọc các item có đuôi (BT)
                        opers = opers.Where(x => x.Operation.EndsWith("(BT)")).ToList();
                        break;

                    case "SVN":
                        // Lọc các item KHÔNG chứa (SM) và KHÔNG chứa (ITA)
                        opers = opers.Where(x => !x.Operation.EndsWith("(SM)") && !x.Operation.EndsWith("(ITA)") && !x.Operation.EndsWith("(BT)")).ToList();
                        break;
                }
            }

            if (!string.IsNullOrWhiteSpace(masterOperation) && masterOperation != "All")
            {
                string masterOperationWithSuffix = masterOperation;
                try
                {
                    masterOperationWithSuffix = masterOperation.Split("-")[0].Trim();
                }
                catch
                {
                    masterOperationWithSuffix = masterOperation.Trim();
                }
                string mappedSelectedMaster = SVN_Project_Name_MappingDataPortal.ApplyMapping(masterOperationWithSuffix, projectNameMappings);
                opers = opers.Where(x => x.MasterOperation != null &&
                    (x.MasterOperation.Trim().Equals(masterOperationWithSuffix, StringComparison.OrdinalIgnoreCase) ||
                     SVN_Project_Name_MappingDataPortal.ApplyMapping(x.MasterOperation.Trim(), projectNameMappings).Equals(mappedSelectedMaster, StringComparison.OrdinalIgnoreCase))
                ).ToList();
            }
            return opers;
        }
        #endregion

        private string FormatDowntimeDuration(double minutes)
        {
            if (minutes <= 0) return "0m";
            int hours = (int)(minutes / 60);
            int mins = (int)Math.Round(minutes % 60);
            if (hours > 0)
            {
                return mins > 0 ? $"{hours}h {mins}m" : $"{hours}h";
            }
            return $"{mins}m";
        }
    }
}
