$ErrorActionPreference = 'Stop'

try {
    $Host.UI.RawUI.WindowTitle = "《废都物语》高清重制版 启动器"
} catch {}

$Root = Split-Path -Parent $PSScriptRoot

$serverScript = Join-Path $Root "server.ps1"
$indexHtml    = Join-Path $Root "index.html"
if (-not ((Test-Path -LiteralPath $serverScript) -and (Test-Path -LiteralPath $indexHtml))) {
    Write-Host ""
    Write-Host "============================================================" -ForegroundColor Red
    Write-Host "  【提示】未检测到游戏核心文件！" -ForegroundColor Red
    Write-Host ""
    Write-Host "  请先将整个压缩包“全部解压”到电脑的文件夹中，" -ForegroundColor Yellow
    Write-Host "  然后再进入解压后的文件夹双击「开始游戏.bat」。" -ForegroundColor Yellow
    Write-Host "  （请不要在压缩软件窗口里直接双击运行！）" -ForegroundColor Yellow
    Write-Host "============================================================" -ForegroundColor Red
    Write-Host ""
    exit 1
}

$dbJson   = Join-Path $Root "data\database.json"
$soundDir = Join-Path $Root "assets_original\Sound"
if (-not ((Test-Path -LiteralPath $dbJson) -and (Test-Path -LiteralPath $soundDir))) {
    Write-Host ""
    Write-Host "[提示] 尚未检测到已提取的原版游戏数据（data\ 或 assets_original\Sound\），正在启动一键提取器..." -ForegroundColor Yellow
    Write-Host "请在弹窗中选择您电脑上的原版《废都物语》游戏目录（如 Ruina\game）。" -ForegroundColor Cyan
    Write-Host ""

    $extractScript = Join-Path $PSScriptRoot "extract_ruina.ps1"
    if (-not (Test-Path -LiteralPath $extractScript)) {
        Write-Host "[错误] 缺少提取器脚本：tools\extract_ruina.ps1，请重新完整解压游戏包。" -ForegroundColor Red
        exit 1
    }

    & powershell.exe -NoProfile -ExecutionPolicy Bypass -STA -File $extractScript -NoLaunchPrompt
    if ($LASTEXITCODE -ne 0) {
        Write-Host ""
        Write-Host "[提示] 未完成原版数据提取，无法启动游戏。您也可以稍后单独双击「提取原版游戏数据.bat」。" -ForegroundColor Yellow
        exit 1
    }
}

$hdManifest       = Join-Path $Root "assets_hd\manifest.json"
$hdNestedManifest = Join-Path $Root "assets_hd\assets_hd\manifest.json"
if (-not (Test-Path -LiteralPath $hdManifest)) {
    Write-Host ""
    Write-Host "============================================================" -ForegroundColor Yellow
    Write-Host "  【提示】未检测到高清资源包（assets_hd\manifest.json）！" -ForegroundColor Yellow
    Write-Host ""
    if (Test-Path -LiteralPath $hdNestedManifest) {
        Write-Host "  检测到多套了一层目录：assets_hd\assets_hd\manifest.json" -ForegroundColor Red
        Write-Host "  请将里层 assets_hd\ 中的所有文件移动到外层 assets_hd\ 中，" -ForegroundColor Yellow
        Write-Host "  确保路径为 assets_hd\manifest.json 后再重新启动游戏。" -ForegroundColor Yellow
    } else {
        Write-Host "  请先从 GitHub Releases 下载高清资源包（assets_hd.zip），" -ForegroundColor White
        Write-Host "  并将其解压到当前目录下的 assets_hd\ 文件夹中后再启动游戏。" -ForegroundColor White
    }
    Write-Host "============================================================" -ForegroundColor Yellow
    Write-Host ""
    exit 1
}

Write-Host ""
Write-Host "正在启动《废都物语》高清重制版，请稍候..." -ForegroundColor Green
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $serverScript -Port 28765 -OpenBrowser
if ($LASTEXITCODE -ne 0) {
    Write-Host ""
    Write-Host "[提示] 游戏服务已退出或启动遇到问题，请查看上方提示信息。" -ForegroundColor Yellow
    exit 1
}

exit 0
