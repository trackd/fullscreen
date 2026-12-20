[CmdletBinding()]
param(
    [Parameter()]
    [switch]$PreRelease
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$output = Join-Path $repoRoot 'artifacts/vscode-designer'
$package = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'package.json') | ConvertFrom-Json
$vsix = Join-Path $output "$($package.name)-$($package.version).vsix"

$scratch = [IO.Path]::GetFullPath((Join-Path $output ([guid]::NewGuid().ToString('N'))))
$staging = Join-Path $scratch 'extension'
$media = Join-Path $staging 'media'
$null = New-Item -ItemType Directory -Force -Path $staging
try {
    $designer = Join-Path $repoRoot 'src/fullscreen.Designer.Web'
    dotnet publish $designer -c Release
    Copy-Item -LiteralPath (Join-Path $designer 'bin/Release/net10.0-netwasm/publish/wwwroot') -Destination $media -Recurse

    foreach ($file in 'package.json', '.vscodeignore', 'extension.cjs', $package.icon) {
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $staging
    }
    Copy-Item -LiteralPath (Join-Path $repoRoot 'docs/guides/vscode-designer.md') -Destination (Join-Path $staging 'README.md')
    Copy-Item -LiteralPath (Join-Path $repoRoot 'LICENSE') -Destination $staging
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'icon.png') -Destination (Join-Path $media 'designer-logo.png')
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'editor.js'), (Join-Path $repoRoot 'module/lib/XenoAtom.txt') -Destination $media

    $packageArguments = @('--yes', '@vscode/vsce@4.1.1', 'package', '--no-dependencies', '--out', $vsix)
    if ($PreRelease.IsPresent) {
        $packageArguments += '--pre-release'
    }
    Push-Location $staging
    try {
        npx @packageArguments
    }
    finally {
        Pop-Location
    }
}
finally {
    $resolvedScratch = (Resolve-Path -LiteralPath $scratch).Path
    if ([IO.Path]::GetDirectoryName($resolvedScratch) -eq $output) {
        Remove-Item -LiteralPath $resolvedScratch -Recurse -Force
    }
}
