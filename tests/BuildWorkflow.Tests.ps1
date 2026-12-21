Describe 'Build task graph' {
    It 'exposes publish, help, tests and format checks through the root task runner' {
        $projectRoot = Split-Path -Parent $PSScriptRoot
        $buildScript = Join-Path $projectRoot 'build.ps1'
        $powerShell = Join-Path $PSHOME $(if ($IsWindows) { 'pwsh.exe' } else { 'pwsh' })
        $taskList = & $powerShell -NoProfile -File $buildScript -Task '?' | Out-String -Width 240
        $LASTEXITCODE | Should -Be 0

        $taskList | Should -Match 'UpdateHelp'
        $taskList | Should -Match 'Format'
        $taskList | Should -Match 'All\s+\{Clean, Build, ModuleFiles, GenerateHelp'
        $taskList | Should -Match 'BuildAndTest\s+All'
    }

    It 'routes CI through the root entry point instead of invoking tool scripts directly' {
        $workflow = Get-Content -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) '.github/workflows/validate.yml') -Raw

        $workflow | Should -Match '(?m)^\s+\./build\.ps1 -Configuration Release\s*$'
        $workflow | Should -Not -Match 'tools/|dotnet format'
        $workflow | Should -Not -Match '\bInstall-Module\b|\bInstall-PSResource\b'
    }

    It 'Handles <RestoreFailure> restore failures with <RepositoryState> repositories and reuses stable tools offline (skip optional: <SkipOptional>)' -ForEach @(
        @{ RepositoryState = 'missing'; RestoreFailure = 'mirror'; SkipOptional = $false }
        @{ RepositoryState = 'repairable'; RestoreFailure = 'gallery-once'; SkipOptional = $false }
        @{ RepositoryState = 'missing'; RestoreFailure = 'exhausted'; SkipOptional = $false }
        @{ RepositoryState = 'invalid'; RestoreFailure = 'none'; SkipOptional = $false }
        @{ RepositoryState = 'missing'; RestoreFailure = 'mirror'; SkipOptional = $true }
    ) {
        $root = Join-Path $TestDrive "bootstrap-$RepositoryState-$RestoreFailure-$SkipOptional"
        $moduleRoot = Join-Path $root 'modules'
        $null = New-Item -ItemType Directory -Path $root -Force
        Copy-Item -LiteralPath (Join-Path (Split-Path -Parent $PSScriptRoot) 'build.ps1') -Destination $root
        $sources = @{}
        $versions = @{
            InvokeBuild = '5.14.23'
            'Microsoft.PowerShell.PlatyPS' = '1.0.3'
            Pester = '6.3.0'
            PSReadLine = '2.4.5'
            'Microsoft.PowerShell.PSResourceGet' = '1.3.1'
        }
        # Only InvokeBuild executes code in the worker. Use minimal module fixtures for
        # the other tools so the restore test is independent of installed versions.
        $invokeBuild = Get-Module -ListAvailable -FullyQualifiedName @{
            ModuleName = 'InvokeBuild'
            ModuleVersion = $versions.InvokeBuild
        } | Where-Object { -not $_.PrivateData.PSData.Prerelease } | Sort-Object Version | Select-Object -First 1
        $invokeBuild | Should -Not -BeNullOrEmpty
        foreach ($module in $versions.GetEnumerator()) {
            $source = Join-Path $root 'fixtures' $module.Key
            $null = New-Item -ItemType Directory -Path $source -Force
            $manifestPath = Join-Path $source "$($module.Key).psd1"
            if ($module.Key -eq 'InvokeBuild') {
                Get-ChildItem -LiteralPath $invokeBuild.ModuleBase -Force | Copy-Item -Destination $source -Recurse -Force
                if ($invokeBuild.Version -ne [version]$module.Value) {
                    Update-ModuleManifest -Path $manifestPath -ModuleVersion $module.Value
                }
            }
            else {
                New-ModuleManifest -Path $manifestPath -ModuleVersion $module.Value
            }
            $sources[$module.Key] = $source
        }
        if ($RestoreFailure -eq 'gallery-once') {
            # Exercise the already-available path even if the host bundles an older version.
            $availablePath = Join-Path $moduleRoot 'Microsoft.PowerShell.PSResourceGet' '1.4.0'
            $null = New-Item -ItemType Directory -Path $availablePath -Force
            New-ModuleManifest -Path (Join-Path $availablePath 'Microsoft.PowerShell.PSResourceGet.psd1') -ModuleVersion '1.4.0'
        }
        $sources | Export-Clixml -LiteralPath (Join-Path $root 'sources.xml')
        $olderPath = Join-Path $moduleRoot 'InvokeBuild' '5.14.22'
        $null = New-Item -ItemType Directory -Path $olderPath -Force
        Get-ChildItem -LiteralPath $sources['InvokeBuild'] -Force | Copy-Item -Destination $olderPath -Recurse -Force
        $olderManifestPath = Join-Path $olderPath 'InvokeBuild.psd1'
        [IO.File]::WriteAllText($olderManifestPath, [IO.File]::ReadAllText($olderManifestPath).Replace('5.14.23', '5.14.22'))
        Set-Content -LiteralPath (Join-Path $root 'repository-state.txt') -Value $RepositoryState
        Set-Content -LiteralPath (Join-Path $root 'restore-failure.txt') -Value $RestoreFailure
        Set-Content -LiteralPath (Join-Path $root 'restore.ps1') -Value @'
$global:bootstrapRepositories = @{}
$repositoryState = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'repository-state.txt')
if ($repositoryState -ne 'missing') {
    $global:bootstrapRepositories['pwsh.gallery'] = [pscustomobject]@{
        Uri = $(if ($repositoryState -eq 'invalid') { 'https://example.invalid/index.json' } else { 'https://pwsh.gallery/index.json' })
        Priority = 20
        Trusted = $false
    }
}
function global:Get-PSResourceRepository {
    [CmdletBinding()]
    param($Name)
    $global:bootstrapRepositories[$Name]
}
function global:Register-PSResourceRepository {
    [CmdletBinding()]
    param($Name, $Uri, $Priority, [switch]$Trusted, [switch]$PSGallery)
    if ($PSGallery.IsPresent) { $Name = 'PSGallery' }
    $global:bootstrapRepositories[$Name] = [pscustomobject]@{ Uri = $Uri; Priority = $Priority; Trusted = $Trusted.IsPresent }
}
function global:Set-PSResourceRepository {
    [CmdletBinding()]
    param($Name, $Priority, [switch]$Trusted)
    $global:bootstrapRepositories[$Name].Priority = $Priority
    $global:bootstrapRepositories[$Name].Trusted = $Trusted.IsPresent
}
function global:Save-PSResource {
    [CmdletBinding()]
    param($Name, $Version, $Path, $Repository, [switch]$TrustRepository, [switch]$Quiet)
    if (@($Repository).Count -gt 1) {
        Write-Error 'Response status code does not indicate success: 502 (Bad Gateway).'
        return
    }
    if ($Repository -notin 'pwsh.gallery', 'PSGallery' -or -not $TrustRepository.IsPresent -or -not $Quiet.IsPresent) {
        throw 'Restore must try one repository at a time without prompting.'
    }
    $mirror = $global:bootstrapRepositories['pwsh.gallery']
    if ($mirror.Uri -ne 'https://pwsh.gallery/index.json' -or $mirror.Priority -ne 1 -or -not $mirror.Trusted -or
        $global:bootstrapRepositories['PSGallery'].Priority -ne 50) {
        throw 'Restore repositories were not configured correctly.'
    }
    if ($Version -notmatch '^\[\d+\.\d+\.\d+,\)$') { throw 'Restore must allow versions at or above the minimum.' }
    $root = Split-Path -Parent (Split-Path -Parent $Path)
    if (Test-Path -LiteralPath (Join-Path $root 'offline')) { throw 'Network restore attempted while offline.' }
    if ($Name -eq 'InvokeBuild') {
        $attemptPath = Join-Path $root 'attempts.txt'
        Add-Content -LiteralPath $attemptPath -Value $Repository
        $attempts = @(Get-Content -LiteralPath $attemptPath)
        $failure = Get-Content -LiteralPath (Join-Path $root 'restore-failure.txt')
        if ($failure -eq 'exhausted' -or $Repository -eq 'pwsh.gallery' -or
            ($failure -eq 'gallery-once' -and @($attempts | Where-Object { $_ -eq 'PSGallery' }).Count -eq 1)) {
            Write-Error 'Response status code does not indicate success: 502 (Bad Gateway).'
            return
        }
    }
    $sources = Import-Clixml -LiteralPath (Join-Path $root 'sources.xml')
    $minimumVersion = $Version.Trim('[,)')
    $target = Join-Path $Path $Name $minimumVersion
    $null = New-Item -ItemType Directory -Path $target -Force
    Get-ChildItem -LiteralPath $sources[$Name] -Force | Copy-Item -Destination $target -Recurse -Force
    Add-Content -LiteralPath (Join-Path $root 'installed.txt') -Value "$Name=$minimumVersion"
}
function global:Start-Sleep {
    param($Seconds)
}
'@
        Set-Content -LiteralPath (Join-Path $root 'fullscreen.build.ps1') -Value @'
