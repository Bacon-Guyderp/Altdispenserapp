@echo off
rem Installs everything into this folder on the first run, then starts the program.
setlocal
cd /d "%~dp0"
set "UV_PYTHON_INSTALL_DIR=%CD%\.runtime\python"
set "UV=%CD%\.runtime\uv.exe"

if not exist .venv\installed.txt goto setup
fc /b requirements.txt .venv\installed.txt >nul 2>&1
if not errorlevel 1 goto run

:setup
if exist "%UV%" goto install
echo Downloading the installer...
powershell -NoProfile -ExecutionPolicy Bypass -Command "$ErrorActionPreference='Stop'; $ProgressPreference='SilentlyContinue'; [Net.ServicePointManager]::SecurityProtocol='Tls12'; New-Item -ItemType Directory -Force .runtime | Out-Null; Invoke-WebRequest -UseBasicParsing https://github.com/astral-sh/uv/releases/latest/download/uv-x86_64-pc-windows-msvc.zip -OutFile .runtime\uv.zip; Expand-Archive -Force .runtime\uv.zip .runtime; Remove-Item .runtime\uv.zip"
if errorlevel 1 goto failed

:install
echo Setting up. This downloads a few GB and only happens once.
if not exist .venv\Scripts\python.exe "%UV%" venv --python 3.13 .venv
if errorlevel 1 goto failed
"%UV%" pip install --python .venv --torch-backend=auto "torch>=2.6,<3" torchvision
if errorlevel 1 goto failed
"%UV%" pip install --python .venv -r requirements.txt
if errorlevel 1 goto failed
copy /y requirements.txt .venv\installed.txt >nul

:run
.venv\Scripts\python.exe app.py %*
if errorlevel 1 goto failed
exit /b 0

:failed
echo.
echo Something went wrong. The messages above say what.
if not defined CI pause
exit /b 1
