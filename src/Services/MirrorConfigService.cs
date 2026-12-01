using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using DockerDeployer.Models;

namespace DockerDeployer.Services
{
    public sealed class MirrorConfigService
    {
        public static string DockerConfigDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".docker"); }
        }

        public static string DaemonJsonPath
        {
            get { return Path.Combine(DockerConfigDir, "daemon.json"); }
        }

        public static string DaemonBackupPath
        {
            get { return Path.Combine(DockerConfigDir, "daemon.json.bak"); }
        }

        public static List<MirrorOption> GetDefaultMirrors()
        {
            return new List<MirrorOption>
            {
                new MirrorOption { Name = "1ms 毫秒镜像", Url = "https://docker.1ms.run", Tag = "推荐", IsSelected = true },
                new MirrorOption { Name = "DaoCloud 镜像", Url = "https://docker.m.daocloud.io", Tag = "稳定", IsSelected = true },
                new MirrorOption { Name = "DockerProxy", Url = "https://dockerproxy.net", Tag = "常用", IsSelected = true },
                new MirrorOption { Name = "Rat.dev 镜像", Url = "https://hub.rat.dev", Tag = "备用", IsSelected = false },
                new MirrorOption { Name = "轩辕镜像", Url = "https://docker.xuanyuan.me", Tag = "备用", IsSelected = false }
            };
        }

        public List<string> ReadCurrentMirrors(out bool exists)
        {
            exists = File.Exists(DaemonJsonPath);
            var list = new List<string>();
            if (!exists) return list;

            try
            {
                var serializer = new JavaScriptSerializer();
                var dict = serializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(DaemonJsonPath, Encoding.UTF8));
                if (dict != null && dict.ContainsKey("registry-mirrors"))
                {
                    var enumerable = dict["registry-mirrors"] as IEnumerable;
                    if (enumerable != null)
                    {
                        foreach (var item in enumerable)
                        {
                            var s = item == null ? string.Empty : item.ToString().Trim();
                            if (!string.IsNullOrWhiteSpace(s) && !list.Contains(s, StringComparer.OrdinalIgnoreCase))
                            {
                                list.Add(s);
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            return list;
        }

        public string BuildMergedJson(IEnumerable<string> mirrors)
        {
            Dictionary<string, object> root = null;
            if (File.Exists(DaemonJsonPath))
            {
                try
                {
                    var serializer = new JavaScriptSerializer();
                    root = serializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(DaemonJsonPath, Encoding.UTF8));
                }
                catch
                {
                    root = null;
                }
            }

            if (root == null)
            {
                root = new Dictionary<string, object>();
            }

            var cleaned = mirrors
                .Select(m => m.Trim().TrimEnd('/'))
                .Where(m => !string.IsNullOrWhiteSpace(m))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            root["registry-mirrors"] = cleaned;
            return FormatJson(new JavaScriptSerializer().Serialize(root));
        }

        public ActionResult ApplyMirrors(IEnumerable<string> mirrors)
        {
            try
            {
                Directory.CreateDirectory(DockerConfigDir);
                if (File.Exists(DaemonJsonPath))
                {
                    File.Copy(DaemonJsonPath, DaemonBackupPath, true);
                }

                var json = BuildMergedJson(mirrors);
                File.WriteAllText(DaemonJsonPath, json + Environment.NewLine, new UTF8Encoding(false));
                return new ActionResult(true, "已写入 " + DaemonJsonPath + "，原配置已自动备份至 daemon.json.bak。重启 Docker Desktop 后生效。");
            }
            catch (Exception ex)
            {
                return new ActionResult(false, "写入镜像配置失败：" + ex.Message);
            }
        }

        public ActionResult RestoreBackup()
        {
            try
            {
                if (!File.Exists(DaemonBackupPath))
                {
                    return new ActionResult(false, "未找到备份文件 daemon.json.bak。");
                }

                File.Copy(DaemonBackupPath, DaemonJsonPath, true);
                return new ActionResult(true, "已从 daemon.json.bak 恢复原配置。");
            }
            catch (Exception ex)
            {
                return new ActionResult(false, "恢复备份失败：" + ex.Message);
            }
        }

        private static string FormatJson(string raw)
        {
            var sb = new StringBuilder();
            bool inQuotes = false;
            int indent = 0;

            for (int i = 0; i < raw.Length; i++)
            {
                char ch = raw[i];
                if (ch == '"' && (i == 0 || raw[i - 1] != '\\'))
                {
                    inQuotes = !inQuotes;
                    sb.Append(ch);
                    continue;
                }

                if (inQuotes)
                {
                    sb.Append(ch);
                    continue;
                }

                switch (ch)
                {
                    case '{':
                    case '[':
                        sb.Append(ch);
                        sb.AppendLine();
                        indent++;
                        sb.Append(new string(' ', indent * 2));
                        break;
                    case '}':
                    case ']':
                        sb.AppendLine();
                        indent = Math.Max(0, indent - 1);
                        sb.Append(new string(' ', indent * 2));
                        sb.Append(ch);
                        break;
                    case ',':
                        sb.Append(ch);
                        sb.AppendLine();
                        sb.Append(new string(' ', indent * 2));
                        break;
                    case ':':
                        sb.Append(": ");
                        break;
                    default:
                        if (!char.IsWhiteSpace(ch))
                        {
                            sb.Append(ch);
                        }
                        break;
                }
            }

            return sb.ToString();
        }
    }
}