#Requires -Modules InvokeBuild
param($Configuration, [switch]$SkipHelp, [switch]$SkipTests)
task Bootstrap {
    $moduleNames = @('InvokeBuild', 'Microsoft.PowerShell.PSResourceGet')
    if (-not $SkipTests.IsPresent) { $moduleNames += 'Pester', 'PSReadLine' }
    if (-not $SkipHelp.IsPresent) { $moduleNames += 'Microsoft.PowerShell.PlatyPS' }
    foreach ($name in $moduleNames) {
        if (-not (Get-Module $name)) { throw "$name was not imported in the worker." }
    }
    Set-Content -LiteralPath (Join-Path $PSScriptRoot 'worker.txt') -Value $env:PSModulePath
    (Get-Module InvokeBuild).Version.ToString() | Set-Content -LiteralPath (Join-Path $PSScriptRoot 'invoke-build-version.txt')
    (Get-Module Microsoft.PowerShell.PSResourceGet).Version.ToString() |
        Set-Content -LiteralPath (Join-Path $PSScriptRoot 'psresourceget-version.txt')
}
'@
        $powerShell = Join-Path $PSHOME $(if ($IsWindows) { 'pwsh.exe' } else { 'pwsh' })
        $run = {
            param($root, $skipOptional)
            $env:PSModulePath = (Join-Path $root 'modules') + [IO.Path]::PathSeparator + (Join-Path $PSHOME 'Modules')
            $compatibleResourceGet = Get-Module -ListAvailable -FullyQualifiedName @{
                ModuleName = 'Microsoft.PowerShell.PSResourceGet'
                ModuleVersion = '1.3.1'
            } | Where-Object { -not $_.PrivateData.PSData.Prerelease }
            [bool]$compatibleResourceGet | Set-Content -LiteralPath (Join-Path $root 'psresourceget-available.txt')
            . (Join-Path $root 'restore.ps1')
            & (Join-Path $root 'build.ps1') -Task Bootstrap -SkipTests:$skipOptional -SkipHelp:$skipOptional
            exit $LASTEXITCODE
        }
        # Some cases intentionally fail, so assert the child exit code directly.
        $PSNativeCommandUseErrorActionPreference = $false
        $restoreOutput = & $powerShell -NoProfile -Command $run -args $root, $SkipOptional 2>&1
        if ($RepositoryState -eq 'invalid') {
            $LASTEXITCODE | Should -Not -Be 0
            ($restoreOutput | Out-String) | Should -Match 'The pwsh.gallery repository must use https://pwsh.gallery/index.json.'
            Test-Path -LiteralPath (Join-Path $root 'installed.txt') | Should -BeFalse
            Test-Path -LiteralPath (Join-Path $root 'worker.txt') | Should -BeFalse
            return
        }
        $attempts = @(Get-Content -LiteralPath (Join-Path $root 'attempts.txt') -ErrorAction SilentlyContinue)
        if ($RestoreFailure -eq 'exhausted') {
            $LASTEXITCODE | Should -Not -Be 0
            ($restoreOutput | Out-String) | Should -Match 'Could not restore InvokeBuild'
            ($attempts -join ',') | Should -Be 'pwsh.gallery,PSGallery,pwsh.gallery,PSGallery,pwsh.gallery,PSGallery'
            Test-Path -LiteralPath (Join-Path $root 'worker.txt') | Should -BeFalse
            return
        }
        $LASTEXITCODE | Should -Be 0 -Because ($restoreOutput | Out-String)
        ($attempts -join ',') | Should -Be $(if ($RestoreFailure -eq 'mirror') { 'pwsh.gallery,PSGallery' } else { 'pwsh.gallery,PSGallery,pwsh.gallery,PSGallery' })
        $installed = @(Get-Content -LiteralPath (Join-Path $root 'installed.txt'))
        $installed | Should -Contain 'InvokeBuild=5.14.23'
        if ($SkipOptional) {
            $installed | Should -Not -Contain 'Microsoft.PowerShell.PlatyPS=1.0.3'
            $installed | Should -Not -Contain 'Pester=6.3.0'
            $installed | Should -Not -Contain 'PSReadLine=2.4.5'
        }
        else {
            $installed | Should -Contain 'Microsoft.PowerShell.PlatyPS=1.0.3'
            $installed | Should -Contain 'Pester=6.3.0'
        }
        $workerVersion = [version](Get-Content -LiteralPath (Join-Path $root 'psresourceget-version.txt'))
        $workerVersion | Should -BeGreaterOrEqual ([version]'1.3.1')
        $compatibleResourceGet = [bool]::Parse((Get-Content -LiteralPath (Join-Path $root 'psresourceget-available.txt')))
        if ($compatibleResourceGet) {
            $installed | Should -Not -Contain 'Microsoft.PowerShell.PSResourceGet=1.3.1'
        }
        else {
            $installed | Should -Contain 'Microsoft.PowerShell.PSResourceGet=1.3.1'
        }
        (Get-Content -LiteralPath (Join-Path $root 'worker.txt') -Raw) |
            Should -Match ([regex]::Escape((Join-Path $root '.tools' 'Modules')))
        $null = New-Item -ItemType File -Path (Join-Path $root 'offline')
        # A newer version outside .tools must win over the restored minimum.
        $newerPath = Join-Path $moduleRoot 'InvokeBuild' '5.14.24'
        $null = New-Item -ItemType Directory -Path $newerPath -Force
        Get-ChildItem -LiteralPath $sources['InvokeBuild'] -Force | Copy-Item -Destination $newerPath -Recurse -Force
        $manifestPath = Join-Path $newerPath 'InvokeBuild.psd1'
        $manifest = [IO.File]::ReadAllText($manifestPath)
        [IO.File]::WriteAllText($manifestPath, $manifest.Replace('5.14.23', '5.14.24'))
        $previewPath = Join-Path $moduleRoot 'InvokeBuild' '5.14.25'
        $null = New-Item -ItemType Directory -Path $previewPath -Force
        Get-ChildItem -LiteralPath $sources['InvokeBuild'] -Force | Copy-Item -Destination $previewPath -Recurse -Force
        $previewManifestPath = Join-Path $previewPath 'InvokeBuild.psd1'
        [IO.File]::WriteAllText($previewManifestPath, [IO.File]::ReadAllText($previewManifestPath).Replace('5.14.23', '5.14.25'))
        Update-ModuleManifest -Path $previewManifestPath -Prerelease preview1
        & $powerShell -NoProfile -Command $run -args $root, $SkipOptional
        $LASTEXITCODE | Should -Be 0 -Because 'The second build must accept newer dependencies without network access.'
        Get-Content -LiteralPath (Join-Path $root 'invoke-build-version.txt') | Should -Be '5.14.24'
        (Get-Content -LiteralPath (Join-Path $root 'installed.txt')) -join ',' | Should -Be ($installed -join ',')
        (Get-Content -LiteralPath (Join-Path $root 'attempts.txt')) -join ',' | Should -Be ($attempts -join ',')
    }
}

