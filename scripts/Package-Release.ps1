# 摇人器 CIPX 插件包打包脚本
# 用法: ./scripts/Package-Release.ps1 -Version 0.1.0.0 [-OutputDirectory <dir>]
# 产出: <OutputDirectory>/<Version>/YaoRen.Plugin.cipx 与 release-notes.md（含 MD5）

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+\.[0-9]+$')]
    [string]$Version,

    [string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

if ($env:OS -ne 'Windows_NT') { throw 'Packaging requires Windows (.NET SDK + Windows targeting packs).' }
$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $repositoryRoot 'artifacts\release'
}

$OutputDirectory = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$releaseDirectory = Join-Path $OutputDirectory $Version
$pluginDirectory = Join-Path $releaseDirectory 'plugin'
$cipxPath = Join-Path $releaseDirectory 'YaoRen.Plugin.cipx'
$releaseNotePath = Join-Path $releaseDirectory 'release-notes.md'
$projectPath = Join-Path $repositoryRoot 'YaoRen.Plugin\YaoRen.Plugin.csproj'

[xml]$projectDefinition = Get-Content -LiteralPath $projectPath
$targetFramework = $projectDefinition.SelectSingleNode('/Project/PropertyGroup/TargetFramework').InnerText
if ([string]::IsNullOrWhiteSpace($targetFramework)) {
    throw "No TargetFramework was found in $projectPath"
}

if (Test-Path -LiteralPath $releaseDirectory) {
    throw "Output directory already exists: $releaseDirectory. Choose a different -OutputDirectory or remove it first."
}

New-Item -ItemType Directory -Path $pluginDirectory -Force | Out-Null

Push-Location $repositoryRoot
try {
    dotnet restore 'YaoRen.Plugin\YaoRen.Plugin.csproj'
    if ($LASTEXITCODE -ne 0) { throw 'Failed to restore YaoRen.Plugin.' }

    dotnet build 'YaoRen.Plugin\YaoRen.Plugin.csproj' --configuration Release --no-restore --nologo `
        "-p:Version=$Version"
    if ($LASTEXITCODE -ne 0) { throw 'Failed to build YaoRen.Plugin.' }
}
finally {
    Pop-Location
}

$pluginBuildDirectory = Join-Path $repositoryRoot "YaoRen.Plugin\bin\Release\$targetFramework"
if (-not (Test-Path -LiteralPath $pluginBuildDirectory -PathType Container)) {
    throw "Plugin build output not found: $pluginBuildDirectory"
}

# 收集构建产物（排除 pdb 调试符号）
$pluginBuildFiles = @(Get-ChildItem -LiteralPath $pluginBuildDirectory -File | Where-Object { $_.Extension -ne '.pdb' })
if ($pluginBuildFiles.Count -eq 0) {
    throw "Plugin build output is empty: $pluginBuildDirectory"
}
Copy-Item -LiteralPath $pluginBuildFiles.FullName -Destination $pluginDirectory

# 校验并写入清单版本号
$manifestPath = Join-Path $pluginDirectory 'manifest.yml'
if (-not (Test-Path -LiteralPath $manifestPath -PathType Leaf)) {
    throw "Built plugin manifest not found: $manifestPath"
}

$manifest = Get-Content -LiteralPath $manifestPath -Raw
if ($manifest -notmatch '(?m)^version: .*$') {
    throw "No version field was found in $manifestPath"
}
[System.IO.File]::WriteAllText(
    $manifestPath,
    [regex]::Replace($manifest, '(?m)^version: .*$', "version: $Version"),
    [System.Text.UTF8Encoding]::new($false))

# 压缩为 cipx（cipx 本质是 zip）
$pluginContents = @(Get-ChildItem -LiteralPath $pluginDirectory -Force)
if ($pluginContents.Count -eq 0) {
    throw 'Plugin package output is empty.'
}
$zipPath = Join-Path $releaseDirectory 'YaoRen.Plugin.zip'
Compress-Archive -Path $pluginContents.FullName -DestinationPath $zipPath -CompressionLevel Optimal
Move-Item -LiteralPath $zipPath -Destination $cipxPath

# 校验 cipx 关键内容
Add-Type -AssemblyName System.IO.Compression.FileSystem
$cipxArchive = [System.IO.Compression.ZipFile]::OpenRead($cipxPath)
try {
    foreach ($name in 'YaoRen.Plugin.dll', 'manifest.yml', 'icon.png', 'README.md') {
        $entry = $cipxArchive.GetEntry($name)
        if (!$entry -or $entry.Length -eq 0) {
            throw "Missing or empty file at the CIPX root: $name"
        }
    }
    if ($cipxArchive.Entries.FullName -match '\.pdb$') {
        throw 'Debug symbols must not be included in the CIPX.'
    }
}
finally {
    $cipxArchive.Dispose()
}

# MD5 与发布说明
$cipxMd5 = (Get-FileHash -LiteralPath $cipxPath -Algorithm MD5).Hash.ToLowerInvariant()
$releaseNote = "# 摇人器 YaoRen $Version`r`n`r`n" +
    "- 插件包：``YaoRen.Plugin.cipx```r`n" +
    "- 文件 MD5：``$cipxMd5```r`n" +
    "- 适用版本：ClassIsland 2.1.1 及以上`r`n`r`n" +
    "安装后打开【应用设置 → 摇人器】导入名单即可开始使用。`r`n"
[System.IO.File]::WriteAllText($releaseNotePath, $releaseNote, [System.Text.UTF8Encoding]::new($false))
[System.IO.File]::WriteAllText((Join-Path $releaseDirectory 'YaoRen.Plugin.cipx.md5.txt'), "$cipxMd5  YaoRen.Plugin.cipx", [System.Text.UTF8Encoding]::new($false))

Write-Host "Release package created: $releaseDirectory"
Write-Host "Plugin package: $cipxPath"
Write-Host "Plugin MD5: $cipxMd5"
Write-Host "Release note: $releaseNotePath"
