[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$ErrorActionPreference = "Stop"

Write-Host "==========================================================" -ForegroundColor Yellow
Write-Host "   《杀戮尖塔 2》商店大劫案 (ShopHeist) 一键编译安装脚本" -ForegroundColor Yellow
Write-Host "   目标版本: STS2 v0.115.0  |  前置依赖: STS2-RitsuLib" -ForegroundColor DarkYellow
Write-Host "==========================================================" -ForegroundColor Yellow
Write-Host ""

# ---------------- 1. 检查 .NET 9+ SDK ----------------
Write-Host "[1/4] 正在检查 .NET 9 SDK..." -ForegroundColor Cyan
$dotnetCmd = Get-Command dotnet -ErrorAction SilentlyContinue
$hasNet9 = $false
if ($dotnetCmd) {
    $sdks = & dotnet --list-sdks 2>$null
    foreach ($line in $sdks) {
        if ($line -match '^(9|1[0-9])\.') {
            $hasNet9 = $true
            break
        }
    }
}

if (-not $hasNet9) {
    Write-Host "未检测到 .NET 9.0 (或更高版本) SDK！" -ForegroundColor Red
    Write-Host "官方下载地址: https://dotnet.microsoft.com/download/dotnet/9.0" -ForegroundColor White
    $winget = Get-Command winget -ErrorAction SilentlyContinue
    if ($winget) {
        $ans = Read-Host "是否立刻通过 winget 自动安装 .NET 9 SDK？(输入 Y 回车安装，直接回车退出)"
        if ($ans -match '^[Yy]$') {
            Write-Host "正在调用 winget 安装 Microsoft.DotNet.SDK.9..." -ForegroundColor Yellow
            & winget install -e --id Microsoft.DotNet.SDK.9
            Write-Host "安装完成后，请重新双击 build.bat！" -ForegroundColor Green
            exit 0
        }
    }
    exit 1
}
Write-Host "  ✓ 已检测到 .NET 9+ SDK" -ForegroundColor Green

# ---------------- 2. 扫描所有 Steam 库目录 ----------------
function Get-SteamLibraryRoots {
    $roots = New-Object System.Collections.Generic.List[string]
    $regPaths = @(
        @{ Path = "HKCU:\Software\Valve\Steam"; Name = "SteamPath" },
        @{ Path = "HKLM:\SOFTWARE\WOW6432Node\Valve\Steam"; Name = "InstallPath" },
        @{ Path = "HKLM:\SOFTWARE\Valve\Steam"; Name = "InstallPath" }
    )

    foreach ($rp in $regPaths) {
        try {
            $val = (Get-ItemProperty -Path $rp.Path -Name $rp.Name -ErrorAction SilentlyContinue).($rp.Name)
            if ($val -and (Test-Path $val)) {
                $norm = ($val -replace '/', '\').TrimEnd('\')
                if (-not $roots.Contains($norm)) { $roots.Add($norm) }
            }
        } catch {}
    }

    # 解析 libraryfolders.vdf 找出分散在各盘符的 Steam 库
    $initialCount = $roots.Count
    for ($i = 0; $i -lt $initialCount; $i++) {
        $vdf = Join-Path $roots[$i] "steamapps\libraryfolders.vdf"
        if (Test-Path $vdf) {
            $content = Get-Content -Path $vdf -Raw -ErrorAction SilentlyContinue
            $matches = [regex]::Matches($content, '"path"\s+"([^"]+)"')
            foreach ($m in $matches) {
                $libPath = ($m.Groups[1].Value -replace '\\\\', '\').TrimEnd('\')
                if ((Test-Path $libPath) -and (-not $roots.Contains($libPath))) {
                    $roots.Add($libPath)
                }
            }
        }
    }

    # 兜底扫描常见盘符常见路径
    foreach ($drive in @("C", "D", "E", "F", "G", "H")) {
        foreach ($suffix in @("Program Files (x86)\Steam", "Program Files\Steam", "Steam", "SteamLibrary", "Games\SteamLibrary")) {
            $cand = "${drive}:\${suffix}"
            if ((Test-Path $cand) -and (-not $roots.Contains($cand))) {
                $roots.Add($cand)
            }
        }
    }
    return $roots
}

Write-Host "[2/4] 正在自动查找《杀戮尖塔 2》安装目录..." -ForegroundColor Cyan
$steamLibs = Get-SteamLibraryRoots
$sts2Dir = $null

foreach ($lib in $steamLibs) {
    $cand = Join-Path $lib "steamapps\common\Slay the Spire 2"
    if (Test-Path (Join-Path $cand "data_sts2_windows_x86_64\sts2.dll")) {
        $sts2Dir = $cand
        break
    }
}

if (-not $sts2Dir) {
    Write-Host "未能自动定位《杀戮尖塔 2》目录。" -ForegroundColor Yellow
    $manual = Read-Host "请直接把【Slay the Spire 2】文件夹拖进此窗口，然后按回车"
    $manual = $manual.Trim().Trim('"')
    if (Test-Path (Join-Path $manual "data_sts2_windows_x86_64\sts2.dll")) {
        $sts2Dir = $manual
    } else {
        Write-Host "找不到 $manual\data_sts2_windows_x86_64\sts2.dll，请确认拖入的是游戏根目录。" -ForegroundColor Red
        exit 1
    }
}
Write-Host "  ✓ 找到游戏目录: $sts2Dir" -ForegroundColor Green

# ---------------- 3. 自动查找 STS2-RitsuLib ----------------
Write-Host "[3/4] 正在自动查找创意工坊前置 STS2-RitsuLib (3747602295)..." -ForegroundColor Cyan
$ritsuDir = $null
$searchBases = New-Object System.Collections.Generic.List[string]

foreach ($lib in $steamLibs) {
    $ws = Join-Path $lib "steamapps\workshop\content\2868840\3747602295"
    if (Test-Path $ws) { $searchBases.Add($ws) }
}
$localModRitsu = Join-Path $sts2Dir "mods\STS2-RitsuLib"
if (Test-Path $localModRitsu) { $searchBases.Add($localModRitsu) }

foreach ($base in $searchBases) {
    foreach ($sub in @("compat\0.115.0", "compat\0.114.0", "")) {
        $cand = if ($sub) { Join-Path $base $sub } else { $base }
        if (Test-Path (Join-Path $cand "STS2-RitsuLib.dll")) {
            $ritsuDir = $cand
            break
        }
    }
    if ($ritsuDir) { break }
}

if (-not $ritsuDir) {
    Write-Host "未能自动找到 STS2-RitsuLib.dll！" -ForegroundColor Yellow
    Write-Host "请先在 Steam 创意工坊订阅 RitsuLib (ID: 3747602295) 并等待下载完成。" -ForegroundColor White
    $manualRitsu = Read-Host "如果你已手动下载，也可以把包含 STS2-RitsuLib.dll 的文件夹拖进此窗口后回车（留空退出）"
    $manualRitsu = $manualRitsu.Trim().Trim('"')
    if ($manualRitsu -and (Test-Path (Join-Path $manualRitsu "STS2-RitsuLib.dll"))) {
        $ritsuDir = $manualRitsu
    } else {
        exit 1
    }
}
Write-Host "  ✓ 找到 RitsuLib: $ritsuDir" -ForegroundColor Green

# ---------------- 4. 执行编译并自动复制到 mods/ShopHeist ----------------
Write-Host "[4/4] 正在编译 ShopHeist (Release)..." -ForegroundColor Cyan
$projectPath = Join-Path $PSScriptRoot "ShopHeist.csproj"
$logFile = Join-Path $PSScriptRoot "build_error.log"

$buildOutput = & dotnet build $projectPath -c Release `
    "-p:Sts2Dir=$sts2Dir" `
    "-p:RitsuLibDir=$ritsuDir" 2>&1

$exitCode = $LASTEXITCODE
$outputText = ($buildOutput | Out-String)

if ($exitCode -ne 0) {
    Write-Host ""
    Write-Host "✗ 编译失败！完整日志已保存到: $logFile" -ForegroundColor Red
    [System.IO.File]::WriteAllText($logFile, $outputText, [System.Text.Encoding]::UTF8)

    $errorLines = $buildOutput | Where-Object { $_ -match 'error\s+[A-Z0-9]+:' -or $_ -match '找不到' }
    if ($errorLines) {
        Write-Host "--- 关键报错摘要 ---" -ForegroundColor Yellow
        $errorLines | ForEach-Object { Write-Host $_ -ForegroundColor Red }
    } else {
        Write-Host $outputText -ForegroundColor Red
    }

    try {
        $clipText = if ($errorLines) { ($errorLines | Out-String) } else { $outputText }
        Set-Clipboard -Value $clipText
        Write-Host ""
        Write-Host "★ 已自动把报错内容复制到剪贴板！直接回聊天窗口按 Ctrl+V 粘贴发给我即可秒修！" -ForegroundColor Green
    } catch {
        Write-Host "请把上面红色报错文字或 build_error.log 的内容发给我即可秒修！" -ForegroundColor Yellow
    }
    exit $exitCode
}

$installedDll = Join-Path $sts2Dir "mods\ShopHeist\ShopHeist.dll"
$installedJson = Join-Path $sts2Dir "mods\ShopHeist\ShopHeist.json"

Write-Host ""
if ((Test-Path $installedDll) -and (Test-Path $installedJson)) {
    Write-Host "==========================================================" -ForegroundColor Green
    Write-Host "  ✓ 编译并安装成功！" -ForegroundColor Green
    Write-Host "  安装位置: $sts2Dir\mods\ShopHeist\" -ForegroundColor White
    Write-Host "  启动游戏后，在模组列表中勾选【商店大劫案 / Shop Heist】" -ForegroundColor White
    Write-Host "  和【STS2-RitsuLib】即可畅玩（支持单人 & 多人联机）！" -ForegroundColor White
    Write-Host "==========================================================" -ForegroundColor Green
} else {
    Write-Host "编译完成，但未在预期路径检测到产物，请检查输出日志:" -ForegroundColor Yellow
    Write-Host $outputText
}
