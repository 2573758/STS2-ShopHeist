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
        $sts2Dir = $cand.TrimEnd('\')
        break
    }
}

if (-not $sts2Dir) {
    Write-Host "未能自动定位《杀戮尖塔 2》目录。" -ForegroundColor Yellow
    $manual = Read-Host "请直接把【Slay the Spire 2】文件夹拖进此窗口，然后按回车"
    $manual = $manual.Trim().Trim('"').TrimEnd('\')
    if (Test-Path (Join-Path $manual "data_sts2_windows_x86_64\sts2.dll")) {
        $sts2Dir = $manual
    } else {
        Write-Host "找不到 $manual\data_sts2_windows_x86_64\sts2.dll，请确认拖入的是游戏根目录。" -ForegroundColor Red
        exit 1
    }
}
Write-Host "  ✓ 找到游戏目录: $sts2Dir" -ForegroundColor Green

# ---------------- 3. 检查游戏内前置 STS2-RitsuLib（非阻塞） ----------------
Write-Host "[3/4] 正在检查前置依赖 STS2-RitsuLib..." -ForegroundColor Cyan
$workshopRitsuDir = $null
foreach ($lib in $steamLibs) {
    $ws = Join-Path $lib "steamapps\workshop\content\2868840\3747602295"
    if (Test-Path (Join-Path $ws "STS2-RitsuLib.dll")) {
        $workshopRitsuDir = $ws
        break
    }
}

$localModRitsuDir = Join-Path $sts2Dir "mods\STS2-RitsuLib"
$hasLocalRitsu = Test-Path (Join-Path $localModRitsuDir "STS2-RitsuLib.dll")
$deployLocalRitsuLib = $false

if ($workshopRitsuDir) {
    Write-Host "  ✓ 已检测到 Steam 创意工坊版 STS2-RitsuLib: $workshopRitsuDir" -ForegroundColor Green
    Write-Host "    （编译期将自动从 NuGet 拉取完整 SDK，不会重复覆盖本地 mods 目录）" -ForegroundColor DarkGray
} elseif ($hasLocalRitsu) {
    $deployLocalRitsuLib = $true
    Write-Host "  ✓ 已检测到本地版前置: $localModRitsuDir（本次编译会同步更新至 v0.6.27）" -ForegroundColor Green
} else {
    $deployLocalRitsuLib = $true
    Write-Host "  ℹ 未检测到创意工坊版 RitsuLib，编译时将通过官方 NuGet 自动部署完整前置到:" -ForegroundColor Yellow
    Write-Host "    $localModRitsuDir" -ForegroundColor White
}

# ---------------- 4. 执行编译并自动安装到 mods/ ----------------
Write-Host "[4/4] 正在还原 NuGet 依赖 (STS2.RitsuLib 0.6.27) 并编译 ShopHeist (Release)..." -ForegroundColor Cyan
Write-Host "      （首次编译需要下载 NuGet 包，请耐心等待几秒）" -ForegroundColor DarkGray
$projectPath = Join-Path $PSScriptRoot "ShopHeist.csproj"
$logFile = Join-Path $PSScriptRoot "build_error.log"

$dotnetArgs = @(
    "build", $projectPath,
    "-c", "Release",
    "-p:Sts2Dir=$sts2Dir"
)
if ($deployLocalRitsuLib) {
    $dotnetArgs += "-p:RitsuLibAutoCopy=true"
    $dotnetArgs += "-p:RitsuLibDeployDir=$localModRitsuDir"
} else {
    $dotnetArgs += "-p:RitsuLibAutoCopy=false"
}

# 在 Windows PowerShell 5.1 下临时放开 ErrorActionPreference，避免原生命令写 stderr 直接中止而漏掉错误日志
$prevEap = $ErrorActionPreference
$ErrorActionPreference = "Continue"
$rawOutput = & dotnet @dotnetArgs 2>&1
$exitCode = $LASTEXITCODE
$ErrorActionPreference = $prevEap

$outputLines = $rawOutput | ForEach-Object { $_.ToString() }
$outputText = ($outputLines -join [Environment]::NewLine)

if ($exitCode -ne 0) {
    Write-Host ""
    Write-Host "✗ 编译失败！完整日志已保存到: $logFile" -ForegroundColor Red
    [System.IO.File]::WriteAllText($logFile, $outputText, [System.Text.Encoding]::UTF8)

    $errorLines = $outputLines | Where-Object { $_ -match 'error\s+[A-Z0-9]+:|:\s*error\s|找不到|NU[0-9]{4}:' }
    if ($errorLines) {
        Write-Host "--- 关键报错摘要 ---" -ForegroundColor Yellow
        $errorLines | ForEach-Object { Write-Host $_ -ForegroundColor Red }
    } else {
        Write-Host $outputText -ForegroundColor Red
    }

    try {
        $clipText = if ($errorLines) { ($errorLines -join [Environment]::NewLine) } else { $outputText }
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
$installedRitsuLoader = Join-Path $localModRitsuDir "STS2-RitsuLib.dll"

Write-Host ""
if ((Test-Path $installedDll) -and (Test-Path $installedJson)) {
    Write-Host "==========================================================" -ForegroundColor Green
    Write-Host "  ✓ 编译并安装成功！" -ForegroundColor Green
    Write-Host "  已安装 Mod: $sts2Dir\mods\ShopHeist\" -ForegroundColor White
    if ($deployLocalRitsuLib -and (Test-Path $installedRitsuLoader)) {
        Write-Host "  已自动部署前置: $localModRitsuDir\" -ForegroundColor White
        Write-Host "  （提示：若以后在 Steam 创意工坊订阅了 RitsuLib，可删除本地 mods\STS2-RitsuLib 以免重复）" -ForegroundColor DarkGray
    } elseif ($workshopRitsuDir) {
        Write-Host "  前置依赖: 已检测到 Steam 创意工坊版 STS2-RitsuLib" -ForegroundColor White
    }
    Write-Host "  启动游戏后，在模组列表中勾选【商店大劫案 / Shop Heist】" -ForegroundColor White
    Write-Host "  和【RitsuLib】即可畅玩（支持单人 & 多人联机）！" -ForegroundColor White
    Write-Host "==========================================================" -ForegroundColor Green
} else {
    Write-Host "编译完成，但未在预期路径检测到产物，请检查输出日志:" -ForegroundColor Yellow
    Write-Host $outputText
}
