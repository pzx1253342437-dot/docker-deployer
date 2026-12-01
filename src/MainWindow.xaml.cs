using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DockerDeployer.Models;
using DockerDeployer.Services;

namespace DockerDeployer
{
    public partial class MainWindow : Window
    {
        private readonly DockerEnvironmentService _envService = new DockerEnvironmentService();
        private readonly MirrorConfigService _mirrorService = new MirrorConfigService();
        private readonly List<MirrorOption> _mirrors = MirrorConfigService.GetDefaultMirrors();
        private readonly List<ContainerTemplate> _templates = DockerEnvironmentService.GetContainerTemplates();
        private readonly List<Tuple<MirrorOption, CheckBox>> _mirrorCheckBoxes = new List<Tuple<MirrorOption, CheckBox>>();
        private readonly List<Tuple<ContainerTemplate, Border>> _templateCards = new List<Tuple<ContainerTemplate, Border>>();

        private ContainerTemplate _selectedTemplate;
        private EnvironmentReport _lastReport;
        private CancellationTokenSource _cts;
        private bool _isBusy;

        public MainWindow()
        {
            InitializeComponent();
            _selectedTemplate = _templates[0];

            InitMirrorPage();
            InitContainerPage();
            SetActiveNav(NavDeployBtn);

            Loaded += async (s, e) => await RefreshEnvironmentAsync();
        }

        private static SolidColorBrush BrushFromHex(string hex)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        }

