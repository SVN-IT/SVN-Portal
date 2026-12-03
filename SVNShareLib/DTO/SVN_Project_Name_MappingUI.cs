using System;

namespace SVNShareLib.DTO
{
    public class SVN_Project_Name_MappingUI
    {
        public int Id { get; set; }
        public string SourceKeyword { get; set; } = string.Empty;
        public string TargetKeyword { get; set; } = string.Empty;
        public bool IsActive { get; set; }
        public int Priority { get; set; }
        public string? Note { get; set; }
        public DateTime CreatedAt { get; set; }
    }
}
