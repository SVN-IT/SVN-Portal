using Newtonsoft.Json.Linq;
using SVNShareLib;
using System.Text;
using System;
using System.Net;
using Newtonsoft.Json;
using System.Security.Cryptography;
using System.Collections.Generic;
using static System.Runtime.InteropServices.JavaScript.JSType;
using SVNShareLib.Request;

namespace ViidooDBServiceAPI.Services
{
    public class OdooAPIService
    {
        ViindooDBConfig dbConfig;
        public OdooAPIService(ViindooDBConfig dbConfig)
        {
            this.dbConfig = dbConfig;
        }


        /// <summary>
        /// Hàm API để đăng nhập vào Odoo và lấy thông tin người dùng.
        /// </summary>
        /// <returns></returns>
        public async Task<BODataProcessResult> LoginAsync()
        {
            BODataProcessResult processResult = new BODataProcessResult();
            int uid = 0;
            string session_id = string.Empty;
            try
            {

                using (var client = new HttpClient())
                {


                    var payload = new
                    {
                        jsonrpc = "2.0",
                        method = "call",
                        @params = new
                        {
                            db = dbConfig.DbName,
                            login = dbConfig.Username,
                            password = dbConfig.Password
                        },
                        id = 1
                    };

                    var content = new StringContent(
                        Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                        Encoding.UTF8,
                        "application/json"
                    );

                    var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/session/authenticate", content);

                    if (response.IsSuccessStatusCode)
                    {
                        response.EnsureSuccessStatusCode();
                        var responseString = await response.Content.ReadAsStringAsync();

                        var json = JObject.Parse(responseString);
                        if (json["error"] != null)
                        {
                            //throw new Exception(json["error"]["message"].ToString());
                            throw new Exception($"LoginAsync - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                        }

                        uid = json["result"]?["uid"]?.Value<int>() ?? 0;

                        if (response.Headers.TryGetValues("Set-Cookie", out var setCookieValues))
                        {

                            foreach (var cookie in setCookieValues)
                            {
                                if (cookie.StartsWith("session_id"))
                                {
                                    var sessionIdPart = cookie.Split(';')[0]; // "session_id=xxxxx"

                                    // Lấy phần sau dấu '='
                                    session_id = sessionIdPart.Split('=')[1];
                                }
                            }
                        }
                    }

                    if (uid == 0)
                    {
                        processResult.OK = false;
                        processResult.Message = "Login failed. Please check your credentials.";
                    }
                    else
                    {
                        processResult.OK = true;
                        processResult.UserID = uid;
                        processResult.DataType = session_id; // Assuming session_id is used as DataType here
                        processResult.OdooUserID = uid; // Assuming Odoo User ID is the same as the UID returned
                        processResult.Message = "Login successful.";
                    }
                }
            }
            catch (Exception ex)
            {
                processResult.OK = false;
                processResult.Message = ex.Message;

            }
            return processResult;

        }


        #region Lệnh sản xuất
        /// <summary>
        /// Hàm API để đọc thông tin sản xuất từ Odoo.
        /// </summary>
        /// <param name="productionId"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        public async Task<Dictionary<string, string>> ReadProductionAsync(int productionId, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "mrp.production",
                        method = "read",
                        args = new object[]
                        {
                            new int[] { productionId },
                            new string[]
                            {
                                "confirm_cancel", "show_lock", "move_byproduct_ids", "state",
                                "show_serial_mass_produce", "check_ids", "check_todo", "reservation_state", "date_planned_finished", "is_locked", "qty_produced",
                                "unreserve_visible", "reserve_visible", "consumption", "is_planned", "show_allocation", "workorder_ids", "eco_count", "purchase_order_count",
                                "sale_order_count", "mrp_production_child_count", "mrp_production_source_count", "mrp_production_backorder_count", "unbuild_count", "scrap_count",
                                "delivery_count", "alert_count", "package_count", "account_moves_count", "maintenance_count", "document_count", "overview_progress", "priority",
                                "name", "id", "use_create_components_lots", "show_lot_ids", "product_tracking", "show_valuation", "product_id", "product_tmpl_id",
                                "forecasted_issue", "company_id", "product_description_variants", "bom_id", "qty_producing", "product_qty", "product_uom_category_id",
                                "product_uom_id", "product_packaging_id", "lot_producing_id", "date_planned_start", "delay_alert_date", "json_popover",
                                "components_availability_state", "components_availability", "show_final_lots", "production_location_id", "move_finished_ids",
                                "move_raw_ids", "picking_type_id", "location_src_id", "warehouse_id", "location_dest_id", "origin", "date_deadline", "display_name"
                            }
                        },
                        kwargs = new
                        {
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                allowed_company_ids = new List<int> { 1 },
                                bin_size = true,
                                uid = uid
                            }
                        }
                    },
                    id = 34
                };

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/mrp.production/read", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"ReadProductionAsync - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }

                var resultArray = (JArray)json["result"];

                var dictionary = ((JObject)resultArray[0])
                 .Properties()
                 .ToDictionary(p => p.Name, p => p.Value.ToString());

                return dictionary;
            }
        }

        /// <summary>
        /// Hàm tìm kiếm lot
        /// </summary>
        /// <param name="lotNumber"></param>
        /// <param name="product_id"></param>
        /// <param name="company_id"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        public async Task<JArray> LotSearchAsync(string lotNumber, int product_id, int company_id, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    id = 56,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "stock.lot",
                        method = "name_search",
                        args = new object[] { },
                        kwargs = new
                        {
                            name = lotNumber,
                            @operator = "ilike",
                            args = new object[]
                            {
                                "&",
                                new object[] { "product_id", "=", product_id },
                                new object[] { "company_id", "=", company_id }
                            },
                            limit = 8,
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = 2,
                                allowed_company_ids = new int[] { company_id },
                                default_product_id = product_id,
                                default_company_id = company_id
                            }
                        }
                    }
                };
                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/stock.lot/name_search", content);
                var responseString = await response.Content.ReadAsStringAsync();
                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"LotSearchAsync - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }

                var resultArray = (JArray)json["result"];
                if (resultArray.Count == 0)
                {
                    return null;
                }
                return resultArray;
            }
        }

        public async Task<JArray> CreateLotAsync(string lotNumber, int product_id, int company_id, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    id = 57,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        args = new object[]
                        {
                            lotNumber
                        },
                        model = "stock.lot",
                        method = "name_create",
                        kwargs = new
                        {
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = 2,
                                allowed_company_ids = new int[] { company_id },
                                default_product_id = product_id,
                                default_company_id = company_id
                            }
                        }
                    }
                };
                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/stock.lot/name_create", content);
                var responseString = await response.Content.ReadAsStringAsync();
                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"CreateLotAsync - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }

                var resultArray = (JArray)json["result"];
                if (resultArray.Count == 0)
                {
                    return null;
                }
                return resultArray;
            }
        }

        /// <summary>
        /// Hàm API để đọc thông tin sản xuất bằng mã productID từ Odoo.
        /// </summary>
        /// <param name="productionId"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        public async Task<Dictionary<string, string>> ReadProductionByProductIDAsync(string name, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "mrp.production",
                        method = "search_read",
                        args = new object[]
                        {

                        },
                        kwargs = new
                        {
                            domain = new object[] { new object[] { "name", "ilike", name } },
                            fields = new string[]
                            {
                                "confirm_cancel", "show_lock", "move_byproduct_ids", "state",
                                "show_serial_mass_produce", "check_ids", "check_todo", "reservation_state", "date_planned_finished", "is_locked", "qty_produced",
                                "unreserve_visible", "reserve_visible", "consumption", "is_planned", "show_allocation", "workorder_ids", "eco_count", "purchase_order_count",
                                "sale_order_count", "mrp_production_child_count", "mrp_production_source_count", "mrp_production_backorder_count", "unbuild_count", "scrap_count",
                                "delivery_count", "alert_count", "package_count", "account_moves_count", "maintenance_count", "document_count", "overview_progress", "priority",
                                "name", "id", "use_create_components_lots", "show_lot_ids", "product_tracking", "show_valuation", "product_id", "product_tmpl_id",
                                "forecasted_issue", "company_id", "product_description_variants", "bom_id", "qty_producing", "product_qty", "product_uom_category_id",
                                "product_uom_id", "product_packaging_id", "lot_producing_id", "date_planned_start", "delay_alert_date", "json_popover",
                                "components_availability_state", "components_availability", "show_final_lots", "production_location_id", "move_finished_ids",
                                "move_raw_ids", "picking_type_id", "location_src_id", "warehouse_id", "location_dest_id", "origin", "date_deadline", "display_name"
                            },
                            order = "create_date desc",
                            limit = 1,
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                allowed_company_ids = new List<int> { 1 },
                                bin_size = true,
                                uid = uid
                            }
                        }
                    },
                    id = 100
                };

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/mrp.production/read", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"ReadProductionByProductIDAsync - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }

                var resultArray = (JArray)json["result"];

                var dictionary = ((JObject)resultArray[0])
                 .Properties()
                 .ToDictionary(p => p.Name, p => p.Value.ToString());

                return dictionary;
            }
        }

        /// <summary>
        /// Hàm API để kiểm tra mã lot đã dc sử dụng chưa.
        /// </summary>
        /// <param name="lotId"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        public async Task<Dictionary<string, string>> CheckUsedLotIDAsync(int lotId, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "mrp.production",
                        method = "search_read",
                        args = new object[]
                        {

                        },
                        kwargs = new
                        {
                            domain = new object[] { new object[] { "lot_producing_id", "=", lotId } },
                            fields = new string[]
                            {
                                "name", "state", "product_id", "name"
                            },
                            order = "create_date desc",
                            limit = 1,
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                allowed_company_ids = new List<int> { 1 },
                                bin_size = true,
                                uid = uid
                            }
                        }
                    },
                    id = 100
                };

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/mrp.production/read", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"CheckUsedLotIDAsync - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }

                var resultArray = (JArray)json["result"];

                try
                {
                    var dictionary = ((JObject)resultArray[0])
                         .Properties()
                         .ToDictionary(p => p.Name, p => p.Value.ToString());

                    return dictionary;
                }
                catch (Exception ex)
                {
                    return null;
                }
                    
            }
        }

        /// <summary>
        /// Hàm tìm kiếm mã lot để input vào lệnh sản xuất
        /// Check xem lệnh đã được nhập cho thành phẩm nào chưa
        /// </summary>
        /// <param name="lot_name"></param>
        /// <param name="product_id"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        public async Task<Dictionary<string, string>> GetLotByNameAndProductIDAsync(int move_id, string mo_name, string lot_name, int product_id, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");

                var payload = new
                {
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "stock.move.line",
                        method = "search_read",
                        args = new object[]
                        {

                        },
                        kwargs = new
                        {
                            domain = new object[] {
                                new object[] { "lot_id.name", "=", lot_name },
                                new object[] { "reference", "ilike", mo_name },
                                new object[] { "qty_done", "!=", 0 },
                                new object[] { "product_id", "=", product_id }
                            },
                            fields = new string[]
                            {
                                "id", "move_id", "lot_id", "product_id", "qty_done", "workorder_id", "production_id", "reference"
                            },
                            order = "create_date desc",
                            limit = 3,
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                allowed_company_ids = new List<int> { 1 },
                                bin_size = true,
                                uid = uid
                            }
                        }
                    },
                    id = 100
                };

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/stock.move.line/read", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"GetLotByNameAndProductIDAsync - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }

                var resultArray = (JArray)json["result"];

                if(resultArray.Count != 0) /*|| resultArray.Count > 1*/
                {
                    return null; // Nhiều hơn 1 kết quả, không thể xác định duy nhất
                }
                else
                {
                    // Lấy stock.move.line của lệnh sx
                    payload = new
                    {
                        jsonrpc = "2.0",
                        method = "call",
                        @params = new
                        {
                            model = "stock.move.line",
                            method = "search_read",
                            args = new object[]
                        {

                        },
                            kwargs = new
                            {
                                domain = new object[] {
                                new object[] { "lot_id.name", "=", lot_name },
                                new object[] { "product_id", "=", product_id },
                                new object[] { "move_id", "=", move_id }
                            },
                                fields = new string[]
                            {
                                "id", "move_id", "lot_id", "product_id", "qty_done"
                            },
                                order = "create_date desc",
                                limit = 3,
                                context = new
                                {
                                    lang = "vi_VN",
                                    tz = "Asia/Ho_Chi_Minh",
                                    allowed_company_ids = new List<int> { 1 },
                                    bin_size = true,
                                    uid = uid
                                }
                            }
                        },
                        id = 100
                    };
                    content = new StringContent(
                        Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                        Encoding.UTF8,
                        "application/json"
                    );
                    response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/stock.move.line/read", content);
                    responseString = await response.Content.ReadAsStringAsync();
                    json = JObject.Parse(responseString);
                    resultArray = (JArray)json["result"];
                    try
                    {
                        var dictionary = ((JObject)resultArray[0])
                             .Properties()
                             .ToDictionary(p => p.Name, p => p.Value.ToString());
                        return dictionary;
                    }
                    catch (Exception ex)
                    {
                        return null;
                    }
                }

            }
        }

        /// <summary>
        /// Chuyền vào mã lot
        /// lấy ra danh sách stock.move.line đang tồn tại
        /// </summary>
        /// <param name="lot_name"></param>
        /// <param name="product_id"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        public async Task<Dictionary<string, string>> GetStockMoveLineByLotNameAsync(string lot_name, int product_id, List<string> stockMoveLine, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "stock.move.line",
                        method = "search_read",
                        args = new object[]
                        {
                        },
                        kwargs = new
                        {
                            domain = new object[] {
                                new object[] { "lot_id.name", "=", lot_name },
                                new object[] { "product_id", "=", product_id }
                            },
                            fields = new string[]
                            {
                                "id", "move_id", "lot_id", "product_id", "qty_done"
                            },
                            order = "create_date desc",
                            limit = 0,
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                allowed_company_ids = new List<int> { 1 },
                                bin_size = true,
                                uid = uid
                            }
                        }
                    },
                    id = 100
                };
                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/stock.move.line/read", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"GetStockMoveLineByLotNameAsync - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }

                var resultArray = (JArray)json["result"];
                try
                {
                    List<string> ids = resultArray
                                .Select(x => x["id"]?.ToString())
                                .Where(x => !string.IsNullOrEmpty(x))
                                .ToList();

                    object[] move_id = resultArray.Select(x => x["move_id"]).ToArray();
                    object[] lot_id = resultArray.Select(x => x["lot_id"]).ToArray();
                    object[] product_ids = resultArray.Select(x => x["product_id"]).ToArray();
                    List<string> qty_done = resultArray.Select(x => x["qty_done"]?.ToString())
                                            .Where(x => !string.IsNullOrEmpty(x))
                                            .ToList();

                    var selectedID = ids.FirstOrDefault(x => stockMoveLine.Contains(x));
                    if (!string.IsNullOrWhiteSpace(selectedID))
                    {
                        int index = ids.IndexOf(selectedID);

                        Dictionary<string, string> dictionary = new Dictionary<string, string>();
                        dictionary["id"] = selectedID;
                        dictionary["move_id"] = move_id[index].ToString();
                        dictionary["lot_id"] = lot_id[index].ToString();
                        dictionary["product_id"] = product_ids[index].ToString();
                        dictionary["qty_done"] = qty_done[index].ToString();
                        return dictionary;
                    }
                    else
                    {
                        return null;
                    }
                }
                catch (Exception ex)
                {
                    return null;
                }
            }
        }

        /// <summary>
        /// Hàm tìm kiếm mã lot để input vào lệnh sản xuất
        /// Check xem lệnh đã được nhập cho thành phẩm nào chưa
        /// </summary>
        /// <param name="lot_name"></param>
        /// <param name="product_id"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        public async Task<Dictionary<string, string>> GetUsedLotForComponemtAsync(string mo_name, string lot_name, int product_id, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "stock.move.line",
                        method = "search_read",
                        args = new object[]
                        {

                        },
                        kwargs = new
                        {
                            domain = new object[] {
                                new object[] { "lot_id.name", "=", lot_name },
                                new object[] { "reference", "ilike", mo_name },
                                new object[] { "qty_done", "!=", 0 },
                                new object[] { "product_id", "=", product_id }
                            },
                            fields = new string[]
                            {
                                "id", "move_id", "lot_id", "product_id", "qty_done", "workorder_id", "production_id", "reference"
                            },
                            order = "create_date desc",
                            limit = 3,
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                allowed_company_ids = new List<int> { 1 },
                                bin_size = true,
                                uid = uid
                            }
                        }
                    },
                    id = 100
                };

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/stock.move.line/read", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"GetUsedLotForComponemtAsync - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }

                var resultArray = (JArray)json["result"];

                if (resultArray.Count == 0)
                {
                    return null; // Nhiều hơn 1 kết quả, không thể xác định duy nhất
                }
                try
                {
                    var dictionary = ((JObject)resultArray[0])
                         .Properties()
                         .ToDictionary(p => p.Name, p => p.Value.ToString());
                    return dictionary;
                }
                catch (Exception ex)
                {
                    return null;
                }

            }
        }

        /// <summary>
        /// Hàm API để kiểm tra số lượng tồn kho còn lại của một mã lot.
        /// </summary>
        /// <param name="lot_name"></param>
        /// <param name="product_id"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        public async Task<double> GetLotRemainingQtyAsync(string lot_name, int product_id, string sessionId)
        {
            using (var client = new HttpClient())
            {
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");

                var payload = new
                {
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "stock.quant",
                        method = "search_read",
                        args = new object[] { },
                        kwargs = new
                        {
                            // Lọc theo Lot name, Product và chỉ lấy ở các địa điểm Nội bộ (Internal)
                            domain = new object[] {
                        new object[] { "lot_id.name", "=", lot_name },
                        new object[] { "product_id", "=", product_id },
                        new object[] { "location_id.usage", "=", "internal" }
                    },
                            fields = new string[] { "quantity", "reserved_quantity", "location_id" }
                        }
                    },
                    id = DateTime.Now.Ticks
                };

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/stock.quant/search_read", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"GetLotRemainingQtyAsync - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }

                if (json["result"] == null) return 0;

                var results = (JArray)json["result"];

                // Cộng dồn tồn kho nếu Lot này nằm ở nhiều vị trí (bin) khác nhau
                double totalQty = 0;
                foreach (var item in results)
                {
                    totalQty += item["quantity"]?.Value<double>() ?? 0;
                }

                return totalQty;
            }
        }

        /// <summary>
        /// Hàm xử lý tiêu hao nguyên vật liệu theo BOM trong Odoo.
        /// </summary>
        /// <param name="productionOrderInfo"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <param name="qty_producing"></param>
        /// <returns></returns>
        /// <exception cref="Exception"></exception>
        public async Task<List<Dictionary<string, object>>> GetStockMoveByIDAsync(int[] move_ids, int company_id, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    id = 369,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        args = new object[]
                        {
                            move_ids,
                            new string[]
                            {
                                "product_id","location_id","product_uom","propagate_cancel","price_unit","company_id",
                                "product_uom_category_id","name","allowed_operation_ids","unit_factor","date_deadline","date",
                                "additional","picking_type_id","has_tracking","operation_id","is_done","bom_line_id","sequence",
                                "warehouse_id","is_locked","move_lines_count","location_dest_id","state","should_consume_qty",
                                "product_uom_qty","product_type","product_qty","reserved_availability","forecast_expected_date",
                                "forecast_availability","quantity_done","component_standard_consumption_id","manual_consumption",
                                "show_details_visible","lot_ids","group_id","move_line_ids"
                            }
                        },
                        model = "stock.move",
                        method = "read",
                        kwargs = new
                        {
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { company_id }
                            }
                        }
                    }
                };
                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/stock.move/read", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"GetStockMoveByIDAsync - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }

                var resultArray = (JArray)json["result"];

                try
                {
                    List<Dictionary<string, object>> dictionarys = new List<Dictionary<string, object>>();
                    for(var i =0; i < resultArray.Count; i++)
                    {
                        var dictionary = ((JObject)resultArray[i])
                         .Properties()
                         .ToDictionary(p => p.Name, p => (object)p.Value);

                        dictionarys.Add(dictionary);
                    }
                    

                    return dictionarys;
                }
                catch (Exception ex)
                {
                    return null;
                }
            }
        }

        /// <summary>
        /// Hàm xử lý tiêu hao nguyên vật liệu theo BOM trong Odoo.
        /// </summary>
        /// <param name="productionOrderInfo"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <param name="qty_producing"></param>
        /// <returns></returns>
        /// <exception cref="Exception"></exception>
        public async Task<Dictionary<string, object>> SaveSerialStockMoveAsync(Dictionary<string, string> stockMoveInfo, object[] move_line_ids, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                var arrMoveID = JsonConvert.DeserializeObject<object[]>(stockMoveInfo["move_id"].ToString());
                var id = Convert.ToInt32(arrMoveID[0]);

                var arrLocationID = JsonConvert.DeserializeObject<object[]>(stockMoveInfo["location_id"].ToString());
                var location_id = Convert.ToInt32(arrLocationID[0]);

                var arrLocationDestID = JsonConvert.DeserializeObject<object[]>(stockMoveInfo["location_dest_id"].ToString());
                var location_dest_id = Convert.ToInt32(arrLocationDestID[0]);

                var arrWarehouseID = JsonConvert.DeserializeObject<object[]>(stockMoveInfo["warehouse_id"].ToString());
                var warehouse_id = Convert.ToInt32(arrWarehouseID[0]);

                var arrPickingTypeID = JsonConvert.DeserializeObject<object[]>(stockMoveInfo["picking_type_id"].ToString());
                var picking_type_id = Convert.ToInt32(arrPickingTypeID[0]);

                var arrCompanyID = JsonConvert.DeserializeObject<object[]>(stockMoveInfo["company_id"].ToString());
                var company_id = Convert.ToInt32(arrCompanyID[0]);

                var mo_id = Convert.ToInt32(stockMoveInfo["mo_id"].ToString());

                string update_date = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");



                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");

                // Gửi request tiêu thụ nguyên vật liệu
                var payload = new
                {
                    id = 669,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        args = new object[]
                        {
                            new object[] { id },
                            new
                            {
                                move_line_ids = move_line_ids
                            }
                        },
                        model = "stock.move",
                        method = "write",
                        kwargs = new
                        {
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { company_id },
                                default_product_uom_qty = 0,
                                active_model = "stock.move",
                                active_id = id,
                                active_ids = new int[] { id },
                                default_date = update_date,
                                default_date_deadline = update_date,
                                default_location_id = location_id,
                                default_location_dest_id = location_dest_id,
                                default_warehouse_id = warehouse_id,
                                default_state = "draft",
                                default_raw_material_production_id = mo_id,
                                default_picking_type_id = picking_type_id,
                                default_company_id = company_id,
                                show_owner = true,
                                show_lots_m2o = true,
                                show_lots_text = false,
                                show_source_location = true,
                                show_destination_location = false,
                                show_package = true,
                                show_reserved_quantity = true,
                                force_manual_consumption = true,
                                active_mo_id = mo_id
                            }
                        }
                    }
                };

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/stock.move/write", content);
                var responseString = await response.Content.ReadAsStringAsync();
                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"SaveSerialStockMoveAsync - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }
                return json.ToObject<Dictionary<string, object>>();
            }
        }

        /// <summary>
        /// Hàm xử lý tiêu hao nguyên vật liệu theo BOM trong Odoo.
        /// </summary>
        /// <param name="productionOrderInfo"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <param name="qty_producing"></param>
        /// <returns></returns>
        /// <exception cref="Exception"></exception>
        public async Task<Dictionary<string, object>> ConsumeMaterialsByBOMAsync(Dictionary<string, string> productionOrderInfo, int uid, string sessionId, int qty_producing)
        {
            using (var client = new HttpClient())
            {

                var str_move_ids = productionOrderInfo["move_raw_ids"].Replace("[\r\n  ", "").Replace("\r\n  ", "").Replace("\r\n]", "").Split(",");
                var move_ids = Array.ConvertAll(str_move_ids, int.Parse);
                var move_raw_ids = move_ids
                    .Select(id => new object[] { 4, id, false })
                    .ToArray();

                //Lấy product_id
                var arrProductID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["product_id"]);
                var product_id = Convert.ToInt32(arrProductID[0]);

                //Lấy product_tmpl_id
                var arrProductTmplID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["product_tmpl_id"]);
                var product_tmpl_id = Convert.ToInt32(arrProductTmplID[0]);

                //Lấy company_id
                var arrCompanyID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["company_id"]);
                var company_id = Convert.ToInt32(arrCompanyID[0]);

                //Lấy bom_id
                var arrBomID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["bom_id"]);
                var bom_id = Convert.ToInt32(arrBomID[0]);

                //Lấy product_uom_category_id
                var arrProductUomCatID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["product_uom_category_id"]);
                var product_uom_category_id = Convert.ToInt32(arrProductUomCatID[0]);

                //Lấy product_uom_id
                var arrProductUomID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["product_uom_id"]);
                var product_uom_id = Convert.ToInt32(arrProductUomID[0]);

                //Lấy move_finished_ids
                var arrMoveFinishedID = productionOrderInfo["move_finished_ids"].Replace("[\r\n  ", "").Replace("\r\n  ", "").Replace("\r\n]", "").Split(",");
                var arr_move_finished_ids = Array.ConvertAll(arrMoveFinishedID, int.Parse);
                var move_finished_ids = arr_move_finished_ids
                    .Select(id => new object[] { 4, id, false })
                    .ToArray();

                //Lấy production_location_id
                var arrProductLocID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["production_location_id"]);
                var production_location_id = Convert.ToInt32(arrProductLocID[0]);

                //Lấy picking_type_id
                var arrPickingTypeID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["picking_type_id"]);
                var picking_type_id = Convert.ToInt32(arrPickingTypeID[0]);

                //Lấy location_src_id
                var arrLocSrcID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["location_src_id"]);
                var location_src_id = Convert.ToInt32(arrLocSrcID[0]);

                //Lấy warehouse_id
                var arrWarehouseID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["warehouse_id"]);
                var warehouse_id = Convert.ToInt32(arrWarehouseID[0]);

                //Lấy location_dest_id
                var arrLocDescID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["location_dest_id"]);
                var location_dest_id = Convert.ToInt32(arrLocDescID[0]);

                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");

                // Gửi request tiêu thụ nguyên vật liệu
                var payload = new
                {
                    id = 127,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        args = new object[]
                        {
                            new int[] { int.Parse(productionOrderInfo["id"]) }, // ID

                            // Object thông tin chi tiết
                            new
                            {
                                id = int.Parse(productionOrderInfo["id"]),
                                confirm_cancel = bool.Parse(productionOrderInfo["confirm_cancel"]),
                                show_lock = bool.Parse(productionOrderInfo["show_lock"]),
                                move_byproduct_ids = new object[] { },
                                state = productionOrderInfo["state"],
                                show_serial_mass_produce = bool.Parse(productionOrderInfo["show_serial_mass_produce"]),
                                check_ids = new object[] { },
                                check_todo = bool.Parse(productionOrderInfo["check_todo"]),
                                reservation_state = productionOrderInfo["reservation_state"],
                                date_planned_finished = productionOrderInfo["date_planned_finished"],
                                is_locked = bool.Parse(productionOrderInfo["is_locked"]),
                                qty_produced = int.Parse(productionOrderInfo["qty_produced"]),
                                unreserve_visible = bool.Parse(productionOrderInfo["unreserve_visible"]),
                                reserve_visible = bool.Parse(productionOrderInfo["reserve_visible"]),
                                consumption = productionOrderInfo["consumption"],
                                is_planned = bool.Parse(productionOrderInfo["is_planned"]),
                                show_allocation = bool.Parse(productionOrderInfo["show_allocation"]),
                                workorder_ids = new object[] { },
                                eco_count = int.Parse(productionOrderInfo["eco_count"]),
                                scrap_count = int.Parse(productionOrderInfo["scrap_count"]),
                                delivery_count = int.Parse(productionOrderInfo["delivery_count"]),
                                alert_count = int.Parse(productionOrderInfo["alert_count"]),
                                package_count = int.Parse(productionOrderInfo["package_count"]),
                                account_moves_count = int.Parse(productionOrderInfo["account_moves_count"]),
                                maintenance_count = int.Parse(productionOrderInfo["maintenance_count"]),
                                document_count = int.Parse(productionOrderInfo["document_count"]),
                                overview_progress = decimal.Parse(productionOrderInfo["overview_progress"]),
                                priority = int.Parse(productionOrderInfo["priority"]),
                                name = productionOrderInfo["name"],
                                use_create_components_lots = bool.Parse(productionOrderInfo["use_create_components_lots"]),
                                show_lot_ids = bool.Parse(productionOrderInfo["show_lot_ids"]),
                                product_tracking = productionOrderInfo["product_tracking"],
                                show_valuation = bool.Parse(productionOrderInfo["show_valuation"]),
                                product_id = product_id,
                                product_tmpl_id = product_tmpl_id,
                                forecasted_issue = bool.Parse(productionOrderInfo["forecasted_issue"]),
                                company_id = company_id,
                                product_description_variants = productionOrderInfo["product_description_variants"],
                                bom_id = bom_id,
                                qty_producing = qty_producing,
                                product_qty = int.Parse(productionOrderInfo["product_qty"]),
                                product_uom_category_id = product_uom_category_id,
                                product_uom_id = product_uom_id,
                                product_packaging_id = bool.Parse(productionOrderInfo["product_packaging_id"]),
                                lot_producing_id = bool.Parse(productionOrderInfo["lot_producing_id"]),
                                date_planned_start = productionOrderInfo["date_planned_start"],
                                delay_alert_date = bool.Parse(productionOrderInfo["delay_alert_date"]),
                                json_popover = bool.Parse(productionOrderInfo["json_popover"]),
                                components_availability_state = productionOrderInfo["components_availability_state"],
                                components_availability = productionOrderInfo["components_availability"],
                                show_final_lots = bool.Parse(productionOrderInfo["show_final_lots"]),
                                production_location_id = production_location_id,
                                move_finished_ids = move_finished_ids,
                                move_raw_ids = move_raw_ids, //danh sách consume
                                picking_type_id = picking_type_id,
                                location_src_id = location_src_id,
                                warehouse_id = warehouse_id,
                                location_dest_id = location_dest_id,
                                origin = productionOrderInfo["origin"],
                                date_deadline = productionOrderInfo["date_deadline"]
                            },

                            // Key onchange
                            "qty_producing",

                            // Object mapping key-value onchange
                            new Dictionary<string, object>
                            {
                                { "confirm_cancel", "" },
                                { "show_lock", "" },
                                { "move_byproduct_ids", "" },
                                { "state", "1" },
                                { "check_ids", "1" },
                                { "reservation_state", "1" },
                                { "date_planned_finished", "1" },
                                { "is_locked", "1" },
                                { "qty_produced", "1" },
                                { "is_planned", "1" },
                                { "workorder_ids", "1" },
                                { "workorder_ids.production_state", "1" },
                                { "workorder_ids.qty_producing", "1" },
                                { "priority", "1" },
                                { "product_id", "1" },
                                { "company_id", "1" },
                                { "bom_id", "1" },
                                { "qty_producing", "1" },
                                { "product_qty", "1" },
                                { "product_uom_id", "1" },
                                { "date_planned_start", "1" },
                                { "move_finished_ids", "1" },
                                { "move_finished_ids.product_id", "1" },
                                { "move_finished_ids.product_uom_qty", "1" },
                                { "move_finished_ids.product_uom", "1" },
                                { "move_finished_ids.operation_id", "1" },
                                { "move_finished_ids.date_deadline", "1" },
                                { "move_finished_ids.picking_type_id", "1" },
                                { "move_finished_ids.location_id", "1" },
                                { "move_finished_ids.group_id", "1" },
                                { "move_finished_ids.state", "1" },
                                { "move_finished_ids.quantity_done", "1" },
                                { "move_finished_ids.product_packaging_id", "1" },
                                { "move_raw_ids", "1" },
                                { "move_raw_ids.product_id", "1" },
                                { "move_raw_ids.location_id", "1" },
                                { "move_raw_ids.product_uom", "1" },
                                { "move_raw_ids.date_deadline", "1" },
                                { "move_raw_ids.date", "1" },
                                { "move_raw_ids.picking_type_id", "1" },
                                { "move_raw_ids.has_tracking", "1" },
                                { "move_raw_ids.operation_id", "1" },
                                { "move_raw_ids.state", "1" },
                                { "move_raw_ids.product_uom_qty", "1" },
                                { "move_raw_ids.product_qty", "1" },
                                { "move_raw_ids.reserved_availability", "1" },
                                { "move_raw_ids.forecast_expected_date", "1" },
                                { "move_raw_ids.forecast_availability", "1" },
                                { "move_raw_ids.quantity_done", "1" },
                                { "move_raw_ids.lot_ids", "1" },
                                { "move_raw_ids.group_id", "1" },
                                { "picking_type_id", "1" },
                                { "location_src_id", "1" },
                                { "location_dest_id", "1" }
                            }
                        },
                        model = "mrp.production",
                        method = "onchange",
                        kwargs = new
                        {
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { 1 },
                                default_company_id = 1
                            }
                        }
                    }
                };
                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/mrp.production/onchange", content);
                var responseString = await response.Content.ReadAsStringAsync();
                var json = JObject.Parse(responseString);
                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"ConsumeMaterialsByBOMAsync - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }
                return json.ToObject<Dictionary<string, object>>();
            }
        }

        /// <summary>
        /// Hàm xử lý tiêu hao nguyên vật liệu theo BOM trong Odoo.
        /// Được viết 1 cách linh động hơn
        /// </summary>
        /// <param name="productionOrderInfo"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <param name="qty_producing"></param>
        /// <returns></returns>
        /// <exception cref="Exception"></exception>
        public async Task<Dictionary<string, object>> ConsumeMaterialsByBOMAsyncv1(Dictionary<string, string> productionOrderInfo, int uid, string sessionId, 
                int qty_producing, int lot_id = 0)
        {
            using (var client = new HttpClient())
            {

                var str_move_ids = productionOrderInfo["move_raw_ids"].Replace("[\r\n  ", "").Replace("\r\n  ", "").Replace("\r\n]", "").Replace("[", "").Replace("]", "").Split(",");
                object[] move_raw_ids = new object[] { };
                if (str_move_ids.Where(x => !string.IsNullOrWhiteSpace(x)).Count() > 0)
                {
                    // Chuyển đổi chuỗi ID thành mảng object
                    move_raw_ids = Array.ConvertAll(str_move_ids, int.Parse)
                        .Select(id => new object[] { 4, id, false })
                        .ToArray();
                }

                var str_check_ids = productionOrderInfo["check_ids"].Replace("[\r\n  ", "").Replace("\r\n  ", "").Replace("\r\n]", "").Replace("[", "").Replace("]", "").Split(",");
                object[] check_ids = new object[] { };
                if (str_check_ids.Where(x => !string.IsNullOrWhiteSpace(x)).Count() > 0)
                {
                    // Chuyển đổi chuỗi ID thành mảng object
                    check_ids = Array.ConvertAll(str_check_ids, int.Parse)
                    .Select(id => new object[] { 4, id, false })
                    .ToArray();
                }
                
                var str_workorder_ids = productionOrderInfo["workorder_ids"].Replace("[\r\n  ", "").Replace("\r\n  ", "").Replace("\r\n]", "").Replace("[", "").Replace("]", "").Split(",");
                object[] workorder_ids = new object[] { };
                if (str_workorder_ids.Where(x => !string.IsNullOrWhiteSpace(x)).Count() > 0)
                {
                    // Chuyển đổi chuỗi ID thành mảng object
                    workorder_ids = Array.ConvertAll(str_workorder_ids, int.Parse)
                        .Select(id => new object[] { 4, id, false })
                        .ToArray();
                }

                //Lấy product_id
                var arrProductID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["product_id"]);
                var product_id = Convert.ToInt32(arrProductID[0]);

                //Lấy product_tmpl_id
                var arrProductTmplID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["product_tmpl_id"]);
                var product_tmpl_id = Convert.ToInt32(arrProductTmplID[0]);

                //Lấy company_id
                var arrCompanyID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["company_id"]);
                var company_id = Convert.ToInt32(arrCompanyID[0]);

                //Lấy bom_id
                var arrBomID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["bom_id"]);
                var bom_id = Convert.ToInt32(arrBomID[0]);

                //Lấy product_uom_category_id
                var arrProductUomCatID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["product_uom_category_id"]);
                var product_uom_category_id = Convert.ToInt32(arrProductUomCatID[0]);

                //Lấy product_uom_id
                var arrProductUomID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["product_uom_id"]);
                var product_uom_id = Convert.ToInt32(arrProductUomID[0]);

                //Lấy move_finished_ids
                var arrMoveFinishedID = productionOrderInfo["move_finished_ids"].Replace("[\r\n  ", "").Replace("\r\n  ", "").Replace("\r\n]", "").Replace("[", "").Replace("]", "").Split(",");
                object[] move_finished_ids = new object[] { };
                if(arrMoveFinishedID.Where(x => !string.IsNullOrWhiteSpace(x)).Count() > 0)
                {
                    // Chuyển đổi chuỗi ID thành mảng object
                    move_finished_ids = Array.ConvertAll(arrMoveFinishedID, int.Parse)
                        .Select(id => new object[] { 4, id, false })
                        .ToArray();
                }

                //Lấy production_location_id
                var arrProductLocID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["production_location_id"]);
                var production_location_id = Convert.ToInt32(arrProductLocID[0]);

                //Lấy picking_type_id
                var arrPickingTypeID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["picking_type_id"]);
                var picking_type_id = Convert.ToInt32(arrPickingTypeID[0]);

                //Lấy location_src_id
                var arrLocSrcID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["location_src_id"]);
                var location_src_id = Convert.ToInt32(arrLocSrcID[0]);

                //Lấy warehouse_id
                var arrWarehouseID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["warehouse_id"]);
                var warehouse_id = Convert.ToInt32(arrWarehouseID[0]);

                //Lấy location_dest_id
                var arrLocDescID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["location_dest_id"]);
                var location_dest_id = Convert.ToInt32(arrLocDescID[0]);

                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");

                // Gửi request tiêu thụ nguyên vật liệu
                var payload = new
                {
                    id = 127,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        args = new object[]
                        {
                            new int[] { int.Parse(productionOrderInfo["id"]) }, // ID

                            // Object thông tin chi tiết
                            new
                            {
                                id = (object)productionOrderInfo["id"],
                                confirm_cancel = (object)productionOrderInfo["confirm_cancel"],
                                show_lock = (object)productionOrderInfo["show_lock"],
                                move_byproduct_ids = new object[] { },
                                state = (object)productionOrderInfo["state"],
                                show_serial_mass_produce = (productionOrderInfo["product_tracking"] == "serial") ? "False" :"True",
                                check_ids = check_ids,
                                check_todo = (object)productionOrderInfo["check_todo"],
                                reservation_state = (object)productionOrderInfo["reservation_state"],
                                date_planned_finished = (productionOrderInfo["date_planned_finished"] == "False") ? false :(object) productionOrderInfo["date_planned_finished"],
                                is_locked = (object)productionOrderInfo["is_locked"],
                                qty_produced = (object)productionOrderInfo["qty_produced"],
                                unreserve_visible = (object)productionOrderInfo["unreserve_visible"],
                                reserve_visible = (object)productionOrderInfo["reserve_visible"],
                                consumption = (object)productionOrderInfo["consumption"],
                                is_planned = (object)productionOrderInfo["is_planned"],
                                show_allocation = (object)productionOrderInfo["show_allocation"],
                                workorder_ids = workorder_ids,
                                eco_count = (object)productionOrderInfo["eco_count"],
                                scrap_count = (object)productionOrderInfo["scrap_count"],
                                delivery_count = (object)productionOrderInfo["delivery_count"],
                                alert_count = (object)productionOrderInfo["alert_count"],
                                package_count = (object)productionOrderInfo["package_count"],
                                account_moves_count = (object)productionOrderInfo["account_moves_count"],
                                maintenance_count = (object)productionOrderInfo["maintenance_count"],
                                document_count = (object)productionOrderInfo["document_count"],
                                overview_progress = (object)productionOrderInfo["overview_progress"],
                                priority = (object)productionOrderInfo["priority"],
                                name = (object)productionOrderInfo["name"],
                                use_create_components_lots = (object)productionOrderInfo["use_create_components_lots"],
                                show_lot_ids = (object)productionOrderInfo["show_lot_ids"],
                                product_tracking = (object)productionOrderInfo["product_tracking"],
                                show_valuation = (object)productionOrderInfo["show_valuation"],
                                product_id = product_id,
                                product_tmpl_id = product_tmpl_id,
                                forecasted_issue = (object)productionOrderInfo["forecasted_issue"],
                                company_id = company_id,
                                product_description_variants = (object)productionOrderInfo["product_description_variants"],
                                bom_id = bom_id,
                                qty_producing = qty_producing,
                                product_qty = (object)productionOrderInfo["product_qty"],
                                product_uom_category_id = product_uom_category_id,
                                product_uom_id = product_uom_id,
                                product_packaging_id = (object)productionOrderInfo["product_packaging_id"],
                                lot_producing_id = (lot_id == 0) ? false : (object)lot_id,
                                date_planned_start = (productionOrderInfo["date_planned_start"] == "False") ? false :(object) productionOrderInfo["date_planned_start"],
                                delay_alert_date = (productionOrderInfo["delay_alert_date"] == "False") ? false : (object)productionOrderInfo["delay_alert_date"],
                                json_popover = (object)productionOrderInfo["json_popover"],
                                components_availability_state = (object)productionOrderInfo["components_availability_state"],
                                components_availability = (object)productionOrderInfo["components_availability"],
                                show_final_lots = (object)productionOrderInfo["show_final_lots"],
                                production_location_id = production_location_id,
                                move_finished_ids = move_finished_ids,
                                move_raw_ids = move_raw_ids, //danh sách consume
                                picking_type_id = picking_type_id,
                                location_src_id = location_src_id,
                                warehouse_id = warehouse_id,
                                location_dest_id = location_dest_id,
                                origin = (object)productionOrderInfo["origin"],
                                date_deadline = (productionOrderInfo["date_deadline"] == "False") ? false : (object)productionOrderInfo["date_deadline"]
                            },

                            // Key onchange
                            "qty_producing",

                            // Object mapping key-value onchange
                            new Dictionary<string, object>
                            {
                                { "confirm_cancel", "" },
                                { "show_lock", "" },
                                { "move_byproduct_ids", "" },
                                { "state", "1" },
                                {"show_serial_mass_produce", "" },
                                { "check_ids", "1" },
                                { "check_todo", "" },
                                { "reservation_state", "1" },
                                { "date_planned_finished", "1" },
                                { "is_locked", "1" },
                                { "qty_produced", "1" },
                                { "is_planned", "1" },
                                { "workorder_ids", "1" },
                                { "workorder_ids.consumption", "" },
                                { "workorder_ids.company_id", "" },
                                { "workorder_ids.is_produced", "" },
                                { "workorder_ids.is_user_working", "" },
                                { "workorder_ids.product_uom_id", "" },
                                { "workorder_ids.production_state", "" },
                                { "workorder_ids.production_bom_id", "" },
                                { "workorder_ids.qty_producing", "1" },
                                { "workorder_ids.time_ids", "1" },
                                { "workorder_ids.working_state", "" },
                                { "workorder_ids.operation_id", "1" },
                                { "workorder_ids.name", "" },
                                { "workorder_ids.workcenter_id", "1" },
                                { "workorder_ids.product_id", "" },
                                { "workorder_ids.qty_remaining", "" },
                                { "workorder_ids.qty_produced", "1" },
                                { "workorder_ids.finished_lot_id", "1" },
                                { "workorder_ids.date_planned_start", "1" },
                                { "workorder_ids.date_planned_finished", "1" },
                                { "workorder_ids.date_start", "" },
                                { "workorder_ids.date_finished", "" },
                                { "workorder_ids.duration_expected", "1" },
                                { "workorder_ids.duration", "" },
                                { "workorder_ids.state", "1" },
                                { "workorder_ids.check_ids", "1" },
                                { "workorder_ids.check_todo", "" },
                                { "workorder_ids.show_json_popover", "" },
                                { "workorder_ids.json_popover", "" },
                                { "eco_count", "1" },
                                { "scrap_count", "1" },
                                { "delivery_count", "1" },
                                { "alert_count", "1" },
                                { "package_count", "1" },
                                { "account_moves_count", "1" },
                                { "maintenance_count", "1" },
                                { "document_count", "1" },
                                { "overview_progress", "" },
                                { "priority", "1" },
                                { "product_id", "1" },
                                { "company_id", "1" },
                                { "bom_id", "1" },
                                { "qty_producing", "1" },
                                { "product_qty", "1" },
                                { "product_uom_id", "1" },
                                { "date_planned_start", "1" },
                                { "move_finished_ids", "1" },
                                { "move_finished_ids.product_id", "1" },
                                { "move_finished_ids.product_uom_qty", "1" },
                                { "move_finished_ids.product_uom", "1" },
                                { "move_finished_ids.operation_id", "1" },
                                { "move_finished_ids.date_deadline", "1" },
                                { "move_finished_ids.picking_type_id", "1" },
                                { "move_finished_ids.location_id", "1" },
                                { "move_finished_ids.group_id", "1" },
                                { "move_finished_ids.state", "1" },
                                { "move_finished_ids.quantity_done", "1" },
                                { "move_finished_ids.product_packaging_id", "1" },
                                { "move_raw_ids", "1" },
                                { "move_raw_ids.product_id", "1" },
                                { "move_raw_ids.location_id", "1" },
                                { "move_raw_ids.product_uom", "1" },
                                { "move_raw_ids.date_deadline", "1" },
                                { "move_raw_ids.date", "1" },
                                { "move_raw_ids.picking_type_id", "1" },
                                { "move_raw_ids.has_tracking", "1" },
                                { "move_raw_ids.operation_id", "1" },
                                { "move_raw_ids.state", "1" },
                                { "move_raw_ids.product_uom_qty", "1" },
                                { "move_raw_ids.product_qty", "1" },
                                { "move_raw_ids.reserved_availability", "1" },
                                { "move_raw_ids.forecast_expected_date", "1" },
                                { "move_raw_ids.forecast_availability", "1" },
                                { "move_raw_ids.quantity_done", "1" },
                                { "move_raw_ids.lot_ids", "1" },
                                { "move_raw_ids.group_id", "1" },
                                { "picking_type_id", "1" },
                                { "location_src_id", "1" },
                                { "location_dest_id", "1" }
                            }
                        },
                        model = "mrp.production",
                        method = "onchange",
                        kwargs = new
                        {
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { 1 },
                                default_company_id = 1
                            }
                        }
                    }
                };

                var jsonPayload = Newtonsoft.Json.JsonConvert.SerializeObject(payload);

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/mrp.production/onchange", content);
                var responseString = await response.Content.ReadAsStringAsync();
                var json = JObject.Parse(responseString);
                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"ConsumeMaterialsByBOMAsyncv1 - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }
                return json.ToObject<Dictionary<string, object>>();
            }
        }

        /// <summary>
        /// Sử lí trường hợp cảnh báo tiêu thụ và không cảnh báo tiêu thụ
        /// Nếu có thế :))))
        /// </summary>
        /// <param name="productionOrderInfo"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <param name="qty_producing"></param>
        /// <param name="lot_id"></param>
        /// <returns></returns>
        /// <exception cref="Exception"></exception>
        public async Task<Dictionary<string, object>> ConsumeMaterialsByBOMAsyncv2(Dictionary<string, string> productionOrderInfo, int uid, string sessionId,
                int qty_producing, int lot_id = 0, int tryCount = 0)
        {
            using (var client = new HttpClient())
            {
                var setting = new Dictionary<string, object>
                {
                    { "confirm_cancel", "" },
                    { "show_lock", "" },
                    { "move_byproduct_ids", "" },
                    { "state", "1" },
                    {"show_serial_mass_produce", "" },
                    { "check_ids", "1" },
                    { "check_todo", "" },
                    { "reservation_state", "1" },
                    { "date_planned_finished", "1" },
                    { "is_locked", "1" },
                    { "qty_produced", "1" },
                    { "is_planned", "1" },
                    { "workorder_ids", "1" },
                    { "workorder_ids.consumption", "" },
                    { "workorder_ids.company_id", "" },
                    { "workorder_ids.is_produced", "" },
                    { "workorder_ids.is_user_working", "" },
                    { "workorder_ids.product_uom_id", "" },
                    { "workorder_ids.production_state", "" },
                    { "workorder_ids.production_bom_id", "" },
                    { "workorder_ids.qty_producing", "1" },
                    { "workorder_ids.time_ids", "1" },
                    { "workorder_ids.working_state", "" },
                    { "workorder_ids.operation_id", "1" },
                    { "workorder_ids.name", "" },
                    { "workorder_ids.workcenter_id", "1" },
                    { "workorder_ids.product_id", "" },
                    { "workorder_ids.qty_remaining", "" },
                    { "workorder_ids.qty_produced", "1" },
                    { "workorder_ids.finished_lot_id", "1" },
                    { "workorder_ids.date_planned_start", "1" },
                    { "workorder_ids.date_planned_finished", "1" },
                    { "workorder_ids.date_start", "" },
                    { "workorder_ids.date_finished", "" },
                    { "workorder_ids.duration_expected", "1" },
                    { "workorder_ids.duration", "" },
                    { "workorder_ids.state", "1" },
                    { "workorder_ids.check_ids", "1" },
                    { "workorder_ids.check_todo", "" },
                    { "workorder_ids.show_json_popover", "" },
                    { "workorder_ids.json_popover", "" },
                    { "eco_count", "1" },
                    { "scrap_count", "1" },
                    { "delivery_count", "1" },
                    { "alert_count", "1" },
                    { "package_count", "1" },
                    { "account_moves_count", "1" },
                    { "maintenance_count", "1" },
                    { "document_count", "1" },
                    { "overview_progress", "" },
                    { "priority", "1" },
                    { "product_id", "1" },
                    { "company_id", "1" },
                    { "bom_id", "1" },
                    { "qty_producing", "1" },
                    { "product_qty", "1" },
                    { "product_uom_id", "1" },
                    { "date_planned_start", "1" },
                    { "move_finished_ids", "1" },
                    { "move_finished_ids.product_id", "1" },
                    { "move_finished_ids.product_uom_qty", "1" },
                    { "move_finished_ids.product_uom", "1" },
                    { "move_finished_ids.operation_id", "1" },
                    { "move_finished_ids.date_deadline", "1" },
                    { "move_finished_ids.picking_type_id", "1" },
                    { "move_finished_ids.location_id", "1" },
                    { "move_finished_ids.group_id", "1" },
                    { "move_finished_ids.state", "1" },
                    { "move_finished_ids.quantity_done", "1" },
                    { "move_finished_ids.product_packaging_id", "1" },
                    { "move_raw_ids", "1" },
                    { "move_raw_ids.product_id", "1" },
                    { "move_raw_ids.location_id", "1" },
                    { "move_raw_ids.product_uom", "1" },
                    { "move_raw_ids.date_deadline", "1" },
                    { "move_raw_ids.date", "1" },
                    { "move_raw_ids.picking_type_id", "1" },
                    { "move_raw_ids.has_tracking", "1" },
                    { "move_raw_ids.operation_id", "1" },
                    { "move_raw_ids.state", "1" },
                    { "move_raw_ids.product_uom_qty", "1" },
                    { "move_raw_ids.product_qty", "1" },
                    { "move_raw_ids.reserved_availability", "1" },
                    { "move_raw_ids.forecast_expected_date", "1" },
                    { "move_raw_ids.forecast_availability", "1" },
                    { "move_raw_ids.quantity_done", "1" },
                    { "move_raw_ids.lot_ids", "1" },
                    { "move_raw_ids.group_id", "1" },
                    { "picking_type_id", "1" },
                    { "location_src_id", "1" },
                    { "location_dest_id", "1" }
                };

                string onchangeField = "qty_producing";
                if ((productionOrderInfo["product_tracking"] == "serial" || productionOrderInfo["product_tracking"] == "lot") && (tryCount == 0 || tryCount == 2))
                {
                    productionOrderInfo["state"] = "progress";
                    onchangeField = "lot_producing_id";
                    if(productionOrderInfo["product_tracking"] == "serial")
                    {
                        qty_producing = 0;
                    }
                    setting = new Dictionary<string, object>
                    {
                        { "confirm_cancel", "" },
                        { "show_lock", "" },
                        { "move_byproduct_ids", "" },
                        { "state", "1" },
                        { "show_serial_mass_produce", "" },
                        { "check_ids", "1" },
                        { "check_todo", "" },
                        { "reservation_state", "1" },
                        { "date_planned_finished", "1" },
                        { "is_locked", "1" },
                        { "qty_produced", "1" },
                        { "is_planned", "1" },
                        { "workorder_ids", "1" },
                        { "workorder_ids.consumption", "" },
                        { "workorder_ids.company_id", "" },
                        { "workorder_ids.is_produced", "" },
                        { "workorder_ids.is_user_working", "" },
                        { "workorder_ids.product_uom_id", "" },
                        { "workorder_ids.production_state", "1" },
                        { "workorder_ids.production_bom_id", "" },
                        { "workorder_ids.qty_producing", "1" },
                        { "workorder_ids.time_ids", "1" },
                        { "workorder_ids.working_state", "" },
                        { "workorder_ids.operation_id", "1" },
                        { "workorder_ids.name", "" },
                        { "workorder_ids.workcenter_id", "1" },
                        { "workorder_ids.product_id", "" },
                        { "workorder_ids.qty_remaining", "" },
                        { "workorder_ids.qty_produced", "1" },
                        { "workorder_ids.finished_lot_id", "1" },
                        { "workorder_ids.date_planned_start", "1" },
                        { "workorder_ids.date_planned_finished", "1" },
                        { "workorder_ids.date_start", "" },
                        { "workorder_ids.date_finished", "" },
                        { "workorder_ids.duration_expected", "1" },
                        { "workorder_ids.duration", "" },
                        { "workorder_ids.state", "1" },
                        { "workorder_ids.check_ids", "1" },
                        { "workorder_ids.check_todo", "" },
                        { "workorder_ids.show_json_popover", "" },
                        { "workorder_ids.json_popover", "" },
                        { "eco_count", "" },
                        { "scrap_count", "" },
                        { "delivery_count", "" },
                        { "alert_count", "" },
                        { "package_count", "" },
                        { "account_moves_count", "" },
                        { "maintenance_count", "" },
                        { "document_count", "" },
                        { "overview_progress", "" },
                        { "priority", "1" },
                        { "name", "" },
                        { "id", "" },
                        { "use_create_components_lots", "" },
                        { "show_lot_ids", "" },
                        { "product_tracking", "" },
                        { "show_valuation", "" },
                        { "product_id", "1" },
                        { "product_tmpl_id", "" },
                        { "forecasted_issue", "" },
                        { "company_id", "1" },
                        { "product_description_variants", "" },
                        { "bom_id", "1" },
                        { "qty_producing", "1" },
                        { "product_qty", "1" },
                        { "product_uom_category_id", "" },
                        { "product_uom_id", "1" },
                        { "product_packaging_id", "1" },
                        { "lot_producing_id", "1" },
                        { "date_planned_start", "1" },
                        { "delay_alert_date", "" },
                        { "json_popover", "" },
                        { "components_availability_state", "" },
                        { "components_availability", "" },
                        { "date_deadline", "" },
                        { "show_final_lots", "" },
                        { "production_location_id", "" },
                        { "move_finished_ids", "1" },
                        { "move_finished_ids.product_id", "1" },
                        { "move_finished_ids.product_uom_qty", "1" },
                        { "move_finished_ids.product_uom", "1" },
                        { "move_finished_ids.operation_id", "1" },
                        { "move_finished_ids.byproduct_id", "" },
                        { "move_finished_ids.name", "" },
                        { "move_finished_ids.date_deadline", "1" },
                        { "move_finished_ids.picking_type_id", "1" },
                        { "move_finished_ids.location_id", "1" },
                        { "move_finished_ids.location_dest_id", "" },
                        { "move_finished_ids.company_id", "" },
                        { "move_finished_ids.warehouse_id", "" },
                        { "move_finished_ids.origin", "" },
                        { "move_finished_ids.group_id", "1" },
                        { "move_finished_ids.propagate_cancel", "" },
                        { "move_finished_ids.move_dest_ids", "" },
                        { "move_finished_ids.state", "1" },
                        { "move_finished_ids.product_uom_category_id", "" },
                        { "move_finished_ids.allowed_operation_ids", "" },
                        { "move_finished_ids.quantity_done", "1" },
                        { "move_finished_ids.product_packaging_id", "1" },
                        { "move_finished_ids.cost_share", "" },
                        { "move_raw_ids", "1" },
                        { "move_raw_ids.product_id", "1" },
                        { "move_raw_ids.location_id", "1" },
                        { "move_raw_ids.product_uom", "1" },
                        { "move_raw_ids.propagate_cancel", "" },
                        { "move_raw_ids.price_unit", "" },
                        { "move_raw_ids.company_id", "" },
                        { "move_raw_ids.product_uom_category_id", "" },
                        { "move_raw_ids.name", "" },
                        { "move_raw_ids.allowed_operation_ids", "" },
                        { "move_raw_ids.unit_factor", "" },
                        { "move_raw_ids.date_deadline", "1" },
                        { "move_raw_ids.date", "1" },
                        { "move_raw_ids.additional", "" },
                        { "move_raw_ids.picking_type_id", "1" },
                        { "move_raw_ids.has_tracking", "1" },
                        { "move_raw_ids.operation_id", "1" },
                        { "move_raw_ids.is_done", "" },
                        { "move_raw_ids.bom_line_id", "" },
                        { "move_raw_ids.sequence", "" },
                        { "move_raw_ids.warehouse_id", "" },
                        { "move_raw_ids.is_locked", "" },
                        { "move_raw_ids.move_lines_count", "" },
                        { "move_raw_ids.location_dest_id", "" },
                        { "move_raw_ids.state", "1" },
                        { "move_raw_ids.should_consume_qty", "" },
                        { "move_raw_ids.product_uom_qty", "1" },
                        { "move_raw_ids.product_type", "" },
                        { "move_raw_ids.product_qty", "1" },
                        { "move_raw_ids.reserved_availability", "1" },
                        { "move_raw_ids.forecast_expected_date", "1" },
                        { "move_raw_ids.forecast_availability", "1" },
                        { "move_raw_ids.quantity_done", "1" },
                        { "move_raw_ids.component_standard_consumption_id", "" },
                        { "move_raw_ids.manual_consumption", "" },
                        { "move_raw_ids.show_details_visible", "" },
                        { "move_raw_ids.lot_ids", "1" },
                        { "move_raw_ids.group_id", "1" },
                        { "picking_type_id", "1" },
                        { "location_src_id", "1" },
                        { "warehouse_id", "" },
                        { "location_dest_id", "1" },
                        { "origin", "" }
                    };
                }

                var str_move_ids = productionOrderInfo["move_raw_ids"].Replace("[\r\n  ", "").Replace("\r\n  ", "").Replace("\r\n]", "").Replace("[", "").Replace("]", "").Split(",");
                object[] move_raw_ids = new object[] { };
                if (str_move_ids.Where(x => !string.IsNullOrWhiteSpace(x)).Count() > 0)
                {
                    // Chuyển đổi chuỗi ID thành mảng object
                    move_raw_ids = Array.ConvertAll(str_move_ids, int.Parse)
                        .Select(id => new object[] { 4, id, false })
                        .ToArray();
                }

                var str_check_ids = productionOrderInfo["check_ids"].Replace("[\r\n  ", "").Replace("\r\n  ", "").Replace("\r\n]", "").Replace("[", "").Replace("]", "").Split(",");
                object[] check_ids = new object[] { };
                if (str_check_ids.Where(x => !string.IsNullOrWhiteSpace(x)).Count() > 0)
                {
                    // Chuyển đổi chuỗi ID thành mảng object
                    check_ids = Array.ConvertAll(str_check_ids, int.Parse)
                    .Select(id => new object[] { 4, id, false })
                    .ToArray();
                }

                var str_workorder_ids = productionOrderInfo["workorder_ids"].Replace("[\r\n  ", "").Replace("\r\n  ", "").Replace("\r\n]", "").Replace("[", "").Replace("]", "").Split(",");
                object[] workorder_ids = new object[] { };
                if (str_workorder_ids.Where(x => !string.IsNullOrWhiteSpace(x)).Count() > 0)
                {
                    // Chuyển đổi chuỗi ID thành mảng object
                    workorder_ids = Array.ConvertAll(str_workorder_ids, int.Parse)
                        .Select(id => new object[] { 4, id, false })
                        .ToArray();
                }

                //Lấy product_id
                var arrProductID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["product_id"]);
                var product_id = Convert.ToInt32(arrProductID[0]);

                //Lấy product_tmpl_id
                var arrProductTmplID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["product_tmpl_id"]);
                var product_tmpl_id = Convert.ToInt32(arrProductTmplID[0]);

                //Lấy company_id
                var arrCompanyID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["company_id"]);
                var company_id = Convert.ToInt32(arrCompanyID[0]);

                //Lấy bom_id
                var arrBomID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["bom_id"]);
                var bom_id = Convert.ToInt32(arrBomID[0]);

                //Lấy product_uom_category_id
                var arrProductUomCatID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["product_uom_category_id"]);
                var product_uom_category_id = Convert.ToInt32(arrProductUomCatID[0]);

                //Lấy product_uom_id
                var arrProductUomID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["product_uom_id"]);
                var product_uom_id = Convert.ToInt32(arrProductUomID[0]);

                //Lấy move_finished_ids
                var arrMoveFinishedID = productionOrderInfo["move_finished_ids"].Replace("[\r\n  ", "").Replace("\r\n  ", "").Replace("\r\n]", "").Replace("[", "").Replace("]", "").Split(",");
                object[] move_finished_ids = new object[] { };
                if (arrMoveFinishedID.Where(x => !string.IsNullOrWhiteSpace(x)).Count() > 0)
                {
                    // Chuyển đổi chuỗi ID thành mảng object
                    move_finished_ids = Array.ConvertAll(arrMoveFinishedID, int.Parse)
                        .Select(id => new object[] { 4, id, false })
                        .ToArray();
                }

                //Lấy production_location_id
                var arrProductLocID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["production_location_id"]);
                var production_location_id = Convert.ToInt32(arrProductLocID[0]);

                //Lấy picking_type_id
                var arrPickingTypeID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["picking_type_id"]);
                var picking_type_id = Convert.ToInt32(arrPickingTypeID[0]);

                //Lấy location_src_id
                var arrLocSrcID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["location_src_id"]);
                var location_src_id = Convert.ToInt32(arrLocSrcID[0]);

                //Lấy warehouse_id
                var arrWarehouseID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["warehouse_id"]);
                var warehouse_id = Convert.ToInt32(arrWarehouseID[0]);

                //Lấy location_dest_id
                var arrLocDescID = JsonConvert.DeserializeObject<object[]>(productionOrderInfo["location_dest_id"]);
                var location_dest_id = Convert.ToInt32(arrLocDescID[0]);

                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");

                // Gửi request tiêu thụ nguyên vật liệu
                var payload = new
                {
                    id = 81,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        args = new object[]
                        {
                            // 1️⃣ ID của MO
                            new int[] { int.Parse(productionOrderInfo["id"]) },

                            // 2️⃣ Toàn bộ thông tin chi tiết MO
                            new
                            {
                                id = (object)productionOrderInfo["id"],
                                confirm_cancel = (productionOrderInfo["confirm_cancel"] == "False") ? false : true,
                                show_lock = (productionOrderInfo["show_lock"] == "False") ? false : true,
                                move_byproduct_ids = new object[] { },
                                state = (object)productionOrderInfo["state"],
                                show_serial_mass_produce = (productionOrderInfo["product_tracking"] == "serial" || productionOrderInfo["product_tracking"] == "lot") ? false :true,
                                check_ids = check_ids,
                                check_todo = (productionOrderInfo["check_todo"] == "False") ? false : true,
                                reservation_state = (object)productionOrderInfo["reservation_state"],
                                date_planned_finished = (productionOrderInfo["date_planned_finished"] == "False") ? false :(object) productionOrderInfo["date_planned_finished"],
                                is_locked = (productionOrderInfo["is_locked"] == "False") ? false : true,
                                qty_produced = (object)productionOrderInfo["qty_produced"],
                                unreserve_visible = (productionOrderInfo["unreserve_visible"] == "False") ? false : true,
                                reserve_visible = (productionOrderInfo["reserve_visible"] == "False") ? false : true,
                                consumption = (object)productionOrderInfo["consumption"],
                                is_planned = (productionOrderInfo["is_planned"] == "False") ? false : true,
                                show_allocation = (productionOrderInfo["show_allocation"] == "False") ? false : true,
                                workorder_ids = workorder_ids,
                                eco_count = (object)productionOrderInfo["eco_count"],
                                scrap_count = (object)productionOrderInfo["scrap_count"],
                                delivery_count = (object)productionOrderInfo["delivery_count"],
                                alert_count = (object)productionOrderInfo["alert_count"],
                                package_count = (object)productionOrderInfo["package_count"],
                                account_moves_count = (object)productionOrderInfo["account_moves_count"],
                                maintenance_count = (object)productionOrderInfo["maintenance_count"],
                                document_count = (object)productionOrderInfo["document_count"],
                                overview_progress = (object)productionOrderInfo["overview_progress"],
                                priority = (object)productionOrderInfo["priority"],
                                name = (object)productionOrderInfo["name"],
                                use_create_components_lots = (productionOrderInfo["use_create_components_lots"] == "False") ? false : true,
                                show_lot_ids = (productionOrderInfo["show_lot_ids"] == "False") ? false : true,
                                product_tracking = (object)productionOrderInfo["product_tracking"],
                                show_valuation = (productionOrderInfo["show_valuation"] == "False") ? false : true,
                                product_id = product_id,
                                product_tmpl_id = product_tmpl_id,
                                forecasted_issue = (productionOrderInfo["forecasted_issue"] == "False") ? false : true,
                                company_id = company_id,
                                product_description_variants = (object)productionOrderInfo["product_description_variants"],
                                bom_id = bom_id,
                                qty_producing = qty_producing,
                                product_qty = (object)productionOrderInfo["product_qty"],
                                product_uom_category_id = product_uom_category_id,
                                product_uom_id = product_uom_id,
                                product_packaging_id = (productionOrderInfo["product_packaging_id"] == "False") ? false :(object) productionOrderInfo["product_packaging_id"],
                                lot_producing_id = (lot_id == 0 || productionOrderInfo["product_tracking"] == "lot") ? false : (object)lot_id,
                                date_planned_start = (productionOrderInfo["date_planned_start"] == "False") ? false :(object) productionOrderInfo["date_planned_start"],
                                delay_alert_date = (productionOrderInfo["delay_alert_date"] == "False") ? false : (object)productionOrderInfo["delay_alert_date"],
                                json_popover = (object)productionOrderInfo["json_popover"],
                                components_availability_state = (object)productionOrderInfo["components_availability_state"],
                                components_availability = (object)productionOrderInfo["components_availability"],
                                date_deadline = (productionOrderInfo["date_deadline"] == "False") ? false : (object)productionOrderInfo["date_deadline"],
                                show_final_lots = (productionOrderInfo["show_final_lots"] == "False") ? false : true,
                                production_location_id = production_location_id,
                                move_finished_ids = move_finished_ids,
                                move_raw_ids = move_raw_ids,
                                picking_type_id = picking_type_id,
                                location_src_id = location_src_id,
                                warehouse_id = warehouse_id,
                                location_dest_id = location_dest_id,
                                origin = (object)productionOrderInfo["origin"]
                            },

                            // 3️⃣ Field onchange
                            onchangeField,
                            setting
                            // 4️⃣ Mapping onchange fields
                            
                        },
                        model = "mrp.production",
                        method = "onchange",
                        kwargs = new
                        {
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = 2,
                                allowed_company_ids = new int[] { 1 },
                                active_model = "mrp.production",
                                force_skip_consumption = true,
                                button_mark_done_production_ids = (object?)null,
                                //active_id = 88703,
                                //active_ids = new int[] { 88703 },
                                skip_backorder = false,
                                mo_ids_to_backorder = (object?)null,
                                default_product_id = product_id,
                                default_company_id = 1
                            }
                        }
                    }
                };

                var jsonPayload = Newtonsoft.Json.JsonConvert.SerializeObject(payload);

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/mrp.production/onchange", content);
                var responseString = await response.Content.ReadAsStringAsync();
                var json = JObject.Parse(responseString);
                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"ConsumeMaterialsByBOMAsyncv2 - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }
                return json.ToObject<Dictionary<string, object>>();
            }
        }

        /// <summary>
        /// Hàm API để đọc thông tin sản xuất bằng mã productID từ Odoo.
        /// </summary>
        /// <param name="productionId"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        public async Task<Dictionary<string, object>> SaveProductionOrderAsync(int id, int qty_producing, object[] move_raw_ids, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    id = 58,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        args = new object[]
                        {
                            new int[] { id }, // ID của mrp.production
                            new
                            {
                                qty_producing = qty_producing,
                                move_raw_ids = move_raw_ids
                            }
                        },
                        model = "mrp.production",
                        method = "write",
                        kwargs = new
                        {
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { 1 },
                                default_company_id = 1
                            }
                        }
                    }
                };


                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/mrp.production/write", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"SaveProductionOrderAsync - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }
                return json.ToObject<Dictionary<string, object>>();
            }
        }

        /// <summary>
        /// Hàm API để đọc thông tin sản xuất bằng mã productID từ Odoo.
        /// </summary>
        /// <param name="productionId"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        public async Task<Dictionary<string, object>> SaveProductionOrderAsyncv1(int id, int lot_producing_id, int qty_producing, object[] move_raw_ids, object[] workorder_ids, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");

                var data = new Dictionary<string, object>
                {
                    { "qty_producing", qty_producing },
                    { "move_raw_ids", move_raw_ids }
                };

                if (lot_producing_id != 0)
                {
                    data["lot_producing_id"] = lot_producing_id;

                    data["workorder_ids"] = workorder_ids;
                }

                var payload = new
                {
                    id = 58,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        args = new object[]
                        {
                            new int[] { id }, // ID của mrp.production
                            data
                        },
                        model = "mrp.production",
                        method = "write",
                        kwargs = new
                        {
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { 1 },
                                default_company_id = 1
                            }
                        }
                    }
                };


                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/mrp.production/write", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"SaveProductionOrderAsyncv1 - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }
                return json.ToObject<Dictionary<string, object>>();
            }
        }

        /// <summary>
        /// Hàm API để đọc thông tin sản xuất bằng mã productID từ Odoo.
        /// </summary>
        /// <param name="productionId"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        public async Task<Dictionary<string, object>> MarkDoneProductionOrderAsync(int id, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    id = 138,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        args = new object[]
                        {
                            new int[] { id } // ID của mrp.production
                        },
                        kwargs = new
                        {
                            context = new
                            {
                                default_company_id = 1,
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { 1 },
                                produce_all = true
                            }
                        },
                        method = "button_mark_done", // sửa key "method " -> "method"
                        model = "mrp.production"
                    }
                };


                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_button", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"MarkDoneProductionOrderAsync - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }
                return json.ToObject<Dictionary<string, object>>();
            }
        }

        /// <summary>
        /// Hàm make done mới trả về dạng dynamic để dễ dang thao tác
        /// </summary>
        /// <param name="id"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        /// <exception cref="Exception"></exception>
        public async Task<dynamic> MarkDoneProductionOrderAsyncV1(int id, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    id = 138,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        args = new object[]
                        {
                            new int[] { id } // ID của mrp.production
                        },
                        kwargs = new
                        {
                            context = new
                            {
                                default_company_id = 1,
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { 1 },
                                produce_all = true
                            }
                        },
                        method = "button_mark_done", // sửa key "method " -> "method"
                        model = "mrp.production"
                    }
                };


                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_button", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"MarkDoneProductionOrderAsync - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }
                var obj = JsonConvert.DeserializeObject<dynamic>(responseString);
                return obj;
            }
        }

        /// <summary>
        /// Hàm API để tạo bản ghi mrp.consumption.warning từ kết quả trả về của hàm MarkDone
        /// </summary>
        /// <param name="markDoneResult"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        /// <exception cref="Exception"></exception>
        public async Task<int> CreateConsumptionWarningAsync(dynamic markDoneResult, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                int requestId = new Random().Next(1, 100000);

                // Lấy context từ kết quả dynamic của hàm MarkDone
                var context = markDoneResult?.result?.context;
                if (context == null)
                {
                    throw new Exception("Không tìm thấy context trong kết quả trả về của hàm MarkDone.");
                }

                // Lấy productionId từ button_mark_done_production_ids
                int productionId = (int)context.button_mark_done_production_ids[0];

                // Lấy danh sách warning lines từ default_mrp_consumption_warning_line_ids
                var rawLines = context.default_mrp_consumption_warning_line_ids;
                var formattedLines = new List<object>();

                if (rawLines != null)
                {
                    foreach (var line in rawLines)
                    {
                        // Mối dòng line có dạng: [0, 0, { ... }]
                        var lineData = line[2];
                        if (lineData != null)
                        {
                            // Tạo ID ảo dạng virtual_xxxxxx theo đúng định dạng Odoo yêu cầu
                            string virtualId = $"virtual_{Guid.NewGuid().ToString("N").Substring(0, 6)}";
                            formattedLines.Add(new object[] { 0, virtualId, lineData });
                        }
                    }
                }

                // Đóng gói Payload theo đúng mẫu Postman
                var payload = new
                {
                    id = requestId,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "mrp.consumption.warning",
                        method = "create",
                        args = new object[]
                        {
                    new
                    {
                        mrp_production_ids = new object[] { new object[] { 6, false, new int[] { productionId } } },
                        mrp_consumption_warning_line_ids = formattedLines
                    }
                        },
                        kwargs = new
                        {
                            context = context
                        }
                    }
                };

                var content = new StringContent(
                    JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/mrp.consumption.warning/create", content);
                var responseString = await response.Content.ReadAsStringAsync();

                dynamic json = JsonConvert.DeserializeObject<dynamic>(responseString);

                if (json.error != null)
                {
                    string errMessage = json.error.data?.message?.ToString() ?? json.error.message?.ToString();
                    throw new Exception($"CreateConsumptionWarning Error: {errMessage}");
                }

                // Trả về ID của bản ghi warning vừa được tạo (kiểu int)
                return (int)json.result;
            }
        }

        /// <summary>
        /// Hàm API để xác nhận bản ghi mrp.consumption.warning từ kết quả trả về của hàm MarkDone
        /// </summary>
        /// <param name="warningId"></param>
        /// <param name="markDoneResult"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        /// <exception cref="Exception"></exception>
        public async Task<dynamic> ConfirmConsumptionWarningAsync(int warningId, dynamic markDoneResult, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                int requestId = new Random().Next(1, 100000);

                // Lấy lại context từ kết quả MarkDone ban đầu truyền sang
                var context = markDoneResult?.result?.context;
                if (context == null)
                {
                    throw new Exception("Không tìm thấy context để xác nhận Consumption Warning.");
                }

                // Dựng Payload gọi button action_confirm trên model mrp.consumption.warning
                var payload = new
                {
                    id = requestId,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "mrp.consumption.warning",
                        method = "action_confirm",
                        args = new object[]
                        {
                    new int[] { warningId } // Truyền ID bản ghi warning vừa tạo vào đây
                        },
                        kwargs = new
                        {
                            context = context
                        }
                    }
                };

                var content = new StringContent(
                    JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );

                // Gọi qua endpoint call_button tương tự như lúc bấm MarkDone
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_button", content);
                var responseString = await response.Content.ReadAsStringAsync();

                dynamic json = JsonConvert.DeserializeObject<dynamic>(responseString);

                if (json.error != null)
                {
                    string errMessage = json.error.data?.message?.ToString() ?? json.error.message?.ToString();
                    throw new Exception($"ConfirmConsumptionWarning Error: {errMessage}");
                }

                // Trả về kết quả (có thể là true hoặc tiếp tục là một Client Action như Backorder vừa rồi)
                return json;
            }
        }

        /// <summary>
        /// Hàm API để tạo bản ghi mrp.production.backorder từ kết quả trả về của hàm MarkDone hoặc ConfirmWarning
        /// </summary>
        /// <param name="previousResult"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        /// <exception cref="Exception"></exception>
        public async Task<int> CreateProductionBackorderAsync(dynamic previousResult, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                int requestId = new Random().Next(1, 100000);

                // Lấy context trả về từ bước ngay trước đó (có thể là result của markDone hoặc confirmWarning)
                var context = previousResult?.result?.context;
                if (context == null)
                {
                    throw new Exception("Không tìm thấy context trong kết quả trả về từ Odoo.");
                }

                // Lấy danh sách backorder lines từ context
                var rawLines = context.default_mrp_production_backorder_line_ids;
                var formattedLines = new List<object>();

                if (rawLines != null)
                {
                    foreach (var line in rawLines)
                    {
                        // Cấu trúc line từ context: [0, 0, { "mrp_production_id": ..., "to_backorder": true }]
                        var lineData = line[2];
                        if (lineData != null)
                        {
                            string virtualId = $"virtual_{Guid.NewGuid().ToString("N").Substring(0, 6)}";
                            formattedLines.Add(new object[] { 0, virtualId, lineData });
                        }
                    }
                }

                // Dựng Payload khớp 100% với Postman bạn vừa test thành công
                var payload = new
                {
                    id = requestId,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "mrp.production.backorder",
                        method = "create",
                        args = new object[]
                        {
                    new
                    {
                        mrp_production_backorder_line_ids = formattedLines
                    }
                        },
                        kwargs = new
                        {
                            context = context // Giữ nguyên toàn bộ context linh hoạt của Odoo
                        }
                    }
                };

                var content = new StringContent(
                    JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/mrp.production.backorder/create", content);
                var responseString = await response.Content.ReadAsStringAsync();

                dynamic json = JsonConvert.DeserializeObject<dynamic>(responseString);

                if (json.error != null)
                {
                    string errMessage = json.error.data?.message?.ToString() ?? json.error.message?.ToString();
                    throw new Exception($"CreateProductionBackorder Error: {errMessage}");
                }

                // Trả về ID của bản ghi backorder vừa tạo (ví dụ: 681907)
                return (int)json.result;
            }
        }

        /// <summary>
        /// Hàm API để xác nhận bản ghi mrp.production.backorder từ kết quả trả về của hàm CreateProductionBackorder
        /// </summary>
        /// <param name="backorderId"></param>
        /// <param name="previousResult"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        /// <exception cref="Exception"></exception>
        public async Task<dynamic> ConfirmProductionBackorderAsync(int backorderId, dynamic previousResult, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                int requestId = new Random().Next(1, 100000);

                var context = previousResult?.result?.context;

                var payload = new
                {
                    id = requestId,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "mrp.production.backorder",
                        method = "action_backorder", // Gọi nút Xác nhận tạo Backorder
                        args = new object[]
                        {
                    new int[] { backorderId } // ID 681907
                        },
                        kwargs = new
                        {
                            context = context
                        }
                    }
                };

                var content = new StringContent(
                    JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_button", content);
                var responseString = await response.Content.ReadAsStringAsync();

                dynamic json = JsonConvert.DeserializeObject<dynamic>(responseString);

                if (json.error != null)
                {
                    string errMessage = json.error.data?.message?.ToString() ?? json.error.message?.ToString();
                    throw new Exception($"ConfirmProductionBackorder Error: {errMessage}");
                }

                return json;
            }
        }

        /// <summary>
        /// Hàm API để xử lý backorder trong Odoo.
        /// </summary>
        /// <param name="id"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        /// <exception cref="Exception"></exception>
        public async Task<Dictionary<string, object>> BackOrderOnchange(int id, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    id = 142,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        args = new object[]
                        {
                            new object[] { }, // args[0] = mảng trống
                            new { },          // args[1] = object trống
                            new object[] { }, // args[2] = mảng trống
                            // args[3] = object mapping onchange fields
                            new Dictionary<string, object>
                            {
                                { "show_backorder_lines", "" },
                                { "mrp_production_backorder_line_ids", "1" },
                                { "mrp_production_backorder_line_ids.mrp_production_id", "" },
                                { "mrp_production_backorder_line_ids.to_backorder", "" }
                            }
                        },
                        model = "mrp.production.backorder",
                        method = "onchange",
                        kwargs = new
                        {
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { 1 },
                                active_model = "mrp.production",
                                active_id = id,
                                active_ids = new int[] { id },
                                default_company_id = 1,
                                force_skip_consumption = true,
                                button_mark_done_production_ids = new int[] { id },
                                default_mrp_production_ids = new int[] { id },
                                default_mrp_production_backorder_line_ids = new object[]
                                {
                                    new object[]
                                    {
                                        0,
                                        0,
                                        new
                                        {
                                            mrp_production_id = id,
                                            to_backorder = true
                                        }
                                    }
                                }
                            }
                        }
                    }
                };
                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/mrp.production.backorder/onchange", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"BackOrderOnchange - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }
                return json.ToObject<Dictionary<string, object>>();
            }
        }

        /// <summary>
        /// Hàm API để xử lý tạo backorder trong Odoo.
        /// </summary>
        /// <param name="id"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        /// <exception cref="Exception"></exception>
        public async Task<int> BackOrderCreate(int id, int uid, string sessionId, int lot_id = 0)
        {
            using (var client = new HttpClient())
            {
                string @virtual = "virtual_6"; // Giá trị này có thể thay đổi tùy theo yêu cầu của bạn
                if (lot_id != 0)
                {
                    @virtual = "virtual_4";
                }
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    id = 147,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        args = new object[]
                        {
                            new
                            {
                                mrp_production_backorder_line_ids = new object[]
                                {
                                    new object[]
                                    {
                                        0,
                                        @virtual,
                                        new
                                        {
                                            mrp_production_id = id,
                                            to_backorder = true
                                        }
                                    }
                                }
                            }
                        },
                        model = "mrp.production.backorder",
                        method = "create",
                        kwargs = new
                        {
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { 1 },
                                active_model = "mrp.production",
                                active_id = id,
                                active_ids = new int[] { id },
                                default_company_id = 1,
                                force_skip_consumption = true,
                                button_mark_done_production_ids = new int[] { id },
                                default_mrp_production_ids = new int[] { id },
                                default_mrp_production_backorder_line_ids = new object[]
                                {
                                    new object[]
                                    {
                                        0,
                                        0,
                                        new
                                        {
                                            mrp_production_id = id,
                                            to_backorder = true
                                        }
                                    }
                                }
                            }
                        }
                    }
                };
                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/mrp.production.backorder/create", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"BackOrderCreate - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }

                var backorder_id = int.Parse(json["result"].ToString());
                return backorder_id;
            }
        }

        /// <summary>
        /// Hàm API để xử lý tạo backorder trong Odoo.
        /// </summary>
        /// <param name="id"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        /// <exception cref="Exception"></exception>
        public async Task<Dictionary<string, object>> BackOrderAction(int id, int backorder_id, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    id = 150,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        args = new object[]
                        {
                            new int[] { backorder_id } // ID của bản ghi backorder vừa tạo
                        },
                        kwargs = new
                        {
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { 1 },
                                active_model = "mrp.production",
                                active_id = id,
                                active_ids = new int[] { id },
                                default_company_id = 1,
                                force_skip_consumption = true,
                                button_mark_done_production_ids = new int[] { id },
                                default_mrp_production_ids = new int[] { id },
                                default_mrp_production_backorder_line_ids = new object[]
                                {
                                    new object[]
                                    {
                                        0,
                                        0,
                                        new
                                        {
                                            mrp_production_id = id,
                                            to_backorder = true
                                        }
                                    }
                                }
                            }
                        },
                        method = "action_backorder",
                        model = "mrp.production.backorder"
                    }
                };
                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_button", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"BackOrderAction - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }
                return json.ToObject<Dictionary<string, object>>();
            }
        }

        /// <summary>
        /// Lấy thông tin của stockMoveLine đầu tiên trong danh sách
        /// Bước thực hiện tiêu hao thành phần của lSX quản lý theo mã serial
        /// </summary>
        /// <param name="id"></param>
        /// <param name="stockMoveInfo"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        public async Task<Dictionary<string, string>> GetStockMoveLineByID(int id, int mo_id, Dictionary<string, object> stockMoveInfo, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                int move_id = int.Parse(stockMoveInfo["id"].ToString());

                var arrProductUomID = JsonConvert.DeserializeObject<object[]>(stockMoveInfo["product_uom"].ToString());
                var product_uom_id = Convert.ToInt32(arrProductUomID[0]);

                var arrProductID = JsonConvert.DeserializeObject<object[]>(stockMoveInfo["product_id"].ToString());
                var product_id = Convert.ToInt32(arrProductID[0]);

                var arrLocationID = JsonConvert.DeserializeObject<object[]>(stockMoveInfo["location_id"].ToString());
                var location_id = Convert.ToInt32(arrLocationID[0]);

                var arrLocationDestID = JsonConvert.DeserializeObject<object[]>(stockMoveInfo["location_dest_id"].ToString());
                var location_dest_id = Convert.ToInt32(arrLocationDestID[0]);

                var arrCompanyID = JsonConvert.DeserializeObject<object[]>(stockMoveInfo["company_id"].ToString());
                var company_id = Convert.ToInt32(arrCompanyID[0]);

                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");

                var payload = new
                {
                    id = 127,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        args = new object[]
                        {
                            new int[]
                            {
                                id
                            },
                            new string[]
                            {
                                "company_id","picking_id","move_id","product_uom_category_id","product_id",
                                "package_level_id","location_id","location_dest_id","package_id","result_package_id",
                                "lot_id","lot_name","can_create_equipment","reserved_uom_qty","state","is_locked",
                                "picking_code","qty_done","product_uom_id"
                            }
                        },
                        model = "stock.move.line",
                        method = "read",
                        kwargs = new
                        {
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { company_id },
                                active_model = "stock.move",
                                active_id = move_id,
                                active_ids = new int[] { move_id },
                                show_owner = true,
                                show_lots_m2o = true,
                                show_lots_text = false,
                                show_source_location = true,
                                show_destination_location = false,
                                show_package = true,
                                show_reserved_quantity = true,
                                force_manual_consumption = true,
                                active_mo_id = mo_id,
                                tree_view_ref = "stock.view_stock_move_line_operation_tree",
                                form_view_ref = "stock.view_move_line_mobile_form",
                                default_product_uom_id = product_uom_id,
                                //default_picking_id = false,
                                default_move_id = move_id,
                                default_product_id = product_id,
                                default_location_id = location_id,
                                default_location_dest_id = location_dest_id,
                                default_company_id = company_id
                            }
                        }
                    }
                };

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/stock.move.line/read", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"BackOrderCreate - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }

                var resultArray = (JArray)json["result"];

                try
                {
                    var dictionary = ((JObject)resultArray[0])
                         .Properties()
                         .ToDictionary(p => p.Name, p => p.Value.ToString());

                    return dictionary;
                }
                catch (Exception ex)
                {
                    return null;
                }
            }
        }

        public async Task<int> GetLotInfo(string lot_name, int mo_id, Dictionary<string, object> stockMoveInfo, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                var arrProductID = JsonConvert.DeserializeObject<object[]>(stockMoveInfo["product_id"].ToString());
                var product_id = Convert.ToInt32(arrProductID[0]);

                var arrCompanyID = JsonConvert.DeserializeObject<object[]>(stockMoveInfo["company_id"].ToString());
                var company_id = Convert.ToInt32(arrCompanyID[0]);

                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");

                var payload = new
                {
                    id = 130,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "stock.lot",
                        method = "name_search",
                        args = new object[] { },
                        kwargs = new
                        {
                            name = lot_name,
                            @operator = "ilike",
                            args = new object[]
                            {
                                "&",
                                new object[] { "product_id", "=", product_id },
                                new object[] { "company_id", "=", company_id }
                            },
                            limit = 8,
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { company_id },
                                active_mo_id = mo_id,
                                //active_picking_id = false,
                                default_company_id = company_id,
                                default_product_id = product_id
                            }
                        }
                    }
                };

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/stock.lot/name_search", content);
                var responseString = await response.Content.ReadAsStringAsync();
                var json = await response.Content.ReadAsStringAsync();

                var jsonString = JObject.Parse(responseString);

                if (jsonString["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"GetLotInfo - {jsonString["error"]["code"].ToString()} - {jsonString["error"]["message"].ToString()} - {jsonString["error"]["data"].ToString()}");
                }

                //var resultArray = (JArray)json["result"];
                try
                {
                    dynamic data = JsonConvert.DeserializeObject(json);
                    int lotId = data.result[0][0];
                    string lotName = data.result[0][1];

                    return lotId;
                }
                catch (Exception ex)
                {
                    return 0;
                }
            }
        }


        /// <summary>
        /// Check lot có ở trong kho không trc khi tiêu thụ
        /// </summary>
        /// <param name="lot_name"></param>
        /// <param name="mo_id"></param>
        /// <param name="stockMoveInfo"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        public async Task<int> GetLotInfoInWarehoure(string lot_name, int product_id, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {

                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");

                var payload = new
                {
                    id = 130,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "stock.lot",
                        method = "name_search",
                        args = new object[] { },
                        kwargs = new
                        {
                            name = lot_name,
                            @operator = "ilike",
                            args = new object[]
                            {
                                "&",
                                new object[] { "product_id", "=", product_id }
                            },
                            limit = 8,
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                //active_picking_id = false,
                                default_product_id = product_id
                            }
                        }
                    }
                };

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/stock.lot/name_search", content);
                var responseString = await response.Content.ReadAsStringAsync();
                var json = await response.Content.ReadAsStringAsync();

                var jsonString = JObject.Parse(responseString);

                if (jsonString["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"GetLotInfoInWarehoure - {jsonString["error"]["code"].ToString()} - {jsonString["error"]["message"].ToString()} - {jsonString["error"]["data"].ToString()}");
                }

                //var resultArray = (JArray)json["result"];
                try
                {
                    dynamic data = JsonConvert.DeserializeObject(json);
                    int lotId = data.result[0][0];
                    string lotName = data.result[0][1];

                    return lotId;
                }
                catch (Exception ex)
                {
                    return 0;
                }
            }
        }

        /// <summary>
        /// Trong trường hợp không giữ phần
        /// tạo 1 stockmoveline mới để tiêu hao
        /// Gán lot id vào stockmoveline mới tạo
        /// và gán stockmoveline mới vào move_id của stockmove
        /// </summary>
        /// <param name="mo_id"></param>
        /// <param name="stockMoveInfo"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        public async Task<Dictionary<string, object>> CreateLotComponentForMO(int lot_id, int mo_id, Dictionary<string, object> stockMoveInfo, int uid, string sessionId, decimal qty_done = 1)
        {
            using (var client = new HttpClient())
            {
                var id = Convert.ToInt32(stockMoveInfo["id"].ToString());

                var arrLocationID = JsonConvert.DeserializeObject<object[]>(stockMoveInfo["location_id"].ToString());
                var location_id = Convert.ToInt32(arrLocationID[0]);

                var arrLocationDestID = JsonConvert.DeserializeObject<object[]>(stockMoveInfo["location_dest_id"].ToString());
                var location_dest_id = Convert.ToInt32(arrLocationDestID[0]);

                var arrProductID = JsonConvert.DeserializeObject<object[]>(stockMoveInfo["product_id"].ToString());
                var product_id = Convert.ToInt32(arrProductID[0]);

                var arrWarehouseID = JsonConvert.DeserializeObject<object[]>(stockMoveInfo["warehouse_id"].ToString());
                var warehouse_id = Convert.ToInt32(arrWarehouseID[0]);

                var arrPickingTypeID = JsonConvert.DeserializeObject<object[]>(stockMoveInfo["picking_type_id"].ToString());
                var picking_type_id = Convert.ToInt32(arrPickingTypeID[0]);

                var arrProductUomID = JsonConvert.DeserializeObject<object[]>(stockMoveInfo["product_uom"].ToString());
                var product_uom_id = Convert.ToInt32(arrProductUomID[0]);

                var arrCompanyID = JsonConvert.DeserializeObject<object[]>(stockMoveInfo["company_id"].ToString());
                var company_id = Convert.ToInt32(arrCompanyID[0]);

                string update_date = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");

                var payload = new
                {
                    id = 349,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        args = new object[]
                        {
                            new int[] { id }, // danh sách id của stock.move cần ghi
                            new
                            {
                                move_line_ids = new object[]
                                {
                                    new object[]
                                    {
                                        0, "virtual_3", // flag tạo bản ghi mới
                                        new
                                        {
                                            company_id = company_id,
                                            picking_id = (int?)null,
                                            move_id = id,
                                            product_id = product_id,
                                            package_level_id = (int?)null,
                                            location_id = location_id,
                                            location_dest_id = location_dest_id,
                                            package_id = (int?)null,
                                            result_package_id = (int?)null,
                                            lot_id = lot_id,
                                            lot_name = (string?)null,
                                            can_create_equipment = false,
                                            qty_done = qty_done,
                                            product_uom_id = product_uom_id
                                        }
                                    }
                                }
                            }
                        },
                        model = "stock.move",
                        method = "write",
                        kwargs = new
                        {
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { company_id },
                                default_product_uom_qty = 0,
                                active_model = "stock.move",
                                active_id = id,
                                active_ids = new int[] { id },
                                default_date = update_date,
                                default_date_deadline = update_date,
                                default_location_id = location_id,
                                default_location_dest_id = location_dest_id,
                                default_warehouse_id = warehouse_id,
                                default_state = "draft",
                                default_raw_material_production_id = mo_id,
                                default_picking_type_id = picking_type_id,
                                default_company_id = company_id,
                                show_owner = true,
                                show_lots_m2o = true,
                                show_lots_text = false,
                                show_source_location = true,
                                show_destination_location = false,
                                show_package = true,
                                show_reserved_quantity = true,
                                force_manual_consumption = true,
                                active_mo_id = mo_id
                            }
                        }
                    }
                };

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/stock.move/write", content);
                var responseString = await response.Content.ReadAsStringAsync();
                var json = JObject.Parse(responseString);
                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"CreateLotComponentForMO - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }
                return json.ToObject<Dictionary<string, object>>();
            }
        }
        #endregion

        #region BOM và sản phẩm
        /// <summary>
        /// Hàm API để tạo mới sản phẩm trong Odoo.
        /// </summary>
        /// <param name="ItemCode"></param>
        /// <param name="DisplayName"></param>
        /// <param name="id"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        /// <exception cref="Exception"></exception>
        public async Task<int> CreateProductTemplate(string ItemCode, string DisplayName, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    id = 160,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        args = new object[]
                        {
                            new
                            {
                                service_type = "manual",
                                type = "product",
                                tracking = "none",
                                priority = "0",
                                name = DisplayName,
                                sale_ok = true,
                                purchase_ok = true,
                                active = true,
                                detailed_type = "product",
                                invoice_policy = "order",
                                service_policy = "ordered_prepaid",
                                service_tracking = "no",
                                expense_policy = "no",
                                uom_id = 27,
                                uom_po_id = 27,
                                list_price = 1,
                                standard_price = 0,
                                categ_id = 1,
                                default_code = ItemCode,
                                recurring_sale_price = 1,
                                period_uom = "daily",
                                responsible_id = 2,
                                weight = 0,
                                volume = 0,
                                produce_delay = 0,
                                days_to_prepare_mo = 0,
                                sale_delay = 0,
                                property_stock_production = 15,
                                property_stock_inventory = 14,

                                taxes_id = new object[]
                                {
                                    new object[] { 6, false, new int[] { 4 } }
                                },

                                supplier_taxes_id = new object[]
                                {
                                    new object[] { 6, false, new int[] { 1 } }
                                },

                                route_ids = new object[]
                                {
                                    new object[] { 6, false, new int[] { 7, 5, 1 } }
                                },

                                seller_ids = new object[]
                                {
                                    new object[]
                                    {
                                        0,
                                        "virtual_7",
                                        new
                                        {
                                            sequence = 1,
                                            partner_id = 478,
                                            company_id = 1,
                                            min_qty = 0,
                                            price = 0,
                                            currency_id = 24,
                                            delay = 1
                                        }
                                    }
                                }
                            }
                        },
                        kwargs = new
                        {
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { 1 },
                                default_company_id = 1
                            }
                        },
                        method = "create",
                        model = "product.template"
                    }
                };

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/product.template/create", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"CreateProductTemplate - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }

                //var json = JObject.Parse(responseString);
                //if (json["error"] != null)
                //{
                //    throw new Exception(json["error"]["message"].ToString());
                //}
                //return json.ToObject<Dictionary<string, object>>();

                var obj = JsonConvert.DeserializeObject<dynamic>(responseString);
                try
                {
                    int createID = obj.result;
                    return createID;
                }
                catch
                {
                    return 0;
                }

            }
        }

        /// <summary>
        /// Kiếm tra tồn tại sản phẩm theo mã hàng
        /// </summary>
        /// <param name="itemCode"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        /// <exception cref="Exception"></exception>
        public async Task<int> SearchProductTemplate(string itemCode, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    id = 135,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "product.template",
                        method = "web_search_read",
                        args = new object[] { },   // rỗng
                        kwargs = new
                        {
                            limit = 80,
                            offset = 0,
                            order = "",
                            count_limit = 81,
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { 1 },
                                bin_size = true,
                                default_categ_id = 1,
                                default_detailed_type = "product"
                            },

                            domain = new object[]
                            {
                                "&",
                                new object[] { "categ_id", "=", 1 },
                                "&",
                                new object[] { "type", "in", new string[] { "consu", "product" } },
                                "|", "|", "|",
                                new object[] { "default_code", "ilike", itemCode },
                                new object[] { "product_variant_ids.default_code", "ilike", itemCode },
                                new object[] { "name", "ilike", itemCode },
                                new object[] { "barcode", "ilike", itemCode }
                            },

                            fields = new string[]
                            {
                                "id",
                                "product_variant_count",
                                "product_license_version_ids",
                                "product_licenses_count",
                                "currency_id",
                                "activity_state",
                                "__last_update",
                                "name",
                                "priority",
                                "default_code",
                                "list_price",
                                "qty_available",
                                "uom_id",
                                "type",
                                "show_on_hand_qty_status_button"
                            }
                        }
                    }
                };
                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/product.template/web_search_read", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"SearchProductTemplate - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }

                //var json = JObject.Parse(responseString);
                //if (json["error"] != null)
                //{
                //    throw new Exception(json["error"]["message"].ToString());
                //}
                //return json.ToObject<Dictionary<string, object>>();

                var obj = JsonConvert.DeserializeObject<dynamic>(responseString);
                try
                {
                    int id = obj.result.records[0].id;
                    return id;
                }
                catch
                {
                    return 0;
                }

            }
        }

        /// <summary>
        /// Hàm API để cập nhật sản phẩm trong Odoo.
        /// </summary>
        /// <param name="codeID"></param>
        /// <param name="ItemCode"></param>
        /// <param name="DisplayName"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        public async Task<bool> WriteProductTemplate(int codeID, string ItemCode, string DisplayName, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    id = 137,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "product.template",
                        method = "write",
                        args = new object[]
                        {
                            new int[] { codeID },     // list ID
                            new
                            {
                                default_code = ItemCode,
                                name = DisplayName
                            }
                        },
                        kwargs = new
                        {
                            context = new
                            {
                                lang = "en_US",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { 1 },
                                default_detailed_type = "product"
                            }
                        }
                    }
                };


                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/product.template/create", content);
                var responseString = await response.Content.ReadAsStringAsync();
                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"WriteProductTemplate - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }

                //if (json["error"] != null)
                //{
                //    throw new Exception(json["error"]["message"].ToString());
                //}
                //return json.ToObject<Dictionary<string, object>>();
                var obj = JsonConvert.DeserializeObject<dynamic>(responseString);
                try
                {
                    bool isUpdate = obj.result;
                    return isUpdate;
                }
                catch
                {
                    return false;
                }
            }
        }

        /// <summary>
        /// Tìm kiếm BOM theo Product Template ID
        /// </summary>
        /// <param name="product_template_id"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        public async Task<dynamic> SearchBOMByProductTemplateID(int product_template_id, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    id = 170,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "mrp.bom",
                        method = "search_read",
                        args = new object[] { },
                        kwargs = new
                        {
                            domain = new object[]
                            {
                                "&", // Phép AND cho toàn bộ điều kiện bên dưới
                                new object[] { "active", "=", true }, // Chỉ lấy BOM đang enable
                                "|",
                                new object[] { "product_tmpl_id", "=", product_template_id },
                                new object[] { "byproduct_ids.product_id.product_tmpl_id", "=", product_template_id }
                            },
                            fields = new string[]
                            {
                                "eco_count","active","company_id","product_tmpl_id","product_uom_category_id",
                                "allow_operation_dependencies","product_id","product_qty","product_uom_id",
                                "product_packaging_qty","product_packaging_id","code","type","bom_line_ids",
                                "operation_ids","ready_to_produce","version","previous_bom_id","consumption",
                                "picking_type_id","display_name", "create_date", "write_date"
                            },
                            order = "sequence asc, id desc",
                            limit = 1,
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { 1 }
                            }
                        }
                    }
                };
                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/mrp.bom/search_read", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"SearchBOMByProductTemplateID - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }

                var obj = JsonConvert.DeserializeObject<dynamic>(responseString);
                return obj;
            }
        }

        public async Task<dynamic> GetBomLinesByIdsAsync(List<int> bomLineIds, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu chi tiết các dòng BOM
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");

                var payload = new
                {
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "mrp.bom.line",
                        method = "read",
                        // Args chứa danh sách ID cần đọc và danh sách các fields cần lấy
                    args = new object[]
                    {
                        bomLineIds, // Ví dụ: [3695, 3696, 3697, 3698, 3699]
                        new string[]
                        {
                            "company_id","sequence","product_id","product_tmpl_id","attachments_count",
                            "standard_qty","loss_rate","product_qty","product_uom_category_id","parent_product_tmpl_id",
                            "product_uom_id","possible_bom_product_template_attribute_value_ids","bom_product_template_attribute_value_ids",
                            "allowed_operation_ids","operation_id","manual_consumption_readonly","manual_consumption","cost_share","bom_id",
                            "create_date", "write_date"
                        }
                        },
                        kwargs = new
                        {
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { 1 }
                            }
                        }
                    },
                    id = 56 // ID request giống trong ảnh Postman của bạn
                };

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );

                // Lưu ý: URL kết thúc bằng /read vì method gọi là read
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/mrp.bom.line/read", content);

                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"GetBomLinesByIdsAsync - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }

                var obj = JsonConvert.DeserializeObject<dynamic>(responseString);
                return obj;
            }
        }

        public async Task<dynamic> InsertBOM(BOMDataRequest bOMData, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                var bomLineIds = bOMData.Items
                    .Select(x => new object[]
                    {
                        0,
                        0,
                        new
                        {
                            sequence = 1,
                            product_id = x.ProductID,
                            product_qty = x.Quantity,
                            product_uom_id = x.ProductUomlID, //27
                            bom_product_template_attribute_value_ids = new object[]
                            {
                                new object[] { 6, 0, new int[] { } }
                            },
                            operation_id = false,
                            manual_consumption = false,
                            cost_share = 0
                        }
                    })
                    .ToArray();

                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    id = 200,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "mrp.bom",
                        method = "create",
                        args = new object[]
                        {
                            new
                            {
                                active = true,
                                company_id = 1,
                                product_tmpl_id = bOMData.ProductTempID,
                                allow_operation_dependencies = false,
                                product_id = false,
                                product_qty = bOMData.Quantity,
                                product_uom_id = bOMData.ProductUomlID,
                                code = false,
                                type = "normal",
                                bom_line_ids = bomLineIds,
                                operation_ids = new object[] { },
                                ready_to_produce = "all_available",
                                consumption = "warning",
                                picking_type_id = false
                            }
                        },
                        kwargs = new
                        {
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { 1 }
                            }
                        }
                    }
                };
                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/mrp.bom/create", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"InsertBOM - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }

                var obj = JsonConvert.DeserializeObject<dynamic>(responseString);
                return obj;
            }
        }

        public async Task<dynamic> SearhProductItem(string itemCode, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    id = 180,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "product.product",
                        method = "search_read",
                        args = new object[] { },
                        kwargs = new
                        {
                            domain = new object[]
                            {
                                new object[] { "default_code", "=", itemCode }
                            },
                            fields = new string[]
                            {
                                "id", "name", "default_code", "product_tmpl_id"
                            },
                            limit = 1,
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { 1 }
                            }
                        }
                    }
                };
                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/product.product/search_read", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"SearhProductItem - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }

                var obj = JsonConvert.DeserializeObject<dynamic>(responseString);
                return obj;
            }
        }

        public async Task<dynamic> SearhProductItemByID(int id, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    id = 180,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "product.product",
                        method = "search_read",
                        args = new object[] { },
                        kwargs = new
                        {
                            domain = new object[]
                            {
                                new object[] { "id", "=", id }
                            },
                            fields = new string[]
                            {
                                "id", "name", "default_code", "product_tmpl_id"
                            },
                            limit = 1,
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { 1 }
                            }
                        }
                    }
                };
                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/product.product/search_read", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"SearhProductItem - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }

                var obj = JsonConvert.DeserializeObject<dynamic>(responseString);
                return obj;
            }
        }

        public async Task<dynamic> GetProgressByName(string name, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");

                var payload = new
                {
                    id = 167,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "mrp.production.progress",
                        method = "search_read",
                        args = new object[] { },
                        kwargs = new
                        {
                            domain = new object[]
                            {
                        new object[] { "name", "=", name }
                            },
                            fields = new string[]
                            {
                                "state", "date_planned_finished", "qty_produced", "priority",
                                "name", "id", "forecasted_issue", "product_id", "bom_id",
                                "company_id", "progress", "product_qty", "product_uom_id",
                                "date_planned_start", "date_deadline", "display_name"
                            },
                            limit = 1,
                            context = new
                            {
                                lang = "en_US",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { 1 }
                            }
                        }
                    }
                };

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/mrp.production.progress/search_read", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    throw new Exception($"GetProgressByName - {json["error"]["code"]?.ToString()} - {json["error"]["message"]?.ToString()} - {json["error"]["data"]?.ToString()}");
                }

                var obj = JsonConvert.DeserializeObject<dynamic>(responseString);
                return obj;
            }
        }

        public async Task<dynamic> GetSaleOrderByName(string name, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");

                var payload = new
                {
                    id = 197,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "sale.order",
                        method = "search_read",
                        args = new object[] { },
                        kwargs = new
                        {
                            domain = new object[]
                            {
                        new object[] { "name", "=", name }
                            },
                            fields = new string[]
                            {
                                "name", "x_ERP_PO", "x_ERP_Deadline_Shipment", "x_LotID", "order_line"
                            },
                            limit = 1,
                            context = new
                            {
                                lang = "en_US",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { 1 }
                            }
                        }
                    }
                };

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/sale.order/search_read", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    throw new Exception($"GetSaleOrderByName - {json["error"]["code"]?.ToString()} - {json["error"]["message"]?.ToString()} - {json["error"]["data"]?.ToString()}");
                }

                var obj = JsonConvert.DeserializeObject<dynamic>(responseString);
                return obj;
            }
        }

        public async Task<dynamic> GetSaleOrderLinesByIds(int[] ids, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");

                var payload = new
                {
                    id = 198,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "sale.order.line",
                        method = "read",
                        args = new object[]
                        {
                            ids, // Mảng danh sách ID truyền vào [1618, 1619, ...]
                            new string[]
                            {
                                "product_id"
                            }
                        },
                        kwargs = new
                        {
                            context = new
                            {
                                lang = "en_US",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { 1 }
                            }
                        }
                    }
                };

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/sale.order.line/read", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    throw new Exception($"GetSaleOrderLinesByIds - {json["error"]["code"]?.ToString()} - {json["error"]["message"]?.ToString()} - {json["error"]["data"]?.ToString()}");
                }

                var obj = JsonConvert.DeserializeObject<dynamic>(responseString);
                return obj;
            }
        }

        public async Task<dynamic> SearhProductTemp(int id, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    id = 180,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "product.template",
                        method = "search_read",
                        args = new object[] { },
                        kwargs = new
                        {
                            domain = new object[]
                            {
                                new object[] { "id", "=", id }
                            },
                            fields = new string[]
                            {
                                "id", "name", "default_code", "uom_id"
                            },
                            limit = 1,
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { 1 }
                            }
                        }
                    }
                };
                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/product.template/search_read", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"SearhProductTemp - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }

                var obj = JsonConvert.DeserializeObject<dynamic>(responseString);
                return obj;
            }
        }
        #endregion

        #region Nhân viên

        /// <summary>
        /// Lấy ra danh sách mã nhân viên
        /// </summary>
        /// <returns></returns>
        public async Task<List<Dictionary<string, string>>> GetEmployeeCategory(int uid, string sessionId)
        {
            List<Dictionary<string, string>> dictionaries = new List<Dictionary<string, string>>();
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    jsonrpc = "2.0",
                    method = "call",
                    id = 101,
                    @params = new
                    {
                        model = "hr.employee.category",
                        method = "search_read",
                        args = new object[]
                        {
                            new object[] { }, // domain rỗng => lấy tất cả
                            new string[] { "id", "display_name" }
                        },
                        kwargs = new
                        {
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { 1 }
                            }
                        }
                    }
                };

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/hr.employee.category/search_read", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"GetEmployeeCategory - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }

                var resultArray = (JArray)json["result"];
                foreach (var item in resultArray)
                {
                    var dictionary = ((JObject)item)
                     .Properties()
                     .ToDictionary(p => p.Name, p => p.Value.ToString());
                    dictionaries.Add(dictionary);
                }

                return dictionaries;
            }
        }

        /// <summary>
        /// Lấy ra danh sách nhân viên
        /// </summary>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        public async Task<List<Dictionary<string, string>>> GetEmployeeInfomation(int uid, string sessionId)
        {
            List<Dictionary<string, string>> dictionaries = new List<Dictionary<string, string>>();
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    id = 11,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "hr.employee",
                        method = "web_search_read",
                        args = new object[] { },
                        kwargs = new
                        {
                            limit = 0,
                            offset = 0,
                            order = "",
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = 2,
                                allowed_company_ids = new int[] { 1 },
                                bin_size = true,
                                chat_icon = true
                            },
                            count_limit = 10001,
                            domain = new object[] { },
                            fields = new string[]
                            {
                                "id", "name", "work_phone", "work_email", "job_title", "category_ids"
                            }
                        }
                    }
                };

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/hr.employee.category/search_read", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"GetEmployeeInfomation - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }

                var resultArray = (JArray)json["result"]["records"];
                foreach (var item in resultArray)
                {
                    var dictionary = ((JObject)item)
                     .Properties()
                     .ToDictionary(p => p.Name, p => p.Value.ToString());
                    dictionaries.Add(dictionary);
                }

                return dictionaries;
            }
        }

        /// <summary>
        /// Hàm API để đọc thông tin sản phẩm bằng mã sản phẩm từ Odoo.
        /// </summary>
        /// <param name="defaultCode"></param>
        /// <param name="uid"></param>
        /// <param name="sessionId"></param>
        /// <returns></returns>
        /// <exception cref="Exception"></exception>
        public async Task<Dictionary<string, string>> GetProductItemByCode(string defaultCode, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                // Gửi request đọc dữ liệu
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    id = 1,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "product.template",
                        method = "search_read",
                        args = new object[] { },
                        kwargs = new
                        {
                            domain = new object[]
                            {
                                new object[] { "default_code", "=", defaultCode }  // tìm theo default_code
                            },
                            fields = new string[]
                            {
                                "id","name","default_code","x_quantity_per_code"
                            },
                            limit = 1,
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = 2,
                                allowed_company_ids = new int[] { 1 },
                                bin_size = true
                            }
                        }
                    }
                };
                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/product.template/read", content);
                var responseString = await response.Content.ReadAsStringAsync();
                var json = JObject.Parse(responseString);
                if (json["error"] != null)
                {
                    //throw new Exception(json["error"]["message"].ToString());
                    throw new Exception($"GetProductItemByCode - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }
                var resultArray = (JArray)json["result"];
                var result = resultArray[0].ToObject<Dictionary<string, string>>();
                return result;
            }
        }

        #endregion


        #region Đọc dữ kiệu sản xuất
        public async Task<List<dynamic>> ReadProductionResultAsync(
            DateTime fromDate,
            DateTime toDate,
            List<int> excludeIds,
            int uid,
            string sessionId)
        {
            using (var client = new HttpClient())
            {
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");

                // Định dạng ngày tháng theo chuẩn Odoo
                string fromDateStr = fromDate.ToString("yyyy-MM-dd HH:mm:ss");
                string toDateStr = toDate.ToString("yyyy-MM-dd HH:mm:ss");

                // Xây dựng Domain Filter
                var domain = new List<object>
                {
                    new object[] { "date_finished", ">=", fromDateStr },
                    new object[] { "date_finished", "<=", toDateStr }
                };

                if (excludeIds != null && excludeIds.Count > 0)
                {
                    domain.Add(new object[] { "id", "not in", excludeIds.ToArray() });
                }

                var payload = new
                {
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "mrp.production",
                        method = "search_read",
                        args = new object[] { },
                        kwargs = new
                        {
                            domain = domain.ToArray(),
                            fields = new string[]
                            {
                                "id", "product_id", "product_uom_id", "lot_producing_id", "bom_id",
                                "name", "priority", "origin", "state", "reservation_state",
                                "consumption", "product_qty", "qty_producing", "date_planned_start",
                                "date_planned_finished", "date_deadline", "date_start", "date_finished",
                                "product_uom_qty", "x_Svn_customer_SN", "finished_move_line_ids"
                            },
                            order = "create_date desc",
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                allowed_company_ids = new List<int> { 1 },
                                bin_size = true,
                                uid = uid
                            }
                        }
                    },
                    id = 100
                };

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );

                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/mrp.production/search_read", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);

                if (json["error"] != null)
                {
                    throw new Exception($"ReadProductionResultAsync - {json["error"]["code"].ToString()} - {json["error"]["message"].ToString()} - {json["error"]["data"].ToString()}");
                }

                var resultArray = (JArray)json["result"];

                // Ép kiểu trực tiếp danh sách các phần tử JObject sang danh sách dynamic
                List<dynamic> dynamicList = resultArray.Cast<dynamic>().ToList();

                return dynamicList;
            }
        }
        #endregion

        #region Tạo lệnh sản xuất (MO) từ NetSuite WO

        /// <summary>
        /// Tìm lệnh sản xuất (mrp.production) theo x_erp_wo_number để chống tạo trùng.
        /// </summary>
        public async Task<JObject?> FindManufacturingOrderByErpWoAsync(string erpWoNumber, int companyId, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    id = 210,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "mrp.production",
                        method = "search_read",
                        args = new object[] { },
                        kwargs = new
                        {
                            domain = new object[]
                            {
                                new object[] { "x_erp_wo_number", "=", erpWoNumber },
                                new object[] { "company_id", "=", companyId }
                            },
                            fields = new string[] { "id", "name", "state", "x_erp_wo_number", "x_erp_wo_internal_id", "bom_id" },
                            order = "id asc",
                            limit = 1,
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { companyId },
                                default_company_id = companyId
                            }
                        }
                    }
                };

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/mrp.production/search_read", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);
                if (json["error"] != null)
                {
                    throw new Exception($"FindManufacturingOrderByErpWoAsync - {json["error"]["code"]} - {json["error"]["message"]} - {json["error"]["data"]}");
                }

                var resultArray = json["result"] as JArray;
                if (resultArray == null || resultArray.Count == 0)
                    return null;

                return resultArray[0] as JObject;
            }
        }

        /// <summary>
        /// Tìm biến thể sản phẩm (product.product) theo mã SKU (default_code).
        /// </summary>
        public async Task<(int productId, int productTmplId, int uomId, string displayName)?> FindProductVariantByCodeAsync(string itemCode, int companyId, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    id = 211,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "product.product",
                        method = "search_read",
                        args = new object[] { },
                        kwargs = new
                        {
                            domain = new object[]
                            {
                                new object[] { "default_code", "=", itemCode },
                                new object[] { "active", "=", true }
                            },
                            fields = new string[] { "id", "product_tmpl_id", "uom_id", "display_name" },
                            limit = 1,
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { companyId },
                                default_company_id = companyId
                            }
                        }
                    }
                };

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/product.product/search_read", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);
                if (json["error"] != null)
                {
                    throw new Exception($"FindProductVariantByCodeAsync - {json["error"]["code"]} - {json["error"]["message"]} - {json["error"]["data"]}");
                }

                var resultArray = json["result"] as JArray;
                if (resultArray == null || resultArray.Count == 0)
                    return null;

                var item = (JObject)resultArray[0];
                int productId = item["id"]?.Value<int>() ?? 0;
                int productTmplId = item["product_tmpl_id"] is JArray tmplArr && tmplArr.Count > 0 ? tmplArr[0].Value<int>() : 0;
                int uomId = item["uom_id"] is JArray uomArr && uomArr.Count > 0 ? uomArr[0].Value<int>() : 0;
                string displayName = item["display_name"]?.ToString() ?? itemCode;

                if (productId == 0 || uomId == 0)
                    return null;

                return (productId, productTmplId, uomId, displayName);
            }
        }

        /// <summary>
        /// Tìm BOM đang hoạt động (mrp.bom, type = normal) cho sản phẩm.
        /// </summary>
        public async Task<int?> FindActiveBomIdAsync(int productId, int productTmplId, int companyId, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");
                var payload = new
                {
                    id = 212,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "mrp.bom",
                        method = "search_read",
                        args = new object[] { },
                        kwargs = new
                        {
                            domain = new object[]
                            {
                                "&",
                                "&",
                                new object[] { "active", "=", true },
                                new object[] { "type", "=", "normal" },
                                "&",
                                new object[] { "company_id", "in", new object[] { companyId, false } },
                                "|",
                                new object[] { "product_id", "=", productId },
                                new object[] { "product_tmpl_id", "=", productTmplId }
                            },
                            fields = new string[] { "id", "product_id", "sequence" },
                            order = "sequence asc, id desc",
                            limit = 10,
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { companyId },
                                default_company_id = companyId
                            }
                        }
                    }
                };

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/mrp.bom/search_read", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);
                if (json["error"] != null)
                {
                    throw new Exception($"FindActiveBomIdAsync - {json["error"]["code"]} - {json["error"]["message"]} - {json["error"]["data"]}");
                }

                var resultArray = json["result"] as JArray;
                if (resultArray == null || resultArray.Count == 0)
                    return null;

                // Ưu tiên BOM khớp chính xác product_id, sau đó mới đến BOM cấp template (product_id = false)
                foreach (var token in resultArray)
                {
                    if (token is JObject bom && bom["product_id"] is JArray pArr && pArr.Count > 0 && pArr[0].Value<int>() == productId)
                        return bom["id"]?.Value<int>();
                }
                foreach (var token in resultArray)
                {
                    if (token is JObject bom && (bom["product_id"] == null || bom["product_id"].Type == JTokenType.Boolean))
                        return bom["id"]?.Value<int>();
                }

                return null;
            }
        }

        /// <summary>
        /// Tạo mới mrp.production ở trạng thái Draft (không tự Confirm, để Viindoo tự lấy NVL theo BOM).
        /// </summary>
        public async Task<(int moId, string moName, string state, int? bomId)> CreateManufacturingOrderAsync(
            string erpWoNumber,
            string? erpWoInternalId,
            int productId,
            int uomId,
            decimal quantity,
            int? bomId,
            string? datePlannedStart,
            string? dateDeadline,
            string? poNumber,
            string? origin,
            int companyId,
            int uid,
            string sessionId)
        {
            using (var client = new HttpClient())
            {
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");

                var vals = new Dictionary<string, object>
                {
                    ["product_id"] = productId,
                    ["product_qty"] = quantity,
                    ["product_uom_id"] = uomId,
                    ["company_id"] = companyId,
                    ["x_erp_wo_number"] = erpWoNumber
                };

                if (!string.IsNullOrWhiteSpace(erpWoInternalId))
                    vals["x_erp_wo_internal_id"] = erpWoInternalId;
                if (bomId.HasValue && bomId.Value > 0)
                    vals["bom_id"] = bomId.Value;
                if (!string.IsNullOrWhiteSpace(datePlannedStart))
                    vals["date_planned_start"] = datePlannedStart;
                if (!string.IsNullOrWhiteSpace(dateDeadline))
                    vals["date_deadline"] = dateDeadline;
                if (!string.IsNullOrWhiteSpace(poNumber))
                    vals["x_informationpallet"] = poNumber;
                if (!string.IsNullOrWhiteSpace(origin))
                    vals["origin"] = origin;

                var createPayload = new
                {
                    id = 213,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "mrp.production",
                        method = "create",
                        args = new object[] { vals },
                        kwargs = new
                        {
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { companyId },
                                default_company_id = companyId
                            }
                        }
                    }
                };

                var createContent = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(createPayload),
                    Encoding.UTF8,
                    "application/json"
                );
                var createResponse = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/mrp.production/create", createContent);
                var createResponseString = await createResponse.Content.ReadAsStringAsync();

                var createJson = JObject.Parse(createResponseString);
                if (createJson["error"] != null)
                {
                    throw new Exception($"CreateManufacturingOrderAsync (create) - {createJson["error"]["code"]} - {createJson["error"]["message"]} - {createJson["error"]["data"]}");
                }

                int moId = createJson["result"]?.Value<int>() ?? 0;
                if (moId <= 0)
                {
                    throw new Exception($"CreateManufacturingOrderAsync - Không nhận được ID lệnh sản xuất mới từ Viindoo: {createResponseString}");
                }

                // Đọc lại thông tin lệnh vừa tạo để lấy mã MO tự sinh (VD: NM/MO/06982)
                var readPayload = new
                {
                    id = 214,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "mrp.production",
                        method = "read",
                        args = new object[] { new int[] { moId }, new string[] { "id", "name", "state", "bom_id" } },
                        kwargs = new
                        {
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { companyId },
                                default_company_id = companyId
                            }
                        }
                    }
                };

                var readContent = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(readPayload),
                    Encoding.UTF8,
                    "application/json"
                );
                var readResponse = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/mrp.production/read", readContent);
                var readResponseString = await readResponse.Content.ReadAsStringAsync();

                var readJson = JObject.Parse(readResponseString);
                if (readJson["error"] != null)
                {
                    return (moId, string.Empty, "draft", bomId);
                }

                var readArr = readJson["result"] as JArray;
                if (readArr == null || readArr.Count == 0)
                {
                    return (moId, string.Empty, "draft", bomId);
                }

                var moObj = (JObject)readArr[0];
                string moName = moObj["name"]?.ToString() ?? string.Empty;
                string state = moObj["state"]?.ToString() ?? "draft";
                int? createdBomId = moObj["bom_id"] is JArray bArr && bArr.Count > 0 ? bArr[0].Value<int>() : bomId;

                return (moId, moName, state, createdBomId);
            }
        }

        /// <summary>
        /// Xác nhận lệnh sản xuất (draft -> confirmed) trên Viindoo qua mrp.production/action_confirm.
        /// </summary>
        public async Task<(int moId, string moName, string state)> ConfirmManufacturingOrderAsync(int moId, int companyId, int uid, string sessionId)
        {
            using (var client = new HttpClient())
            {
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");

                var confirmPayload = new
                {
                    id = 215,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "mrp.production",
                        method = "action_confirm",
                        args = new object[] { new int[] { moId } },
                        kwargs = new
                        {
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { companyId },
                                default_company_id = companyId
                            }
                        }
                    }
                };

                var confirmContent = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(confirmPayload),
                    Encoding.UTF8,
                    "application/json"
                );
                var confirmResponse = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/mrp.production/action_confirm", confirmContent);
                var confirmResponseString = await confirmResponse.Content.ReadAsStringAsync();

                var confirmJson = JObject.Parse(confirmResponseString);
                if (confirmJson["error"] != null)
                {
                    throw new Exception($"ConfirmManufacturingOrderAsync - {confirmJson["error"]["code"]} - {confirmJson["error"]["message"]} - {confirmJson["error"]["data"]}");
                }

                // Đọc lại trạng thái thực tế sau khi xác nhận
                var readPayload = new
                {
                    id = 216,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "mrp.production",
                        method = "read",
                        args = new object[] { new int[] { moId }, new string[] { "id", "name", "state" } },
                        kwargs = new
                        {
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { companyId },
                                default_company_id = companyId
                            }
                        }
                    }
                };

                var readContent = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(readPayload),
                    Encoding.UTF8,
                    "application/json"
                );
                var readResponse = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/mrp.production/read", readContent);
                var readResponseString = await readResponse.Content.ReadAsStringAsync();

                var readJson = JObject.Parse(readResponseString);
                if (readJson["error"] != null)
                {
                    return (moId, string.Empty, "confirmed");
                }

                var readArr = readJson["result"] as JArray;
                if (readArr == null || readArr.Count == 0)
                {
                    return (moId, string.Empty, "confirmed");
                }

                var moObj = (JObject)readArr[0];
                return (
                    moId,
                    moObj["name"]?.ToString() ?? string.Empty,
                    moObj["state"]?.ToString() ?? "confirmed"
                );
            }
        }

        /// <summary>
        /// Lấy trạng thái MO trên Viindoo hàng loạt theo danh sách x_erp_wo_number.
        /// </summary>
        public async Task<List<JObject>> GetManufacturingOrdersByErpWosAsync(List<string> erpWoNumbers, int companyId, int uid, string sessionId)
        {
            var results = new List<JObject>();
            if (erpWoNumbers == null || erpWoNumbers.Count == 0)
                return results;

            using (var client = new HttpClient())
            {
                client.DefaultRequestHeaders.Add("Cookie", $"session_id={sessionId}");

                var payload = new
                {
                    id = 217,
                    jsonrpc = "2.0",
                    method = "call",
                    @params = new
                    {
                        model = "mrp.production",
                        method = "search_read",
                        args = new object[] { },
                        kwargs = new
                        {
                            domain = new object[]
                            {
                                new object[] { "x_erp_wo_number", "in", erpWoNumbers },
                                new object[] { "company_id", "=", companyId }
                            },
                            fields = new string[] { "id", "name", "state", "x_erp_wo_number", "x_erp_wo_internal_id", "bom_id" },
                            order = "id asc",
                            limit = 1000,
                            context = new
                            {
                                lang = "vi_VN",
                                tz = "Asia/Ho_Chi_Minh",
                                uid = uid,
                                allowed_company_ids = new int[] { companyId },
                                default_company_id = companyId
                            }
                        }
                    }
                };

                var content = new StringContent(
                    Newtonsoft.Json.JsonConvert.SerializeObject(payload),
                    Encoding.UTF8,
                    "application/json"
                );
                var response = await client.PostAsync($"{dbConfig.ServerUrl}/web/dataset/call_kw/mrp.production/search_read", content);
                var responseString = await response.Content.ReadAsStringAsync();

                var json = JObject.Parse(responseString);
                if (json["error"] != null)
                {
                    throw new Exception($"GetManufacturingOrdersByErpWosAsync - {json["error"]["code"]} - {json["error"]["message"]} - {json["error"]["data"]}");
                }

                var resultArray = json["result"] as JArray;
                if (resultArray == null)
                    return results;

                foreach (var token in resultArray)
                {
                    if (token is JObject obj)
                        results.Add(obj);
                }
                return results;
            }
        }
        #endregion
    }
}
