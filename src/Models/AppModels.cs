namespace DockerDeployer.Models
{
    public enum StepState
    {
        Pending,
        Running,
        Done,
        Warning,
        Failed
    }

    public enum InstallMethod
    {
        OfficialInstaller,
        Winget
    }

    public sealed class EnvironmentReport
    {
        public string OsVersion { get; set; }
        public bool IsAdmin { get; set; }
        public bool IsWslInstalled { get; set; }
        public string WslDetail { get; set; }
        public bool IsDockerCliInstalled { get; set; }
        public string DockerVersion { get; set; }
        public bool IsDockerDaemonRunning { get; set; }
        public string DockerDesktopExePath { get; set; }
        public bool HasWinget { get; set; }
        public string WingetVersion { get; set; }
        public string DownloadDir { get; set; }
        public bool HasMirrorConfig { get; set; }
        public int MirrorCount { get; set; }

        public EnvironmentReport()
        {
            OsVersion = "检测中...";
            WslDetail = "未检测";
            DockerVersion = "未安装";
            DockerDesktopExePath = string.Empty;
            WingetVersion = "不可用";
            DownloadDir = @"E:\gemini";
        }
    }

    public sealed class MirrorOption
    {
        public string Name { get; set; }
        public string Url { get; set; }
        public string Tag { get; set; }
        public bool IsSelected { get; set; }
    }

    public sealed class ContainerTemplate
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Category { get; set; }
        public string Image { get; set; }
        public string DefaultContainerName { get; set; }
        public string DefaultPort { get; set; }
        public string InternalPort { get; set; }
        public bool NeedsPassword { get; set; }
        public string PasswordLabel { get; set; }
        public string DefaultPassword { get; set; }
        public string EnvKey { get; set; }
        public string VolumeMount { get; set; }
        public string AccentColor { get; set; }
        public string Description { get; set; }
    }

    public sealed class ActionResult
    {
        public bool Ok { get; set; }
        public string Message { get; set; }
        public string ExtraPath { get; set; }

        public ActionResult(bool ok, string message, string extraPath = "")
        {
            Ok = ok;
            Message = message;
            ExtraPath = extraPath;
        }
    }
}
