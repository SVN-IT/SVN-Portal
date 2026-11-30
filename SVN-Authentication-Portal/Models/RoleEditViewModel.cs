namespace SVN_Authentication_Portal.Models
{
    public class RoleEditViewModel
    {
        public int ID { get; set; }
        public int CompanyAppID { get; set; }
        public string Number { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Description { get; set; }
        public bool IsStoreAdmin { get; set; }
        public List<RoleRightItemViewModel> Rights { get; set; } = new();
    }

    public class RoleRightItemViewModel
    {
        public int RightID { get; set; }
        public int AppObjectID { get; set; }
        public string ObjectName { get; set; } = string.Empty;
        public string MainFunction { get; set; } = string.Empty;
        public bool CanCreate { get; set; }
        public bool CanRead { get; set; }
        public bool CanUpdate { get; set; }
        public bool CanDelete { get; set; }
    }
}
