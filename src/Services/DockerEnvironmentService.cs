using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DockerDeployer.Models;

namespace DockerDeployer.Services
{
    public sealed class DockerEnvironmentService
    {
        public const string OfficialDockerDesktopUrl =
            "https://desktop.docker.com/win/main/amd64/Docker%20Desktop%20Installer.exe";

        private static readonly HttpClient SharedHttpClient;
        private readonly MirrorConfigService _mirrorService = new MirrorConfigService();

        static DockerEnvironmentService()
        {
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12 | SecurityProtocolType.Tls11 | SecurityProtocolType.Tls;
            SharedHttpClient = new HttpClient
            {
                Timeout = TimeSpan.FromMinutes(25)
            };
        }

        public static bool IsRunningAsAdministrator()
        {
            try
            {
                using (var identity = WindowsIdentity.GetCurrent())
                {
                    var principal = new WindowsPrincipal(identity);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        public static bool RelaunchAsAdministrator()
        {
            try
            {
                var exePath = Process.GetCurrentProcess().MainModule.FileName;
                if (string.IsNullOrWhiteSpace(exePath))
                {
                    return false;
                }

                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    UseShellExecute = true,
                    Verb = "runas"
                };
                Process.Start(psi);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static string FindDockerDesktopExecutable()
        {
            var candidates = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Docker", "Docker", "Docker Desktop.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Docker", "Docker Desktop.exe")
            };

            return candidates.FirstOrDefault(File.Exists) ?? string.Empty;
        }

        public async Task<EnvironmentReport> InspectAsync(string downloadDir, Action<string> log, CancellationToken ct)
        {
            var report = new EnvironmentReport
            {
                OsVersion = string.Format("Windows {0}.{1} (Build {2})",
                    Environment.OSVersion.Version.Major,
                    Environment.OSVersion.Version.Minor,
                    Environment.OSVersion.Version.Build),
                IsAdmin = IsRunningAsAdministrator(),
                DownloadDir = string.IsNullOrWhiteSpace(downloadDir) ? @"E:\gemini" : downloadDir,
                DockerDesktopExePath = FindDockerDesktopExecutable()
            };

            log("正在执行系统与 Docker 环境体检...");

            var wslRes = await RunProcessCaptureAsync("wsl.exe", "--status", null, ct, true);
            if (wslRes.ExitCode == 0)
            {
                report.IsWslInstalled = true;
                report.WslDetail = "WSL 2 已就绪";
            }
            else
            {
                var wslVer = await RunProcessCaptureAsync("wsl.exe", "--version", null, ct, true);
                if (wslVer.ExitCode == 0)
                {
                    report.IsWslInstalled = true;
                    report.WslDetail = "WSL 已安装";
                }
                else
                {
                    report.IsWslInstalled = false;
                    report.WslDetail = "未初始化或未启用";
                }
            }

            var dockerVer = await RunProcessCaptureAsync("cmd.exe", "/c docker --version", null, ct, false);
            if (dockerVer.ExitCode == 0 && !string.IsNullOrWhiteSpace(dockerVer.Output))
            {
                report.IsDockerCliInstalled = true;
                report.DockerVersion = dockerVer.Output.Trim().Split('\n')[0].Trim();
            }
            else if (!string.IsNullOrWhiteSpace(report.DockerDesktopExePath))
            {
                report.IsDockerCliInstalled = true;
                report.DockerVersion = "已安装 Docker Desktop（CLI 待刷新）";
            }

            if (report.IsDockerCliInstalled)
            {
                var dockerInfo = await RunProcessCaptureAsync("cmd.exe", "/c docker info --format \"{{.ServerVersion}}\"", null, ct, false);
                report.IsDockerDaemonRunning = dockerInfo.ExitCode == 0 && !string.IsNullOrWhiteSpace(dockerInfo.Output);
            }

            var wingetRes = await RunProcessCaptureAsync("cmd.exe", "/c winget --version", null, ct, false);
            if (wingetRes.ExitCode == 0 && !string.IsNullOrWhiteSpace(wingetRes.Output))
            {
                report.HasWinget = true;
                report.WingetVersion = wingetRes.Output.Trim().Split('\n')[0].Trim();
            }

            bool exists;
            var mirrors = _mirrorService.ReadCurrentMirrors(out exists);
            report.HasMirrorConfig = exists && mirrors.Count > 0;
            report.MirrorCount = mirrors.Count;

            log(string.Format("体检完成：WSL={0}，Docker={1}，引擎运行={2}，winget={3}",
                report.WslDetail, report.DockerVersion, report.IsDockerDaemonRunning, report.WingetVersion));
            return report;
        }

        public async Task<ActionResult> EnableWsl2Async(Action<string> log, CancellationToken ct)
        {
            if (!IsRunningAsAdministrator())
            {
                const string msg = "启用 WSL 2 需要管理员权限，请点击左下角“以管理员身份重启”后再执行。";
                log(msg);
                return new ActionResult(false, msg);
            }

            log("正在执行 wsl --install --no-distribution ...");
            var res = await RunProcessCaptureAsync("wsl.exe", "--install --no-distribution", log, ct, true);
            if (res.ExitCode == 0)
            {
                log("WSL 2 安装/启用命令执行完成。若系统提示需要重启电脑，请重启后继续。");
                return new ActionResult(true, "WSL 2 组件已启用");
            }

            log("wsl --install 返回非零状态，尝试使用 DISM 启用 WSL 与虚拟机平台特性...");
            var r1 = await RunProcessCaptureAsync("dism.exe", "/online /enable-feature /featurename:Microsoft-Windows-Subsystem-Linux /all /norestart", log, ct, false);
            var r2 = await RunProcessCaptureAsync("dism.exe", "/online /enable-feature /featurename:VirtualMachinePlatform /all /norestart", log, ct, false);

            if (r1.ExitCode == 0 || r1.ExitCode == 3010 || r2.ExitCode == 0 || r2.ExitCode == 3010)
            {
                var needReboot = r1.ExitCode == 3010 || r2.ExitCode == 3010;
                var msg = needReboot ? "已通过 DISM 启用特性，需要重启系统生效" : "已通过 DISM 启用 WSL 2 与虚拟机平台";
                log(msg);
                return new ActionResult(true, msg);
            }

            return new ActionResult(false, "WSL 2 启用失败，请查看运行日志。");
        }

        public async Task<ActionResult> InstallDockerDesktopAsync(
            InstallMethod method,
            string downloadDir,
            IProgress<double> progress,
            Action<string> log,
            CancellationToken ct)
        {
            if (method == InstallMethod.Winget)
            {
                log("正在使用 winget 安装 Docker Desktop...");
                if (progress != null) progress.Report(25);
                var res = await RunProcessCaptureAsync(
                    "cmd.exe",
                    "/c winget install -e --id Docker.DockerDesktop --accept-package-agreements --accept-source-agreements",
                    log,
                    ct,
                    false);
                if (progress != null) progress.Report(100);
                return res.ExitCode == 0
                    ? new ActionResult(true, "winget 安装 Docker Desktop 完成")
                    : new ActionResult(false, "winget 安装返回代码 " + res.ExitCode + "，可切换为“官方安装包直链”重试");
            }

            try
            {
                var targetDir = string.IsNullOrWhiteSpace(downloadDir) ? @"E:\gemini" : downloadDir;
                Directory.CreateDirectory(targetDir);
                var installerPath = Path.Combine(targetDir, "DockerDesktopInstaller.exe");

                bool needDownload = true;
                if (File.Exists(installerPath))
                {
                    var info = new FileInfo(installerPath);
                    if (info.Length > 100L * 1024 * 1024)
                    {
                        needDownload = false;
                        log(string.Format("检测到已缓存安装包（{0} MB），直接使用：{1}", info.Length / 1024 / 1024, installerPath));
                        if (progress != null) progress.Report(70);
                    }
                }

                if (needDownload)
                {
                    log("开始从 Docker 官方下载安装包到 " + installerPath + " ...");
                    using (var response = await SharedHttpClient.GetAsync(OfficialDockerDesktopUrl, HttpCompletionOption.ResponseHeadersRead, ct))
                    {
                        response.EnsureSuccessStatusCode();
                        long totalBytes = response.Content.Headers.ContentLength.HasValue ? response.Content.Headers.ContentLength.Value : -1L;

                        using (var contentStream = await response.Content.ReadAsStreamAsync())
                        using (var fileStream = new FileStream(installerPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                        {
                            var buffer = new byte[81920];
                            long downloaded = 0;
                            int lastReportedPct = -1;
                            int bytesRead;

                            while ((bytesRead = await contentStream.ReadAsync(buffer, 0, buffer.Length, ct)) > 0)
                            {
                                await fileStream.WriteAsync(buffer, 0, bytesRead, ct);
                                downloaded += bytesRead;

                                if (totalBytes > 0)
                                {
                                    int pct = (int)Math.Min(75, downloaded * 75.0 / totalBytes);
                                    if (pct != lastReportedPct)
                                    {
                                        lastReportedPct = pct;
                                        if (progress != null) progress.Report(pct);
                                        if (pct % 15 == 0)
                                        {
                                            log(string.Format("下载进度：{0} MB / {1} MB", downloaded / 1024 / 1024, totalBytes / 1024 / 1024));
                                        }
                                    }
                                }
                            }

                            log(string.Format("安装包下载完成（{0} MB）。", downloaded / 1024 / 1024));
                        }
                    }
                }

                log("正在启动 Docker Desktop 安装程序（自动启用 WSL 2 后端）...");
                if (progress != null) progress.Report(85);
                var installRes = await RunProcessCaptureAsync(
                    installerPath,
                    "install --accept-license --backend=wsl-2",
                    log,
                    ct,
                    false);
                if (progress != null) progress.Report(100);

                return installRes.ExitCode == 0
                    ? new ActionResult(true, "Docker Desktop 安装成功")
                    : new ActionResult(false, "安装程序退出码 " + installRes.ExitCode + "，可尝试以管理员身份重试");
            }
            catch (OperationCanceledException)
            {
                log("下载或安装已取消。");
                return new ActionResult(false, "操作已取消");
            }
            catch (Exception ex)
            {
                log("下载或安装失败：" + ex.Message);
                return new ActionResult(false, "失败：" + ex.Message);
            }
        }

        public async Task<ActionResult> StartAndVerifyDockerAsync(Action<string> log, CancellationToken ct)
        {
            var desktopExe = FindDockerDesktopExecutable();
            var check = await RunProcessCaptureAsync("cmd.exe", "/c docker info --format \"{{.ServerVersion}}\"", null, ct, false);

            if (check.ExitCode != 0)
            {
                if (!string.IsNullOrWhiteSpace(desktopExe))
                {
                    log("正在启动 Docker Desktop：" + desktopExe);
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = desktopExe,
                        UseShellExecute = true
                    });

                    for (int i = 1; i <= 15; i++)
                    {
                        ct.ThrowIfCancellationRequested();
                        await Task.Delay(3000, ct);
                        var probe = await RunProcessCaptureAsync("cmd.exe", "/c docker info --format \"{{.ServerVersion}}\"", null, ct, false);
                        if (probe.ExitCode == 0 && !string.IsNullOrWhiteSpace(probe.Output))
                        {
                            log("Docker 引擎启动成功，Server Version：" + probe.Output.Trim());
                            return new ActionResult(true, "Docker 引擎已就绪（v" + probe.Output.Trim() + "）");
                        }
                        log(string.Format("等待 Docker 引擎就绪... ({0}/15)", i));
                    }

                    return new ActionResult(false, "Docker Desktop 已启动但引擎尚未响应，请稍候片刻再点校验");
                }

                return new ActionResult(false, "未检测到 Docker Desktop 安装路径，请先完成步骤 2");
            }

            var ver = await RunProcessCaptureAsync("cmd.exe", "/c docker --version", log, ct, false);
            return new ActionResult(true, "Docker 引擎运行正常（" + ver.Output.Trim() + "）");
        }

        public static List<ContainerTemplate> GetContainerTemplates()
        {
            return new List<ContainerTemplate>
            {
                new ContainerTemplate
                {
                    Id = "nginx",
                    Name = "Nginx",
                    Category = "Web 服务",
                    Image = "nginx:alpine",
                    DefaultContainerName = "my-nginx",
                    DefaultPort = "8080",
                    InternalPort = "80",
                    NeedsPassword = false,
                    VolumeMount = "./html:/usr/share/nginx/html",
                    AccentColor = "#10B981",
                    Description = "轻量级高性能 Web 服务器与反向代理，适合静态站点与本地反代调试。"
                },
                new ContainerTemplate
                {
                    Id = "redis",
                    Name = "Redis 7",
                    Category = "内存缓存",
                    Image = "redis:7-alpine",
                    DefaultContainerName = "my-redis",
                    DefaultPort = "6379",
                    InternalPort = "6379",
                    NeedsPassword = false,
                    VolumeMount = "./data:/data",
                    AccentColor = "#EF4444",
                    Description = "开箱即用的高性能键值缓存服务，默认开启本地数据卷持久化。"
                },
                new ContainerTemplate
                {
                    Id = "mysql",
                    Name = "MySQL 8",
                    Category = "关系数据库",
                    Image = "mysql:8.0",
                    DefaultContainerName = "my-mysql",
                    DefaultPort = "3306",
                    InternalPort = "3306",
                    NeedsPassword = true,
                    PasswordLabel = "Root 密码",
                    DefaultPassword = "Root@123456",
                    EnvKey = "MYSQL_ROOT_PASSWORD",
                    VolumeMount = "./data:/var/lib/mysql",
                    AccentColor = "#0EA5E9",
                    Description = "标准 MySQL 8.0 数据库实例，自动配置持久化目录与 root 初始密码。"
                },
                new ContainerTemplate
                {
                    Id = "postgres",
                    Name = "PostgreSQL 16",
                    Category = "关系数据库",
                    Image = "postgres:16-alpine",
                    DefaultContainerName = "my-postgres",
                    DefaultPort = "5432",
                    InternalPort = "5432",
                    NeedsPassword = true,
                    PasswordLabel = "Postgres 密码",
                    DefaultPassword = "Pg@123456",
                    EnvKey = "POSTGRES_PASSWORD",
                    VolumeMount = "./data:/var/lib/postgresql/data",
                    AccentColor = "#6366F1",
                    Description = "现代化开源关系数据库，轻量 Alpine 镜像，适合开发与数据分析。"
                },
                new ContainerTemplate
                {
                    Id = "portainer",
                    Name = "Portainer CE",
                    Category = "可视化面板",
                    Image = "portainer/portainer-ce:latest",
                    DefaultContainerName = "my-portainer",
                    DefaultPort = "9443",
                    InternalPort = "9443",
                    NeedsPassword = false,
                    VolumeMount = "/var/run/docker.sock:/var/run/docker.sock",
                    AccentColor = "#06B6D4",
                    Description = "Docker 网页版可视化管理面板，部署后可通过 https://localhost:9443 访问。"
                }
            };
        }

        public static string GenerateComposeYaml(
            ContainerTemplate tpl,
            string containerName,
            string hostPort,
            string password)
        {
            var safeName = string.IsNullOrWhiteSpace(containerName) ? tpl.DefaultContainerName : containerName.Trim();
            var safePort = string.IsNullOrWhiteSpace(hostPort) ? tpl.DefaultPort : hostPort.Trim();
            var sb = new StringBuilder();
            sb.AppendLine("services:");
            sb.AppendLine("  " + tpl.Id + ":");
            sb.AppendLine("    image: " + tpl.Image);
            sb.AppendLine("    container_name: " + safeName);
            sb.AppendLine("    restart: unless-stopped");
            sb.AppendLine("    ports:");
            sb.AppendLine(string.Format("      - \"{0}:{1}\"", safePort, tpl.InternalPort));

            if (tpl.NeedsPassword && !string.IsNullOrWhiteSpace(tpl.EnvKey))
            {
                var safePwd = string.IsNullOrWhiteSpace(password) ? tpl.DefaultPassword : password;
                sb.AppendLine("    environment:");
                sb.AppendLine(string.Format("      {0}: \"{1}\"", tpl.EnvKey, safePwd));
            }

            if (!string.IsNullOrWhiteSpace(tpl.VolumeMount))
            {
                sb.AppendLine("    volumes:");
                sb.AppendLine("      - " + tpl.VolumeMount);
            }

            return sb.ToString();
        }

        public async Task<ActionResult> DeployTemplateAsync(
            ContainerTemplate tpl,
            string containerName,
            string hostPort,
            string password,
            string baseDir,
            bool exportOnly,
            Action<string> log,
            CancellationToken ct)
        {
            try
            {
                var safeName = string.IsNullOrWhiteSpace(containerName) ? tpl.DefaultContainerName : containerName.Trim();
                var workDir = Path.Combine(string.IsNullOrWhiteSpace(baseDir) ? @"E:\gemini\docker-apps" : baseDir, safeName);
                Directory.CreateDirectory(workDir);

                var composePath = Path.Combine(workDir, "docker-compose.yml");
                var yaml = GenerateComposeYaml(tpl, safeName, hostPort, password);
                File.WriteAllText(composePath, yaml, new UTF8Encoding(false));
                log("已生成编排文件：" + composePath);

                if (exportOnly)
                {
                    return new ActionResult(true, "已导出 docker-compose.yml 到 " + workDir, composePath);
                }

                log("正在拉取镜像并启动容器 " + safeName + " ...");
                var res = await RunProcessCaptureAsync(
                    "cmd.exe",
                    string.Format("/c cd /d \"{0}\" && docker compose up -d", workDir),
                    log,
                    ct,
                    false);

                return res.ExitCode == 0
                    ? new ActionResult(true, string.Format("容器 {0} 已启动（端口 {1}）", safeName, hostPort), composePath)
                    : new ActionResult(false, "docker compose 启动失败（退出码 " + res.ExitCode + "），请确认 Docker 引擎正在运行", composePath);
            }
            catch (Exception ex)
            {
                log("容器部署异常：" + ex.Message);
                return new ActionResult(false, "异常：" + ex.Message);
            }
        }

        public async Task<string> ListContainersAsync(Action<string> log, CancellationToken ct)
        {
            var res = await RunProcessCaptureAsync(
                "cmd.exe",
                "/c docker ps -a --format \"table {{.Names}}\\t{{.Image}}\\t{{.Status}}\\t{{.Ports}}\"",
                log,
                ct,
                false);
            return res.ExitCode == 0 ? res.Output : "无法获取容器列表，请确认 Docker 已安装并正在运行。";
        }

        private sealed class ProcessResult
        {
            public int ExitCode { get; set; }
            public string Output { get; set; }
        }

        private static Task<ProcessResult> RunProcessCaptureAsync(
            string fileName,
            string arguments,
            Action<string> log,
            CancellationToken ct,
            bool decodeUtf16)
        {
            return Task.Run(() =>
            {
                var psi = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true,
                    StandardOutputEncoding = decodeUtf16 ? Encoding.Unicode : Encoding.UTF8,
                    StandardErrorEncoding = decodeUtf16 ? Encoding.Unicode : Encoding.UTF8
                };

                var sb = new StringBuilder();
                using (var process = new Process { StartInfo = psi })
                {
                    try
                    {
                        process.Start();
                    }
                    catch (Exception ex)
                    {
                        var err = "无法启动命令 " + fileName + "：" + ex.Message;
                        if (log != null) log(err);
                        return new ProcessResult { ExitCode = -1, Output = err };
                    }

                    using (ct.Register(() =>
                    {
                        try { if (!process.HasExited) process.Kill(); } catch { }
                    }))
                    {
                        var outTask = Task.Run(() =>
                        {
                            string line;
                            while ((line = process.StandardOutput.ReadLine()) != null)
                            {
                                var cleaned = line.Replace("\0", string.Empty).TrimEnd();
                                if (string.IsNullOrWhiteSpace(cleaned)) continue;
                                lock (sb) { sb.AppendLine(cleaned); }
                                if (log != null) log(cleaned);
                            }
                        });

                        var errTask = Task.Run(() =>
                        {
                            string line;
                            while ((line = process.StandardError.ReadLine()) != null)
                            {
                                var cleaned = line.Replace("\0", string.Empty).TrimEnd();
                                if (string.IsNullOrWhiteSpace(cleaned)) continue;
                                lock (sb) { sb.AppendLine(cleaned); }
                                if (log != null) log(cleaned);
                            }
                        });

                        Task.WaitAll(outTask, errTask);
                        process.WaitForExit();
                        ct.ThrowIfCancellationRequested();
                        return new ProcessResult { ExitCode = process.ExitCode, Output = sb.ToString() };
                    }
                }
            }, ct);
        }
    }
}
