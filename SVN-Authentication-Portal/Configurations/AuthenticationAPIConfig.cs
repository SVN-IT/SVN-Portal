namespace SVN_Authentication_Portal.Configurations
{
    public class AuthenticationAPIConfig
    {
        public string ProductMode { get; set; } = "Prod";
        public string ProdBaseAPIUrl { get; set; } = string.Empty;
        public string DevBaseAPIUrl { get; set; } = string.Empty;

        public string GetCompaniesURL { get; set; } = "api/Company/GetCompanies";

        public string GetApplicationsURL { get; set; } = "api/Application/GetApplications";
        public string GetApplicationByIDURL { get; set; } = "api/Application/GetApplicationByID";
        public string GetApplicationByNumberURL { get; set; } = "api/Application/GetApplicationByNumber";
        public string CreateApplicationURL { get; set; } = "api/Application/CreateApplication";
        public string UpdateApplicationURL { get; set; } = "api/Application/UpdateApplication";
        public string DeleteApplicationURL { get; set; } = "api/Application/DeleteApplication";

        public string GetCompanyApplicationsURL { get; set; } = "api/CompanyApplication/GetCompanyApplications";
        public string GetCompanyAppURL { get; set; } = "api/CompanyApplication/GetCompanyApplicationByID";
        public string CreateCompanyApplicationURL { get; set; } = "api/CompanyApplication/CreateCompanyApplication";
        public string UpdateCompanyApplicationURL { get; set; } = "api/CompanyApplication/UpdateCompanyApplication";
        public string DeleteCompanyApplicationURL { get; set; } = "api/CompanyApplication/DeleteCompanyApplication";

        public string GetAppRolesURL { get; set; } = "api/AppRole/GetAppRoles";
        public string GetAppRoleURL { get; set; } = "api/AppRole/GetAppRoleByNumber";
        public string CreateAppRoleURL { get; set; } = "api/AppRole/CreateAppRole";
        public string UpdateAppRoleURL { get; set; } = "api/AppRole/UpdateAppRole";
        public string DeleteAppRoleURL { get; set; } = "api/AppRole/DeleteAppRole";

        public string GetRoleRightsURL { get; set; } = "api/RoleRight/GetRoleRights";
        public string CreateRoleRightURL { get; set; } = "api/RoleRight/CreateRoleRight";
        public string UpdateRoleRightURL { get; set; } = "api/RoleRight/UpdateRoleRight";
        public string DeleteRoleRightURL { get; set; } = "api/RoleRight/DeleteRoleRight";

        public string GetAppObjectsURL { get; set; } = "api/AppObject/GetAppObjects";
        public string GetAppObjectByIDURL { get; set; } = "api/AppObject/GetAppObjectByID";
        public string GetAppObjectByNumberURL { get; set; } = "api/AppObject/GetAppObjectByNumber";
        public string CreateAppObjectURL { get; set; } = "api/AppObject/CreateAppObject";
        public string UpdateAppObjectURL { get; set; } = "api/AppObject/UpdateAppObject";
        public string DeleteAppObjectURL { get; set; } = "api/AppObject/DeleteAppObject";
        public string MarkDeletaAppObjectURL { get; set; } = "api/AppObject/MarkDeletaAppObject";

        public string GetAppUsersURL { get; set; } = "api/AppUser/GetAppUsers";
        public string GetAppUsersByDepartmentURL { get; set; } = "api/AppUser/GetAppUsersByDepartment";
        public string GetAppUsersByManagerURL { get; set; } = "api/AppUser/GetAppUsersByManager";
        public string GetAppUserByIDURL { get; set; } = "api/AppUser/GetAppUserByID";
        public string GetAppUserByNumberURL { get; set; } = "api/AppUser/GetAppUserByNumber";
        public string CreateAppUserURL { get; set; } = "api/AppUser/CreateAppUser";
        public string UpdateAppUserURL { get; set; } = "api/AppUser/UpdateAppUser";
        public string DeleteAppUserURL { get; set; } = "api/AppUser/DeleteAppUser";
        public string MarkDeleteAppUserURL { get; set; } = "api/AppUser/MarkDeleteAppUser";
        public string AdminChangePassURL { get; set; } = "api/AppUser/AdminChangePass";

        public string LoginURL { get; set; } = "api/Account/Login";
        public string LoginByEmailURL { get; set; } = "api/Account/LoginByEmail";
        public string LogoutURL { get; set; } = "api/Account/Logout";
        public string ReNewTokenURL { get; set; } = "api/Account/RenewToken";

        public string GetBaseAPIURL()
        {
            return string.Equals(ProductMode, "PROD", StringComparison.OrdinalIgnoreCase)
                ? ProdBaseAPIUrl
                : DevBaseAPIUrl;
        }
    }
}
