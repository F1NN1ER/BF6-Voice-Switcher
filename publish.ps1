<#
.SYNOPSIS
    一键发布 BF6 配音切换工具（默认：自包含单文件，zip 打包）。

.EXAMPLE
    pwsh .\publish.ps1
    pwsh .\publish.ps1 -Mode frameworkdependent
    pwsh .\publish.ps1 -Version 1.2.0 -Mode selfcontained
#>
[CmdletBinding()]
param(
    [ValidateSet('selfcontained', 'frameworkdependent')]
    [string]$Mode = 'selfcontained',

    [string]$Version = '1.0.0'
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$project = Join-Path $root 'BF6 Voice Switcher.csproj'
$profile = if ($Mode -eq 'selfcontained') { 'win-x64-selfcontained' } else { 'win-x64-frameworkdependent' }
$publishDir = Join-Path $root ("bin\publish\{0}-{1}" -f $Mode, $Version)

Write-Host "==> 发布模式：$Mode" -ForegroundColor Cyan
Write-Host "==> 版本号：$Version" -ForegroundColor Cyan
Write-Host "==> 输出目录：$publishDir" -ForegroundColor Cyan

if (Test-Path -LiteralPath $publishDir) {
    Remove-Item -LiteralPath $publishDir -Recurse -Force
}

& dotnet publish $project -c Release -p:PublishProfile=$profile -p:Version=$Version -o $publishDir
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish 失败（退出码 $LASTEXITCODE）"
}

# 附带说明文件与许可证，便于分发
Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination $publishDir -Force
Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $publishDir -Force
Copy-Item -LiteralPath (Join-Path $root 'DepotDownloaderCore\LICENSE') -Destination (Join-Path $publishDir 'LICENSE-DepotDownloader.txt') -Force

$zip = "$publishDir.zip"
if (Test-Path -LiteralPath $zip) {
    Remove-Item -LiteralPath $zip -Force
}
Compress-Archive -Path (Join-Path $publishDir '*') -DestinationPath $zip

$sizeMb = [math]::Round((Get-Item -LiteralPath $zip).Length / 1MB, 1)
Write-Host "==> 完成：$zip（$sizeMb MB）" -ForegroundColor Green
