<#
.SYNOPSIS
Builds the VS Code Designer with NetWasm.
.DESCRIPTION
Needs the .NET 11 SDK and Node.js 24. The destination must not exist yet.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$Destination
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$web = Join-Path $PSScriptRoot '../fullscreen.Designer.Web'
$generated = Join-Path $PSScriptRoot 'obj/generated'
$publish = Join-Path $PSScriptRoot 'obj/publish'
foreach ($folder in $generated, $publish) {
    if (Test-Path -LiteralPath $folder) {
        Remove-Item -LiteralPath $folder -Recurse -Force
    }
}

# NetWasm cannot run the Razor compiler, so take the C# it generates from the Blazor project.
# Separate intermediate files keep this from disturbing the standalone Designer's build.
$razorBuild = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot 'obj/razor')) + [IO.Path]::DirectorySeparatorChar
dotnet build $web -c Release --no-incremental -p:DesignerHost=VSCode "-p:IntermediateOutputPath=$razorBuild" "-p:OutDir=$(Join-Path $razorBuild 'bin')" -p:EmitCompilerGeneratedFiles=true "-p:CompilerGeneratedFilesOutputPath=$generated"
node (Join-Path $PSScriptRoot 'generate-parameters.mjs') $generated
dotnet publish $PSScriptRoot -c Release -o $publish

$null = New-Item -ItemType Directory -Path $Destination
Copy-Item -Path (Join-Path $web 'wwwroot/*'), (Join-Path $PSScriptRoot 'web/*') -Destination $Destination -Recurse
Copy-Item -LiteralPath (Join-Path $publish 'browser'), (Join-Path $PSScriptRoot 'NetWasm.txt') -Destination $Destination -Recurse
node (Join-Path $PSScriptRoot 'use-packaged-adapter.mjs') (Join-Path $Destination 'browser')
