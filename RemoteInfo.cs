namespace DriveSync.Infrastructure.Services
{
    /// <summary>A remote as configured in rclone.conf: its name and backend type.</summary>
    public class RemoteInfo
    {
        public string Name { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
    }
}
