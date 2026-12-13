param(
    [string]$GameDir = "",
    [switch]$NoLaunchPrompt
)

$ErrorActionPreference = 'Stop'
try {
    $Host.UI.RawUI.WindowTitle = "《废都物语》高清重制版 — 原版数据一键提取器"
} catch {}
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8

$root = Split-Path -Parent $PSScriptRoot
Add-Type -AssemblyName System.Windows.Forms
[System.Windows.Forms.Application]::EnableVisualStyles()

function Resolve-RuinaGameDir {
    param([string]$Candidate)
    if ([string]::IsNullOrWhiteSpace($Candidate)) { return $null }
    $Candidate = $Candidate.Trim().Trim('"')
    if (-not (Test-Path -LiteralPath $Candidate -PathType Container)) { return $null }

    if ((Test-Path -LiteralPath (Join-Path $Candidate "RPG_RT.ldb")) -and
        (Test-Path -LiteralPath (Join-Path $Candidate "RPG_RT.lmt"))) {
        return (Resolve-Path -LiteralPath $Candidate).Path
    }

    $subGame = Join-Path $Candidate "game"
    if ((Test-Path -LiteralPath (Join-Path $subGame "RPG_RT.ldb")) -and
        (Test-Path -LiteralPath (Join-Path $subGame "RPG_RT.lmt"))) {
        return (Resolve-Path -LiteralPath $subGame).Path
    }

    return $null
}

$resolvedGameDir = $null
if ($GameDir) {
    $resolvedGameDir = Resolve-RuinaGameDir $GameDir
    if (-not $resolvedGameDir) {
        Write-Error "指定的目录中未找到原版游戏文件 (RPG_RT.ldb / RPG_RT.lmt)：$GameDir"
        exit 1
    }
} else {
    Write-Host "============================================================" -ForegroundColor Cyan
    Write-Host "  《废都物语》高清重制版 — 原版游戏数据一键提取器" -ForegroundColor Cyan
    Write-Host "============================================================" -ForegroundColor Cyan
    Write-Host ""
    Write-Host "请在弹出的窗口中，选择原版《废都物语》游戏所在文件夹"
    Write-Host "（即包含 RPG_RT.ldb、RPG_RT.lmt 和 Map*.lmu 的目录，通常为 Ruina\game）。"
    Write-Host ""

    while (-not $resolvedGameDir) {
        $dialog = New-Object System.Windows.Forms.FolderBrowserDialog
        $dialog.Description = "请选择原版《废都物语》游戏目录（包含 RPG_RT.ldb 的文件夹，或 Ruina 根目录）"
        $dialog.ShowNewFolderButton = $false

        $owner = New-Object System.Windows.Forms.Form
        $owner.TopMost = $true
        $result = $dialog.ShowDialog($owner)
        $owner.Dispose()

        if ($result -ne [System.Windows.Forms.DialogResult]::OK) {
            Write-Host "已取消提取。" -ForegroundColor Yellow
            exit 1
        }

        $picked = $dialog.SelectedPath
        $resolvedGameDir = Resolve-RuinaGameDir $picked
        if (-not $resolvedGameDir) {
            [System.Windows.Forms.MessageBox]::Show(
                "在所选目录中未找到 RPG_RT.ldb 与 RPG_RT.lmt：`n$picked`n`n请确认您选择的是原版《废都物语》PC 版游戏目录（例如 Ruina\game）。",
                "未检测到原版游戏文件",
                [System.Windows.Forms.MessageBoxButtons]::OK,
                [System.Windows.Forms.MessageBoxIcon]::Warning
            ) | Out-Null
        }
    }
}

Write-Host "已定位原版游戏目录：$resolvedGameDir" -ForegroundColor Green
Write-Host "输出目标目录：$root" -ForegroundColor Green
Write-Host ""
Write-Host "正在编译并运行提取器（首次编译约需 1-3 秒）..." -ForegroundColor Yellow

$csPath = Join-Path $PSScriptRoot "ExtractRuina.cs"
Add-Type -Path $csPath -ReferencedAssemblies @("System.Drawing", "System.Web.Extensions")

[RuinaExtractor]::RunAll($resolvedGameDir, $root)

$dbOk = Test-Path -LiteralPath (Join-Path $root "data\database.json")
$lmtOk = Test-Path -LiteralPath (Join-Path $root "data\maptree.json")
$mapCount = @(Get-ChildItem -LiteralPath (Join-Path $root "data\maps") -Filter "Map*.json" -ErrorAction SilentlyContinue).Count

if (-not ($dbOk -and $lmtOk -and $mapCount -gt 0)) {
    Write-Error "提取结果不完整，请检查原版游戏目录文件是否损坏。"
    exit 1
}

Write-Host ""
Write-Host "============================================================" -ForegroundColor Green
Write-Host "  提取成功！已生成 data/（含 $mapCount 张地图）与 assets_original/" -ForegroundColor Green
Write-Host "============================================================" -ForegroundColor Green

$hdOk = Test-Path -LiteralPath (Join-Path $root "assets_hd\manifest.json")
if (-not $hdOk) {
    Write-Host ""
    Write-Host "[提示] 尚未检测到高清资源包 (assets_hd\manifest.json)。" -ForegroundColor Yellow
    Write-Host "请将 Releases 中下载的高清资源包 (assets_hd.zip) 解压到本目录下的 assets_hd\ 文件夹，然后再双击「开始游戏.bat」。" -ForegroundColor Yellow
    if (-not $NoLaunchPrompt -and -not $GameDir) {
        [System.Windows.Forms.MessageBox]::Show(
            "原版数据与素材已成功提取到 data\ 和 assets_original\！`n`n注意：当前尚未检测到高清资源包 (assets_hd\manifest.json)。`n请将高清资源包解压到本目录下的 assets_hd\ 文件夹后，再双击「开始游戏.bat」开始游玩。",
            "提取完成",
            [System.Windows.Forms.MessageBoxButtons]::OK,
            [System.Windows.Forms.MessageBoxIcon]::Information
        ) | Out-Null
    }
} elseif (-not $NoLaunchPrompt -and -not $GameDir) {
    $ans = [System.Windows.Forms.MessageBox]::Show(
        "原版数据与素材已全部提取完成（共 $mapCount 张地图），且高清资源包已就绪！`n`n是否立即启动《废都物语高清重制版》？",
        "提取完成 — 准备开玩",
        [System.Windows.Forms.MessageBoxButtons]::YesNo,
        [System.Windows.Forms.MessageBoxIcon]::Question
    )
    if ($ans -eq [System.Windows.Forms.DialogResult]::Yes) {
        $launcher = Join-Path $root "开始游戏.bat"
        Start-Process -FilePath $launcher -WorkingDirectory $root
    }
}
