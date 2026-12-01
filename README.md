# 🐳 Docker Deployer — Windows 一键部署 Docker 桌面助手

> ✨ 轻量、现代、开箱即用的 Windows Docker 一键部署与常用容器管理工具。双击根目录 `DockerDeployer.exe` 即可启动，零额外运行时依赖，告别繁琐的命令行排查与手工配置。

## 🌟 项目亮点

- 🎨 **现代深色 UI 设计**
  采用深蓝灰卡片式布局、自定义无边框标题栏与实时控制台输出抽屉，兼顾颜值与实用性。
- 🩺 **启动即体检，状态一目了然**
  自动检测 Windows 系统版本、管理员权限、WSL 2 引擎、Docker Desktop 安装状态、守护进程连通性、`winget` 可用性以及本地镜像源配置情况。
- ⚡ **四步串联一键部署，也支持单步执行**
  - **步骤 1 🐧 启用 WSL 2 与虚拟机平台**：自动调用 `wsl --install --no-distribution`，失败时自动回退 DISM 启用所需系统特性。
  - **步骤 2 📦 下载并安装 Docker Desktop**：支持**官方直链下载**（带实时进度条与本地缓存复用，默认缓存至 `E:\gemini`）和 **`winget` 命令行安装**两种模式，安装时自动启用 WSL 2 后端。
  - **步骤 3 🚀 写入国内镜像加速配置**：一键配置 `%USERPROFILE%\.docker\daemon.json`，自动保留 `.bak` 备份且只合并 `registry-mirrors` 字段，不破坏你已有的其他 Docker 配置。
  - **步骤 4 ✅ 启动并校验引擎**：自动拉起 Docker Desktop 并轮询 `docker info`，确认引擎真正就绪。
- 🪞 **可视化镜像加速管理器**
  内置多组常用国内镜像源（`docker.1ms.run`、`docker.m.daocloud.io`、`dockerproxy.net`、`hub.rat.dev`、`docker.xuanyuan.me`），支持自定义镜像地址、实时预览格式化后的 `daemon.json`，并提供一键备份恢复与快捷打开 `.docker` 目录。
- 🧩 **常用容器模板一键拉起**
  内置 5 套高频服务模板，填好容器名、映射端口和初始密码即可实时预览 `docker-compose.yml`，支持直接 `docker compose up -d` 启动或仅导出编排文件：
  - 🌐 **Nginx** (`nginx:alpine`) — 静态站点与反向代理
  - ⚡ **Redis 7** (`redis:7-alpine`) — 高性能内存缓存
  - 🗄️ **MySQL 8** (`mysql:8.0`) — 标准关系型数据库
  - 🐘 **PostgreSQL 16** (`postgres:16-alpine`) — 现代化开源数据库
  - 🖥️ **Portainer CE** (`portainer/portainer-ce:latest`) — Docker 网页可视化管理面板
- 📜 **完整运行日志与一键提权**
  所有命令输出带时间戳实时回显，支持一键复制与清空；非管理员启动时，左下角提供一键以管理员身份重启入口。

## 📂 目录结构

```text
docker-deployer/
├── DockerDeployer.exe   # 🚀 可直接双击运行的独立桌面程序（约 91 KB）
├── README.md            # 📖 项目说明与使用指南
├── AGENTS.md            # 🤖 项目规则与开发约束
├── build.cmd            # 🛠️ CMD 一键构建脚本
└── src/                 # 💻 C# WPF (.NET Framework 4.8) 源码与图标资源
```

## 💻 运行环境

- 🪟 Windows 10（2004 及以上）或 Windows 11（64 位）
- 📦 系统内置 .NET Framework 4.8（Windows 10/11 默认自带，无需额外安装运行库）
- 🔐 启用 WSL 2 或执行静默安装时需要管理员权限（可在软件左下角一键提权重启）

## 🚀 快速开始

1. 下载本仓库或直接获取根目录下的 `DockerDeployer.exe`。
2. 双击运行 `DockerDeployer.exe`，软件会自动完成首轮环境体检。
3. 点击顶部 **⚡ 一键全自动部署**，或按需要单步执行 WSL 2 启用、Docker Desktop 安装、镜像加速配置与引擎校验。
4. Docker 就绪后，可切到 **快捷容器** 页面一键部署 Nginx / Redis / MySQL / PostgreSQL / Portainer。

## 🛠️ 本地重新构建（CMD）

无需安装 Visual Studio 或第三方 NuGet 包，直接在项目根目录通过 CMD 运行：

```bat
build.cmd
```

脚本会调用 Windows 自带的 MSBuild 4.8 完成编译、清理临时目录，并将最新的 `DockerDeployer.exe` 直接输出到项目根目录。
