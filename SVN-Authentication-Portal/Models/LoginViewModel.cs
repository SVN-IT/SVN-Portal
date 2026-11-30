using System.ComponentModel.DataAnnotations;

namespace SVN_Authentication_Portal.Models
{
    public class LoginViewModel
    {
        [Required(ErrorMessage = "Vui lòng chọn ứng dụng")]
        [Range(1, int.MaxValue, ErrorMessage = "Vui lòng chọn ứng dụng")]
        public int AppID { get; set; }

        public int CompanyID { get; set; } = 1;

        [Required(ErrorMessage = "Vui lòng nhập tên đăng nhập")]
        public string UserName { get; set; } = string.Empty;

        [Required(ErrorMessage = "Vui lòng nhập mật khẩu")]
        public string Pwd { get; set; } = string.Empty;

        public bool KeepLogined { get; set; }

        public List<ApplicationDto> Applications { get; set; } = new();
    }

    public class ApiResult
    {
        public bool OK { get; set; }
        public string? Message { get; set; }
        public int NumOfRow { get; set; }
        public object? Content { get; set; }
        public int ErrorNumber { get; set; }
    }

    public class ApiResult<T>
    {
        public bool OK { get; set; }
        public string? Message { get; set; }
        public T? Data { get; set; }
        public int TotalCount { get; set; }
    }

    public class ApplicationDto
    {
        public int ID { get; set; }
        public string Number { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
    }

    public class CompanyDto
    {
        public int ID { get; set; }
        public string? RegKey { get; set; }
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string? CompanyKey { get; set; }
    }

    public class CompanyApplicationDto
    {
        public int ID { get; set; }
        public int CompanyID { get; set; }
        public int AppID { get; set; }
        public string? Description { get; set; }
        public string? AppKey { get; set; }
        public string? CreatedBy { get; set; }
        public DateTime CreatedOn { get; set; }
        public string? ModifiedBy { get; set; }
        public DateTime ModifiedOn { get; set; }
    }

    public class AppObjectDto
    {
        public int ID { get; set; }
        public int AppID { get; set; }
        public string MainFunction { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string? CreatedBy { get; set; }
        public DateTime CreatedOn { get; set; }
        public string? ModifiedBy { get; set; }
        public DateTime ModifiedOn { get; set; }
    }

    public class RoleRightDto
    {
        public int ID { get; set; }
        public int RoleID { get; set; }
        public int AppObjectID { get; set; }
        public bool CanCreate { get; set; }
        public bool CanRead { get; set; }
        public bool CanUpdate { get; set; }
        public bool CanDelete { get; set; }
        public string? CreatedBy { get; set; }
        public DateTime CreatedOn { get; set; }
        public string? ModifiedBy { get; set; }
        public DateTime ModifiedOn { get; set; }
    }

    public class AppRoleDto
    {
        public int ID { get; set; }
        public int CompanyAppID { get; set; }
        public string? Number { get; set; }
        public string? Name { get; set; }
        public string? Description { get; set; }
        public bool IsStoreAdmin { get; set; }
        public List<RoleRightDto> Rights { get; set; } = new();
        public string? CreatedBy { get; set; }
        public DateTime CreatedOn { get; set; }
        public string? ModifiedBy { get; set; }
        public DateTime ModifiedOn { get; set; }
    }

    public class AppUserDto
    {
        public int ID { get; set; }
        public string UserName { get; set; } = string.Empty;
        public string UserType { get; set; } = "UserID";
        public string FullName { get; set; } = string.Empty;
        public string Pwd { get; set; } = string.Empty;
        public string PwdKey { get; set; } = string.Empty;
        public int CompanyAppID { get; set; }
        public int AppID { get; set; }
        public string? Email { get; set; }
        public string? Mobile { get; set; }
        public bool IsDeleted { get; set; }
        public int RoleID { get; set; }
        public int? ManagerID { get; set; }
        public bool IsManager { get; set; }
        public string? Department { get; set; }
        public AppRoleDto? Role { get; set; }
        public string? CreatedBy { get; set; }
        public DateTime CreatedOn { get; set; }
        public string? ModifiedBy { get; set; }
        public DateTime ModifiedOn { get; set; }
    }

    public class ChangePwdRequestDto
    {
        public int AppID { get; set; }
        public int CompanyID { get; set; }
        public int CompanyAppID { get; set; }
        public int UserID { get; set; }
        public string UserName { get; set; } = string.Empty;
        public string UserType { get; set; } = "UserID";
        public string OldPassword { get; set; } = string.Empty;
        public string NewPassword { get; set; } = string.Empty;
        public string ConfirmPassword { get; set; } = string.Empty;
        public string ModifiedBy { get; set; } = string.Empty;
    }

    public class RequestModelDto
    {
        public int ID { get; set; }
        public string Number { get; set; } = string.Empty;
    }

    public class PagedRequestDto
    {
        public int CompanyAppID { get; set; }
        public int PageIndex { get; set; } = 1;
        public int PageSize { get; set; } = 20;
        public string? SearchText { get; set; }
        public string SortProperty { get; set; } = "id";
        public string sortOrder { get; set; } = "Ascending";
    }

    public class ActiveAppContext
    {
        public int AppID { get; set; }
        public int CompanyID { get; set; } = 1;
        public int CompanyAppID { get; set; }
        public string AppNumber { get; set; } = string.Empty;
        public string AppName { get; set; } = string.Empty;
    }
}