Describe 'CI ownership and release boundaries' {
    BeforeAll {
        $projectRoot = Split-Path -Parent $PSScriptRoot
        $releaseWorkflow = Get-Content -LiteralPath (Join-Path $projectRoot '.github/workflows/release.yml') -Raw
        $bugfixWorkflow = Get-Content -LiteralPath (Join-Path $projectRoot '.github/workflows/release-bugfix.yml') -Raw
        $validationWorkflow = Get-Content -LiteralPath (Join-Path $projectRoot '.github/workflows/validate.yml') -Raw
        $codeOwnersContent = Get-Content -LiteralPath (Join-Path $projectRoot '.github/CODEOWNERS') -Raw
    }

    It 'Assigns CI and project builds to trackd without the excluded configuration rules' {
        foreach ($pattern in @('/.github/', '/build.ps1', '/*.build.ps1', '*.csproj')) {
            $codeOwnersContent | Should -Match ('(?m)^' + [regex]::Escape($pattern) + '\s+@trackd\s*$')
        }
        foreach ($pattern in @('*.props', '*.targets', '/global.json', 'NuGet.Config', 'nuget.config', '/.config/dotnet-tools.json', '/module/fullscreen.psd1', '/.gitmodules')) {
            $codeOwnersContent | Should -Not -Match ('(?m)^' + [regex]::Escape($pattern) + '\s+')
        }
        $codeOwnersContent | Should -Match '(?m)^# Changes to CI, release and build configuration require the repository owner''s review\.\r?$'
        $codeOwnersContent | Should -Match '(?m)^# Enforcement requires a branch rule with "Require review from Code Owners" enabled\.\r?$'
    }

    It 'Restricts the <JobName> release job to the canonical repository and default branch' -ForEach @(
        @{ JobName = 'prepare' }
        @{ JobName = 'publish' }
    ) {
        $job = [regex]::Match($releaseWorkflow, "(?ms)^  ${JobName}:\r?\n(?<Body>.*?)(?=^  [a-z][a-z0-9_-]*:\r?$|\z)")
        $job.Success | Should -BeTrue
        $condition = [regex]::Match($job.Groups['Body'].Value, '(?m)^    if: (.+)\r?$')
        $condition.Success | Should -BeTrue
        $condition.Groups[1].Value.Trim() | Should -BeExactly "github.repository == 'trackd/fullscreen' && github.ref == format('refs/heads/{0}', github.event.repository.default_branch)"
    }

    It 'Keeps releases manual and validation unprivileged' {
        $triggers = [regex]::Match($releaseWorkflow, '(?ms)^on:\r?\n(?<Triggers>.*?)(?=^[^\s])').Groups['Triggers'].Value
        $triggerNames = @([regex]::Matches($triggers, '(?m)^  (\w+):') | ForEach-Object { $_.Groups[1].Value })
        $triggerNames | Should -Be @('workflow_dispatch', 'workflow_call')
        $validationWorkflow | Should -Match '(?m)^permissions:\r?\n  contents: read\s*$'
        $validationWorkflow | Should -Not -Match 'pull_request_target|workflow_run|secrets\.'
        $validationWorkflow | Should -Match '(?m)^\s+persist-credentials: false\s*$'
    }

    It 'Delegates bugfix releases to the guarded shared pipeline with a build increment' {
        $triggers = [regex]::Match($bugfixWorkflow, '(?ms)^on:\r?\n(?<Triggers>.*?)(?=^[^\s])').Groups['Triggers'].Value
        @([regex]::Matches($triggers, '(?m)^  (\w+):') | ForEach-Object { $_.Groups[1].Value }) | Should -Be @('workflow_dispatch')
        $bugfixWorkflow | Should -Match '(?m)^    uses: \./\.github/workflows/release.yml\r?$'
        $bugfixWorkflow | Should -Match '(?m)^      increment: Build\r?$'
        $bugfixWorkflow | Should -Match '(?m)^    secrets: inherit\r?$'
        $bugfixWorkflow | Should -Match ([regex]::Escape("if: github.repository == 'trackd/fullscreen' && github.ref == format('refs/heads/{0}', github.event.repository.default_branch)"))
        $bugfixWorkflow | Should -Not -Match '(?m)^concurrency:'
        $releaseWorkflow | Should -Match '(?m)^  group: release-fullscreen\r?$'
        $releaseWorkflow | Should -Match '(?m)^  cancel-in-progress: false\r?$'
        $releaseWorkflow | Should -Match '(?s)workflow_call:.*?increment:.*?type: string\s+default: Minor'
        $releaseWorkflow | Should -Match ([regex]::Escape("VERSION_INCREMENT: `${{ inputs.increment || 'Minor' }}"))
        $releaseWorkflow | Should -Match ([regex]::Escape('./.github/Get-NextReleaseVersion.ps1 -Version $baseVersion -PublishedVersion $publishedVersions -Increment $env:VERSION_INCREMENT'))
    }

    It 'Publishes the VS Code Designer only by opt-in after the module release succeeds' {
        foreach ($workflow in @($releaseWorkflow, $bugfixWorkflow)) {
            $workflow | Should -Match '(?s)workflow_dispatch:\s+inputs:\s+publish_designer:\s+description: [^\r\n]+\s+type: boolean\s+default: false'
        }
        $releaseWorkflow | Should -Match '(?s)workflow_call:.*?publish_designer:\s+description: [^\r\n]+\s+type: boolean\s+default: false'
        $bugfixWorkflow | Should -Match ([regex]::Escape('publish_designer: ${{ inputs.publish_designer }}'))
        $job = [regex]::Match($releaseWorkflow, '(?ms)^  publish-designer:\r?\n(?<Body>.*?)(?=^  [a-z][a-z0-9_-]*:\r?$|\z)').Groups['Body'].Value
        $job | Should -Match ([regex]::Escape("if: inputs.publish_designer && github.repository == 'trackd/fullscreen' && github.ref == format('refs/heads/{0}', github.event.repository.default_branch)"))
        $job | Should -Match '(?m)^    needs: publish\r?$'
        $job | Should -Match '(?m)^      actions: write\r?$'
        $job | Should -Match ([regex]::Escape('gh workflow run vscode.yml --repo $env:GITHUB_REPOSITORY --ref $env:DEFAULT_BRANCH -f publish=true'))
    }
}

