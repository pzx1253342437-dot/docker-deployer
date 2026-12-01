# docker-deployer 项目规则

## 项目目标

构建一个面向 Windows 的一键部署 Docker 桌面应用，界面现代美观，同时满足以下交付要求：

- 项目根目录包含 `README.md` 与 `AGENTS.md`
- 独立可执行文件 `DockerDeployer.exe` 放在项目根目录，不放在 `dist/` 或外部目录
- 支持环境体检、WSL 2 启用、Docker Desktop 下载/安装、国内镜像加速配置以及常用容器快捷部署

## 硬性约束

- 所有构建脚本与系统命令均遵循 CMD 语法或通用 CLI，不编写 PowerShell 脚本（`.ps1`）或 PowerShell 特有语法
- 默认下载目录与容器工作目录优先使用 `E:\gemini`，不默认写入 C 盘根目录或 `.gemini` 目录
- 单文件发布产物必须输出到项目根目录 `DockerDeployer.exe`，根目录保持整洁，不散落中间 `.dll` 或 `.pdb`
- 所有外部命令执行均异步运行并实时回传日志，禁止阻塞 UI 线程
- 修改 `%USERPROFILE%\.docker\daemon.json` 前必须自动保留 `.bak` 备份，且仅合并 `registry-mirrors` 字段，不粗暴覆盖用户的其他配置项

## 技术栈与目录

- 技术栈：C# + WPF（.NET Framework 4.8 + Windows 内置 MSBuild 4.8，零第三方依赖，避免 .NET 10 CET 兼容报错，单文件 exe 输出）
- `DockerDeployer.exe` 根目录可执行文件
- `build.cmd` CMD 构建脚本
- `src/` WPF 源码与图标
- `memory/` 项目记忆目录

## 记忆索引

- 入口文件：`memory/MEMORY.md`
- 修改代码或发布前先读 `memory/MEMORY.md`，按需读取专题记忆
