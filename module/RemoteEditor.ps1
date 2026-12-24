function Initialize-FullscreenRemoteEditor {
    [CmdletBinding()]
    param(
        [Parameter(Mandatory)]
        [System.Management.Automation.Runspaces.PSSession]$Session
    )

    foreach ($entry in @($script:fullscreenRemoteSessions.GetEnumerator())) {
        $registered = $entry.Value.Target
        if ($null -eq $registered -or $registered.Runspace.RunspaceStateInfo.State -ne 'Opened') {
            $null = $script:fullscreenRemoteSessions.Remove($entry.Key)
        }
    }
    if ($script:fullscreenRemoteSessions.ContainsKey($Session.InstanceId)) {
        return
    }

    $callbackState = @{
        ModulePath = Join-Path $PSScriptRoot 'fullscreen.psd1'
        HostScript = Join-Path $PSScriptRoot 'RemoteEditorHost.ps1'
        PowerShellPath = Join-Path $PSHOME $(if ($IsWindows) { 'pwsh.exe' } else { 'pwsh' })
    }
    $callback = New-PSSessionCallback -Name 'fedit' -State $callbackState -Pre {
        [CmdletBinding()]
        param([Parameter(Mandatory, Position = 0)][string]$Path)

        if ($PSVersionTable.PSVersion -lt [version]'7.2') {
            throw 'Remote editing requires PowerShell 7.2 or newer on the remote computer.'
        }
        function Read-EditorFile {
            param([string]$FilePath)

            $stream = [System.IO.FileStream]::new($FilePath, [System.IO.FileMode]::Open, [System.IO.FileAccess]::Read, [System.IO.FileShare]::Read)
            try {
                if ($stream.Length -gt 1MB) {
                    throw 'The built-in editor supports files up to 1 MiB.'
                }
                $bytes = [byte[]]::new([int]$stream.Length)
                $stream.ReadExactly($bytes, 0, $bytes.Length)
                ,$bytes
            }
            finally {
                $stream.Dispose()
            }
        }
        $provider = $null
        $drive = $null
        $fullPath = $PSCmdlet.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path, [ref]$provider, [ref]$drive)
        if ($provider.Name -ne 'FileSystem') {
            throw 'Choose a FileSystem path.'
        }
        $file = [System.IO.FileInfo]::new($fullPath)
        $linkPath = $fullPath
        $linkTarget = ''
        if ($null -ne $file.LinkTarget) {
            $linkTarget = $file.ResolveLinkTarget($true).FullName
            if (-not [System.IO.File]::Exists($linkTarget)) {
                throw 'The symbolic link must point to an existing file.'
            }
            $fullPath = $linkTarget
            $file = [System.IO.FileInfo]::new($fullPath)
        }
        $exists = $file.Exists
        [byte[]]$original = @()
        if ($exists) {
            $original = Read-EditorFile -FilePath $fullPath
        }
        [System.IO.Path]::GetFileName($linkPath)
        ,$original
        $exists
        $linkTarget
    } -Callback {
        param([string]$FileName, [byte[]]$Original, [bool]$Exists, [string]$LinkTarget)

        if ($Original.Length -gt 1MB) {
            throw 'The built-in editor supports files up to 1 MiB.'
        }
        $directory = [System.IO.Directory]::CreateTempSubdirectory('fullscreen-remote-').FullName
        try {
            $name = [System.IO.Path]::GetFileName($FileName)
            if ([string]::IsNullOrWhiteSpace($name) -or $name -in '.', '..') {
                throw 'The remote file name is invalid.'
            }
            $localPath = [System.IO.Path]::Combine($directory, $name)
            if ($Exists) {
                [System.IO.File]::WriteAllBytes($localPath, $Original)
            }
            $editorState = $PSSessionCallbackContext.State
            $startInfo = [System.Diagnostics.ProcessStartInfo]::new($editorState.PowerShellPath)
            $startInfo.UseShellExecute = $false
            $startInfo.Environment['FULLSCREEN_REMOTE_LINK_TARGET'] = $LinkTarget
            foreach ($argument in '-NoProfile', '-File', $editorState.HostScript, '-ModulePath', $editorState.ModulePath, '-Path', $localPath) {
                $startInfo.ArgumentList.Add($argument)
            }
            $process = [System.Diagnostics.Process]::Start($startInfo)
            try {
                while (-not $process.WaitForExit(200)) {
                }
                if ($process.ExitCode -ne 0) {
                    throw "The local editor exited with code $($process.ExitCode)."
                }
            }
            finally {
                if (-not $process.HasExited) {
                    $process.Kill()
                    $process.WaitForExit()
                }
                $process.Dispose()
            }
            if ([System.IO.File]::Exists($localPath)) {
                $edited = [System.IO.File]::ReadAllBytes($localPath)
                if (-not $Exists -or -not [System.Linq.Enumerable]::SequenceEqual([byte[]]$edited, [byte[]]$Original)) {
                    ,$edited
                }
            }
        }
        finally {
            [System.IO.Directory]::Delete($directory, $true)
        }
    } -Post {
        param([byte[]]$Edited)

        function Save-EditRecovery {
            param([string]$Destination, [byte[]]$Bytes)

            $suffix = '.fullscreen-unsaved-' + [guid]::NewGuid().ToString('N')
            $fallback = [System.IO.Path]::Combine([System.IO.Path]::GetTempPath(), 'fullscreen' + $suffix)
            foreach ($recoveryPath in ($Destination + $suffix), $fallback) {
                try {
                    $stream = [System.IO.FileStream]::new($recoveryPath, [System.IO.FileMode]::CreateNew, [System.IO.FileAccess]::Write, [System.IO.FileShare]::None)
                    try { $stream.Write($Bytes, 0, $Bytes.Length) }
                    finally { $stream.Dispose() }
                    return $recoveryPath
                }
                catch { if ($recoveryPath -eq $fallback) { throw } }
            }
        }

        if ($null -eq $Edited) {
            return
        }
        if ($Edited.Length -gt 1MB) {
            throw 'The built-in editor supports files up to 1 MiB.'
        }
        try {
            $link = [System.IO.FileInfo]::new($linkPath)
            $actualTarget = if ($null -ne $link.LinkTarget) { $link.ResolveLinkTarget($true).FullName } else { '' }
            $current = [System.IO.FileInfo]::new($fullPath)
            $changed = $actualTarget -cne $linkTarget -or $null -ne $current.LinkTarget -or $current.Exists -ne $exists
            if ($exists -and -not $changed) {
                $changed = $current.Length -ne $original.Length -or -not [System.Linq.Enumerable]::SequenceEqual([byte[]](Read-EditorFile -FilePath $fullPath), [byte[]]$original)
            }
        }
        catch {
            $unsaved = Save-EditRecovery -Destination $fullPath -Bytes $Edited
            throw "The remote file could not be checked. Your edit is available at '$unsaved'. $($_.Exception.Message)"
        }
        if ($changed) {
            $unsaved = Save-EditRecovery -Destination $fullPath -Bytes $Edited
            throw "The remote file changed since it was opened. Your edit is available at '$unsaved'."
        }
        if ($exists -and $current.IsReadOnly) {
            $unsaved = Save-EditRecovery -Destination $fullPath -Bytes $Edited
            throw "The remote file is read-only. Your edit is available at '$unsaved'."
        }
        $temporary = $fullPath + '.fullscreen-edit-' + [guid]::NewGuid().ToString('N')
        try {
            $stream = [System.IO.FileStream]::new($temporary, [System.IO.FileMode]::CreateNew, [System.IO.FileAccess]::Write, [System.IO.FileShare]::None)
            try {
                $stream.Write($Edited, 0, $Edited.Length)
            }
            finally {
                $stream.Dispose()
            }
            if ($exists) {
                if (-not [System.OperatingSystem]::IsWindows()) {
                    [System.IO.File]::SetUnixFileMode($temporary, [System.IO.File]::GetUnixFileMode($fullPath))
                }
                $recovery = $fullPath + '.fullscreen-backup-' + [guid]::NewGuid().ToString('N')
                [System.IO.File]::Replace($temporary, $fullPath, $recovery)
                Write-Verbose "The previous file is available at '$recovery'."
                if (([System.IO.FileInfo]::new($recovery)).Length -ne $original.Length -or -not [System.Linq.Enumerable]::SequenceEqual([byte[]](Read-EditorFile -FilePath $recovery), [byte[]]$original)) {
                    Write-Warning "The file changed during the save. The displaced version is available at '$recovery'."
                }
            }
            else {
                [System.IO.File]::Move($temporary, $fullPath, $false)
            }
        }
        catch {
            $failure = $_.Exception.Message
            $unsaved = Save-EditRecovery -Destination $fullPath -Bytes $Edited
            throw "The remote save failed. Your edit is available at '$unsaved'. $failure"
        }
        finally {
            if ([System.IO.File]::Exists($temporary)) {
                [System.IO.File]::Delete($temporary)
            }
        }
    }
    $callback | Register-FullscreenSessionCallback -ExistingSession $Session -ErrorAction Stop
    $script:fullscreenRemoteSessions.Add($Session.InstanceId, [System.WeakReference]::new($Session))
}