        private void Minimize_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState.Minimized;
        }

        private void Maximize_Click(object sender, RoutedEventArgs e)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        }

        private void Close_Click(object sender, RoutedEventArgs e)
        {
            if (_cts != null) _cts.Cancel();
            Close();
        }

        private void SetActiveNav(Button active)
        {
            var all = new[] { NavDeployBtn, NavMirrorBtn, NavContainerBtn, NavLogBtn };
            foreach (var btn in all)
            {
                bool isCurrent = ReferenceEquals(btn, active);
                btn.Background = isCurrent ? BrushFromHex("#17253D") : Brushes.Transparent;
                btn.Foreground = isCurrent ? BrushFromHex("#F8FAFC") : BrushFromHex("#94A3B8");
            }

            PageDeploy.Visibility = ReferenceEquals(active, NavDeployBtn) ? Visibility.Visible : Visibility.Collapsed;
            PageMirror.Visibility = ReferenceEquals(active, NavMirrorBtn) ? Visibility.Visible : Visibility.Collapsed;
            PageContainer.Visibility = ReferenceEquals(active, NavContainerBtn) ? Visibility.Visible : Visibility.Collapsed;
            PageLog.Visibility = ReferenceEquals(active, NavLogBtn) ? Visibility.Visible : Visibility.Collapsed;
        }

        private void NavDeploy_Click(object sender, RoutedEventArgs e) { SetActiveNav(NavDeployBtn); }
        private void NavMirror_Click(object sender, RoutedEventArgs e) { SetActiveNav(NavMirrorBtn); }
        private void NavContainer_Click(object sender, RoutedEventArgs e) { SetActiveNav(NavContainerBtn); }
        private void NavLog_Click(object sender, RoutedEventArgs e) { SetActiveNav(NavLogBtn); }

        private void AppendLog(string message)
        {
            var line = string.Format("[{0:HH:mm:ss}] {1}{2}", DateTime.Now, message, Environment.NewLine);
            Dispatcher.Invoke(() =>
            {
                MiniLogBox.AppendText(line);
                MiniLogBox.ScrollToEnd();
                FullLogBox.AppendText(line);
                FullLogBox.ScrollToEnd();
            });
        }

        private void SetBusy(bool busy)
        {
            _isBusy = busy;
            Dispatcher.Invoke(() =>
            {
                OneClickDeployBtn.IsEnabled = !busy;
                CancelTaskBtn.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
                if (!busy)
                {
                    DeployProgressBar.IsIndeterminate = false;
                }
            });
        }

        private static void UpdateBadge(TextBlock badge, StepState state, string text)
        {
            badge.Text = text;
            switch (state)
            {
                case StepState.Done:
                    badge.Foreground = BrushFromHex("#10B981");
                    break;
                case StepState.Running:
                    badge.Foreground = BrushFromHex("#38BDF8");
                    break;
                case StepState.Warning:
                    badge.Foreground = BrushFromHex("#F59E0B");
                    break;
                case StepState.Failed:
                    badge.Foreground = BrushFromHex("#EF4444");
                    break;
                default:
                    badge.Foreground = BrushFromHex("#94A3B8");
                    break;
            }
        }

        private async Task RefreshEnvironmentAsync()
        {
            var dir = string.IsNullOrWhiteSpace(DownloadDirBox.Text) ? @"E:\gemini" : DownloadDirBox.Text.Trim();
            var report = await _envService.InspectAsync(dir, AppendLog, CancellationToken.None);
            _lastReport = report;

            Dispatcher.Invoke(() =>
            {
                OsShortText.Text = report.OsVersion;
                AdminStateText.Text = report.IsAdmin ? "管理员" : "标准用户";
                AdminStateText.Foreground = report.IsAdmin ? BrushFromHex("#10B981") : BrushFromHex("#F59E0B");
                ElevateBtn.Visibility = report.IsAdmin ? Visibility.Collapsed : Visibility.Visible;

                CardWslStatus.Text = report.IsWslInstalled ? "已就绪" : "未启用";
                CardWslStatus.Foreground = report.IsWslInstalled ? BrushFromHex("#10B981") : BrushFromHex("#F59E0B");
                CardWslSub.Text = report.WslDetail;

                if (report.IsDockerDaemonRunning)
                {
                    CardDockerStatus.Text = "运行中";
                    CardDockerStatus.Foreground = BrushFromHex("#10B981");
                    SidebarStatusDot.Fill = BrushFromHex("#10B981");
                    SidebarStatusText.Text = "Docker 运行中";
                    HeroTitleText.Text = "Docker 环境已就绪";
                    HeroSubtitleText.Text = "本机 Docker 引擎运行正常，你可以继续配置国内镜像源或前往“快捷容器”一键拉起常用服务。";
                }
                else if (report.IsDockerCliInstalled)
                {
                    CardDockerStatus.Text = "已安装未启动";
                    CardDockerStatus.Foreground = BrushFromHex("#F59E0B");
                    SidebarStatusDot.Fill = BrushFromHex("#F59E0B");
                    SidebarStatusText.Text = "Docker 未启动";
                    HeroTitleText.Text = "已检测到 Docker，等待启动";
                    HeroSubtitleText.Text = "点击“一键全自动部署”或直接执行步骤 4 拉起 Docker Desktop 并校验连通性。";
                }
                else
                {
                    CardDockerStatus.Text = "未安装";
                    CardDockerStatus.Foreground = BrushFromHex("#EF4444");
                    SidebarStatusDot.Fill = BrushFromHex("#EF4444");
                    SidebarStatusText.Text = "未安装 Docker";
                    HeroTitleText.Text = "一键部署 Windows Docker 环境";
                    HeroSubtitleText.Text = "检测到本机尚未安装 Docker，点击右侧按钮将自动串联 WSL 2、安装程序、镜像加速与校验。";
                }

                CardDockerSub.Text = report.DockerVersion;
                SidebarDockerVerText.Text = report.DockerVersion;

                CardMirrorStatus.Text = report.HasMirrorConfig ? string.Format("已配置 ({0})", report.MirrorCount) : "未配置";
                CardMirrorStatus.Foreground = report.HasMirrorConfig ? BrushFromHex("#10B981") : BrushFromHex("#94A3B8");

                CardDirStatus.Text = report.DownloadDir;
                CardWingetSub.Text = report.HasWinget ? "winget " + report.WingetVersion : "未检测到 winget";

                UpdateBadge(Step1Badge, report.IsWslInstalled ? StepState.Done : StepState.Pending, report.IsWslInstalled ? "已就绪" : "待执行");
                UpdateBadge(Step2Badge, report.IsDockerCliInstalled ? StepState.Done : StepState.Pending, report.IsDockerCliInstalled ? "已安装" : "待执行");
                UpdateBadge(Step3Badge, report.HasMirrorConfig ? StepState.Done : StepState.Pending, report.HasMirrorConfig ? "已配置" : "待执行");
                UpdateBadge(Step4Badge, report.IsDockerDaemonRunning ? StepState.Done : StepState.Pending, report.IsDockerDaemonRunning ? "运行正常" : "待校验");
            });
        }

        private async void RefreshEnv_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy) return;
            await RefreshEnvironmentAsync();
        }

        private void ElevateAdmin_Click(object sender, RoutedEventArgs e)
        {
            if (DockerEnvironmentService.RelaunchAsAdministrator())
            {
                Close();
            }
            else
            {
                AppendLog("未能以管理员身份重启，可能被 UAC 取消。");
            }
        }

        private void CancelTask_Click(object sender, RoutedEventArgs e)
        {
            if (_cts != null) _cts.Cancel();
            AppendLog("正在取消当前任务...");
        }

        private async void OneClickDeploy_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy) return;
            _cts = new CancellationTokenSource();
            var ct = _cts.Token;
            SetBusy(true);

            try
            {
                AppendLog("========== 开始一键全自动部署 Docker ==========");
                DeployProgressBar.Value = 5;

                if (_lastReport == null)
                {
                    await RefreshEnvironmentAsync();
                }

                if (_lastReport == null || !_lastReport.IsWslInstalled)
                {
                    UpdateBadge(Step1Badge, StepState.Running, "启用中...");
                    var wsl = await _envService.EnableWsl2Async(AppendLog, ct);
                    UpdateBadge(Step1Badge, wsl.Ok ? StepState.Done : StepState.Failed, wsl.Ok ? "已完成" : "需管理员");
                    if (!wsl.Ok)
                    {
                        AppendLog("步骤 1 未通过，已暂停后续自动流程。");
                        return;
                    }
                }
                else
                {
                    UpdateBadge(Step1Badge, StepState.Done, "已跳过");
                }
                DeployProgressBar.Value = 25;

                if (_lastReport == null || !_lastReport.IsDockerCliInstalled)
                {
                    UpdateBadge(Step2Badge, StepState.Running, "下载安装中...");
                    var method = MethodWingetRadio.IsChecked == true ? InstallMethod.Winget : InstallMethod.OfficialInstaller;
                    var dir = string.IsNullOrWhiteSpace(DownloadDirBox.Text) ? @"E:\gemini" : DownloadDirBox.Text.Trim();
                    var progress = new Progress<double>(p => DeployProgressBar.Value = 25 + p * 0.5);
                    var inst = await _envService.InstallDockerDesktopAsync(method, dir, progress, AppendLog, ct);
                    UpdateBadge(Step2Badge, inst.Ok ? StepState.Done : StepState.Failed, inst.Ok ? "安装完成" : "失败");
                    if (!inst.Ok)
                    {
                        AppendLog("步骤 2 未完成，请查看日志后重试。");
                        return;
                    }
                }
                else
                {
                    UpdateBadge(Step2Badge, StepState.Done, "已安装");
                }
                DeployProgressBar.Value = 80;

                UpdateBadge(Step3Badge, StepState.Running, "写入中...");
                var mirrorRes = _mirrorService.ApplyMirrors(GetSelectedMirrorUrls());
                AppendLog(mirrorRes.Message);
                UpdateBadge(Step3Badge, mirrorRes.Ok ? StepState.Done : StepState.Failed, mirrorRes.Ok ? "已配置" : "失败");
                DeployProgressBar.Value = 90;

                UpdateBadge(Step4Badge, StepState.Running, "启动校验中...");
                var verify = await _envService.StartAndVerifyDockerAsync(AppendLog, ct);
                UpdateBadge(Step4Badge, verify.Ok ? StepState.Done : StepState.Warning, verify.Ok ? "运行正常" : "待就绪");
                DeployProgressBar.Value = 100;

                AppendLog("========== 一键部署流程结束 ==========");
                await RefreshEnvironmentAsync();
            }
            catch (OperationCanceledException)
            {
                AppendLog("一键部署已取消。");
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async void RunStep1_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy) return;
            _cts = new CancellationTokenSource();
            SetBusy(true);
            try
            {
                UpdateBadge(Step1Badge, StepState.Running, "启用中...");
                var res = await _envService.EnableWsl2Async(AppendLog, _cts.Token);
                UpdateBadge(Step1Badge, res.Ok ? StepState.Done : StepState.Failed, res.Ok ? "已完成" : "失败");
                await RefreshEnvironmentAsync();
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async void RunStep2_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy) return;
            _cts = new CancellationTokenSource();
            SetBusy(true);
            try
            {
                UpdateBadge(Step2Badge, StepState.Running, "安装中...");
                var method = MethodWingetRadio.IsChecked == true ? InstallMethod.Winget : InstallMethod.OfficialInstaller;
                var dir = string.IsNullOrWhiteSpace(DownloadDirBox.Text) ? @"E:\gemini" : DownloadDirBox.Text.Trim();
                var progress = new Progress<double>(p => DeployProgressBar.Value = p);
                var res = await _envService.InstallDockerDesktopAsync(method, dir, progress, AppendLog, _cts.Token);
                UpdateBadge(Step2Badge, res.Ok ? StepState.Done : StepState.Failed, res.Ok ? "已完成" : "失败");
                await RefreshEnvironmentAsync();
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async void RunStep3_Click(object sender, RoutedEventArgs e)
        {
            var res = _mirrorService.ApplyMirrors(GetSelectedMirrorUrls());
            AppendLog(res.Message);
            UpdateBadge(Step3Badge, res.Ok ? StepState.Done : StepState.Failed, res.Ok ? "已配置" : "失败");
            RefreshMirrorPreview();
            await RefreshEnvironmentAsync();
        }

        private async void RunStep4_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy) return;
            _cts = new CancellationTokenSource();
            SetBusy(true);
            try
            {
                UpdateBadge(Step4Badge, StepState.Running, "校验中...");
                var res = await _envService.StartAndVerifyDockerAsync(AppendLog, _cts.Token);
                UpdateBadge(Step4Badge, res.Ok ? StepState.Done : StepState.Warning, res.Ok ? "运行正常" : "未就绪");
                await RefreshEnvironmentAsync();
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void InitMirrorPage()
        {
            DaemonPathText.Text = MirrorConfigService.DaemonJsonPath;
            MirrorCheckList.Children.Clear();
            _mirrorCheckBoxes.Clear();

            foreach (var opt in _mirrors)
            {
                var border = new Border
                {
                    Background = BrushFromHex("#10192B"),
                    BorderBrush = BrushFromHex("#1E2D47"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    Padding = new Thickness(11, 8, 11, 8),
                    Margin = new Thickness(0, 0, 0, 8)
                };

                var row = new Grid();
                var cb = new CheckBox
                {
                    IsChecked = opt.IsSelected,
                    Content = string.Format("{0}  ({1})", opt.Name, opt.Url),
                    VerticalAlignment = VerticalAlignment.Center
                };
                cb.Checked += (s, e) => RefreshMirrorPreview();
                cb.Unchecked += (s, e) => RefreshMirrorPreview();

                var tag = new Border
                {
                    Background = BrushFromHex("#17253D"),
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(7, 2, 7, 2),
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Center,
                    Child = new TextBlock
                    {
                        Text = opt.Tag,
                        FontSize = 11,
                        Foreground = BrushFromHex("#7DD3FC")
                    }
                };

                row.Children.Add(cb);
                row.Children.Add(tag);
                border.Child = row;
                MirrorCheckList.Children.Add(border);
                _mirrorCheckBoxes.Add(Tuple.Create(opt, cb));
            }

            RefreshMirrorPreview();
        }

        private List<string> GetSelectedMirrorUrls()
        {
            var list = _mirrorCheckBoxes
                .Where(x => x.Item2.IsChecked == true)
                .Select(x => x.Item1.Url)
                .ToList();

            if (!string.IsNullOrWhiteSpace(CustomMirrorsBox.Text))
            {
                var custom = CustomMirrorsBox.Text
                    .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(s => s.Trim())
                    .Where(s => s.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                             || s.StartsWith("https://", StringComparison.OrdinalIgnoreCase));
                list.AddRange(custom);
            }

            return list;
        }

        private void RefreshMirrorPreview()
        {
            DaemonPreviewBox.Text = _mirrorService.BuildMergedJson(GetSelectedMirrorUrls());
        }

        private void CustomMirrorsBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            RefreshMirrorPreview();
        }

        private async void SaveMirrors_Click(object sender, RoutedEventArgs e)
        {
            var res = _mirrorService.ApplyMirrors(GetSelectedMirrorUrls());
            MirrorFeedbackText.Text = res.Message;
            MirrorFeedbackText.Foreground = res.Ok ? BrushFromHex("#10B981") : BrushFromHex("#EF4444");
            AppendLog(res.Message);
            RefreshMirrorPreview();
            await RefreshEnvironmentAsync();
        }

        private async void RestoreMirrors_Click(object sender, RoutedEventArgs e)
        {
            var res = _mirrorService.RestoreBackup();
            MirrorFeedbackText.Text = res.Message;
            MirrorFeedbackText.Foreground = res.Ok ? BrushFromHex("#38BDF8") : BrushFromHex("#F59E0B");
            AppendLog(res.Message);
            RefreshMirrorPreview();
            await RefreshEnvironmentAsync();
        }

        private void OpenDockerDir_Click(object sender, RoutedEventArgs e)
        {
            Directory.CreateDirectory(MirrorConfigService.DockerConfigDir);
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = MirrorConfigService.DockerConfigDir,
                UseShellExecute = true
            });
        }

        private void InitContainerPage()
        {
            TemplateCardsPanel.Children.Clear();
            _templateCards.Clear();

            foreach (var tpl in _templates)
            {
                var localTpl = tpl;
                var card = new Border
                {
                    Background = BrushFromHex("#151F33"),
                    BorderBrush = BrushFromHex("#22304A"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(11),
                    Padding = new Thickness(14, 12, 14, 12),
                    Margin = new Thickness(0, 0, 0, 10),
                    Cursor = System.Windows.Input.Cursors.Hand
                };

                var stack = new StackPanel();
                var top = new Grid();
                top.Children.Add(new TextBlock
                {
                    Text = localTpl.Name,
                    FontSize = 14.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = Brushes.White
                });
                top.Children.Add(new Border
                {
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Background = BrushFromHex("#1B2840"),
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(7, 2, 7, 2),
                    Child = new TextBlock
                    {
                        Text = localTpl.Category,
                        FontSize = 11,
                        Foreground = BrushFromHex(localTpl.AccentColor)
                    }
                });

                stack.Children.Add(top);
                stack.Children.Add(new TextBlock
                {
                    Text = localTpl.Image,
                    FontSize = 11.5,
                    Foreground = BrushFromHex("#64748B"),
                    Margin = new Thickness(0, 4, 0, 0)
                });

                card.Child = stack;
                card.MouseLeftButtonUp += (s, e) => SelectTemplate(localTpl);
                TemplateCardsPanel.Children.Add(card);
                _templateCards.Add(Tuple.Create(localTpl, card));
            }

            SelectTemplate(_templates[0]);
        }

        private void SelectTemplate(ContainerTemplate tpl)
        {
            _selectedTemplate = tpl;
            foreach (var pair in _templateCards)
            {
                bool active = pair.Item1.Id == tpl.Id;
                pair.Item2.BorderBrush = active ? BrushFromHex("#0EA5E9") : BrushFromHex("#22304A");
                pair.Item2.Background = active ? BrushFromHex("#192842") : BrushFromHex("#151F33");
            }

            SelectedTplTitle.Text = string.Format("{0}  ({1})", tpl.Name, tpl.Image);
            SelectedTplDesc.Text = tpl.Description;
            TplNameBox.Text = tpl.DefaultContainerName;
            TplPortBox.Text = tpl.DefaultPort;
            TplPwdPanel.Visibility = tpl.NeedsPassword ? Visibility.Visible : Visibility.Collapsed;
            TplPwdLabel.Text = tpl.PasswordLabel;
            TplPwdBox.Text = tpl.DefaultPassword;
            ContainerFeedbackText.Text = string.Empty;

            RefreshComposePreview();
        }

        private void RefreshComposePreview()
        {
            if (ComposePreviewBox == null) return;
            ComposePreviewBox.Text = DockerEnvironmentService.GenerateComposeYaml(
                _selectedTemplate,
                TplNameBox.Text,
                TplPortBox.Text,
                TplPwdBox.Text);
        }

        private void TplInput_TextChanged(object sender, TextChangedEventArgs e)
        {
            RefreshComposePreview();
        }

        private async void DeployContainer_Click(object sender, RoutedEventArgs e)
        {
            await ExecuteContainerActionAsync(false);
        }

        private async void ExportCompose_Click(object sender, RoutedEventArgs e)
        {
            await ExecuteContainerActionAsync(true);
        }

        private async Task ExecuteContainerActionAsync(bool exportOnly)
        {
            if (_isBusy) return;
            _cts = new CancellationTokenSource();
            SetBusy(true);
            try
            {
                ContainerFeedbackText.Text = exportOnly ? "正在导出编排文件..." : "正在拉取镜像并启动容器...";
                ContainerFeedbackText.Foreground = BrushFromHex("#38BDF8");

                var res = await _envService.DeployTemplateAsync(
                    _selectedTemplate,
                    TplNameBox.Text,
                    TplPortBox.Text,
                    TplPwdBox.Text,
                    TplDirBox.Text,
                    exportOnly,
                    AppendLog,
                    _cts.Token);

                ContainerFeedbackText.Text = res.Message;
                ContainerFeedbackText.Foreground = res.Ok ? BrushFromHex("#10B981") : BrushFromHex("#EF4444");
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async void ListContainers_Click(object sender, RoutedEventArgs e)
        {
            var output = await _envService.ListContainersAsync(AppendLog, CancellationToken.None);
            ContainerFeedbackText.Text = output.Trim();
            ContainerFeedbackText.Foreground = BrushFromHex("#CBD5E1");
        }

        private void CopyLogs_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetText(FullLogBox.Text);
                AppendLog("已复制全部日志到剪贴板。");
            }
            catch
            {
            }
        }

        private void ClearLogs_Click(object sender, RoutedEventArgs e)
        {
            MiniLogBox.Clear();
            FullLogBox.Clear();
        }
    }
}
