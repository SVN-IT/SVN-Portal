using SVNShareLib.Response;

namespace Sigma_Dashboard.Services
{
    public interface IPermissionService
    {
        bool HasRight(string objectName, string right);

        UserInfo GetCurrentUser();
    }
}

