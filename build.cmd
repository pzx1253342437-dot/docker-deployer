@echo off
setlocal
cd /d "%~dp0"

set MSBUILD=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe
if not exist "%MSBUILD%" set MSBUILD=%WINDIR%\Microsoft.NET\Framework\v4.0.30319\MSBuild.exe
if not exist "%MSBUILD%" (
  echo [ERROR] MSBuild.exe not found. Please ensure .NET Framework 4.8 is installed.
  exit /b 1
)

if exist "%~dp0src\_build_tmp" rmdir /s /q "%~dp0src\_build_tmp"
if exist "%~dp0src\_obj_tmp" rmdir /s /q "%~dp0src\_obj_tmp"
if exist "%~dp0src\bin" rmdir /s /q "%~dp0src\bin"
if exist "%~dp0src\obj" rmdir /s /q "%~dp0src\obj"

echo Building DockerDeployer.exe into project root...
"%MSBUILD%" "%~dp0src\DockerDeployer.csproj" /nologo /v:minimal /t:Rebuild /p:Configuration=Release /p:Platform=AnyCPU
if errorlevel 1 (
  echo [ERROR] Build failed.
  exit /b 1
)

if not exist "%~dp0src\_build_tmp\DockerDeployer.exe" (
  echo [ERROR] Built executable not found.
  exit /b 1
)

copy /y "%~dp0src\_build_tmp\DockerDeployer.exe" "%~dp0DockerDeployer.exe" >nul
if errorlevel 1 (
  echo [ERROR] Failed to copy DockerDeployer.exe to project root. Close running instance first.
  exit /b 1
)

rmdir /s /q "%~dp0src\_build_tmp"
rmdir /s /q "%~dp0src\_obj_tmp"
echo [OK] Built %~dp0DockerDeployer.exe
exit /b 0