Describe 'Release artifact selection' {
    BeforeAll {
        $assetScript = Join-Path $PSScriptRoot '../.github/Get-ReleaseAsset.ps1'
    }

    It 'Returns the exact lowercase module package without changing its contents' {
        $directory = Join-Path $TestDrive 'valid'
        New-Item -Path $directory -ItemType Directory | Out-Null
        $package = Join-Path $directory 'fullscreen.2.3.0.nupkg'
        Set-Content -LiteralPath $package -Value 'package fixture'
        $hash = (Get-FileHash -LiteralPath $package).Hash

        $asset = & $assetScript -Version '2.3.0' -Path $directory

        $asset | Should -BeOfType ([IO.FileInfo])
        $asset.FullName | Should -BeExactly $package
        (Get-FileHash -LiteralPath $package).Hash | Should -BeExactly $hash
    }

    It 'Rejects missing, mismatched and incorrectly cased packages (<Name>)' -ForEach @(
        @{
            Name = 'missing'
            FileName = $null
        }
        @{
            Name = 'wrong version'
            FileName = 'fullscreen.2.2.0.nupkg'
        }
        @{
            Name = 'wrong case'
            FileName = 'Fullscreen.2.3.0.nupkg'
        }
    ) {
        $directory = Join-Path $TestDrive $Name
        New-Item -Path $directory -ItemType Directory | Out-Null
        if ($FileName) {
            Set-Content -LiteralPath (Join-Path $directory $FileName) -Value 'fixture'
        }
        { & $assetScript -Version '2.3.0' -Path $directory } | Should -Throw '*Expected exactly one release asset*'
    }

    It 'Rejects duplicate packages from separate downloaded artifact folders' {
        $directory = Join-Path $TestDrive 'duplicates'
        foreach ($folder in @('first', 'second')) {
            $child = Join-Path $directory $folder
            New-Item -Path $child -ItemType Directory -Force | Out-Null
            Set-Content -LiteralPath (Join-Path $child 'fullscreen.2.3.0.nupkg') -Value 'fixture'
        }
        { & $assetScript -Version '2.3.0' -Path $directory } | Should -Throw '*found 2*'
    }

    It 'Rejects unexpected files alongside the expected module package' {
        $directory = Join-Path $TestDrive 'unexpected'
        New-Item -Path $directory -ItemType Directory | Out-Null
        Set-Content -LiteralPath (Join-Path $directory 'fullscreen.2.3.0.nupkg') -Value 'fixture'
        Set-Content -LiteralPath (Join-Path $directory 'extra.txt') -Value 'fixture'
        { & $assetScript -Version '2.3.0' -Path $directory } | Should -Throw '*unexpected files*'
    }
}

