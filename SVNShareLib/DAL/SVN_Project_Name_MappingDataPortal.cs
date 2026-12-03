using Dapper;
using SVNShareLib.DTO;
using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Linq;
using System.Threading.Tasks;

namespace SVNShareLib.DAL
{
    public class SVN_Project_Name_MappingDataPortal
    {
        private readonly string _connectionString;

        public SVN_Project_Name_MappingDataPortal(string connectionString)
        {
            _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        }

        /// <summary>
        /// Đọc danh sách cấu hình đổi tên hiển thị Project đang kích hoạt từ bảng SVN_Project_Name_Mapping.
        /// </summary>
        public async Task<List<SVN_Project_Name_MappingUI>> ReadActiveMappings()
        {
            try
            {
                using IDbConnection connection = new SqlConnection(_connectionString);
                string sql = @"
                    SELECT Id, SourceKeyword, TargetKeyword, IsActive, Priority, Note
                    FROM dbo.SVN_Project_Name_Mapping
                    WHERE IsActive = 1
                    ORDER BY Priority DESC, LEN(SourceKeyword) DESC, Id ASC";

                var mappings = await connection.QueryAsync<SVN_Project_Name_MappingUI>(sql, commandTimeout: 1000, commandType: CommandType.Text);
                return mappings.ToList();
            }
            catch
            {
                // Trả về rỗng nếu bảng chưa được tạo hoặc có lỗi kết nối để không làm gián đoạn Dashboard
                return new List<SVN_Project_Name_MappingUI>();
            }
        }

        /// <summary>
        /// Áp dụng bảng mapping để thay thế từ khóa hiển thị (VD: Toast -> Trio) mà không làm thay đổi dữ liệu gốc.
        /// </summary>
        public static string ApplyMapping(string? input, List<SVN_Project_Name_MappingUI>? mappings)
        {
            if (string.IsNullOrEmpty(input) || mappings == null || mappings.Count == 0)
                return input ?? string.Empty;

            string result = input;
            foreach (var mapping in mappings)
            {
                if (!string.IsNullOrEmpty(mapping.SourceKeyword))
                {
                    result = result.Replace(mapping.SourceKeyword, mapping.TargetKeyword ?? string.Empty, StringComparison.OrdinalIgnoreCase);
                }
            }

            return result;
        }
    }
}