Describe 'Release version' {
    It 'Updates only the manifest version and preserves the module contract' {
        $projectRoot = Split-Path -Parent $PSScriptRoot
        $path = Join-Path $TestDrive 'fullscreen.psd1'
        $source = Get-Content -LiteralPath (Join-Path $projectRoot 'module/fullscreen.psd1') -Raw
        Set-Content -LiteralPath $path -Value $source -NoNewline

        & (Join-Path $projectRoot '.github/Set-ModuleVersion.ps1') -Version '2.3.0' -Path $path

        $manifest = Import-PowerShellDataFile -LiteralPath $path
        $manifest.ModuleVersion | Should -Be '2.3.0'
        $expected = [regex]::Replace($source, "(?m)^(\s*ModuleVersion\s*=\s*')[^']+(')", '${1}2.3.0${2}')
        (Get-Content -LiteralPath $path -Raw) | Should -BeExactly $expected
    }

    It 'Rejects ambiguous manifest versions without changing the file' {
        $path = Join-Path $TestDrive 'ambiguous.psd1'
        $source = "ModuleVersion = '1.0.0'`nModuleVersion = '1.1.0'"
        Set-Content -LiteralPath $path -Value $source -NoNewline

        { & (Join-Path $PSScriptRoot '../.github/Set-ModuleVersion.ps1') -Version '2.3.0' -Path $path } | Should -Throw '*Expected one ModuleVersion*'
        (Get-Content -LiteralPath $path -Raw) | Should -BeExactly $source
    }

    It 'Ships the manifest version in both module assemblies' {
        $projectRoot = Split-Path -Parent $PSScriptRoot
        $manifest = Import-PowerShellDataFile -LiteralPath (Join-Path $projectRoot 'output/fullscreen.psd1')
        foreach ($name in @('fullscreen', 'fullscreen.ALC')) {
            $assemblyPath = Join-Path $projectRoot "output/lib/$name.dll"
            [Diagnostics.FileVersionInfo]::GetVersionInfo($assemblyPath).ProductVersion.Split('+')[0] |
                Should -Be $manifest.ModuleVersion
        }
    }
}
