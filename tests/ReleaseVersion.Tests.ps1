BeforeAll {
    $versionScript = Join-Path $PSScriptRoot '../.github/Get-NextReleaseVersion.ps1'
}

Describe 'Release version selection' {
    It 'Increments the build for a bugfix and resets it for a minor release' {
        $bugfix = & $versionScript -Version 0.4.7 -Increment Build
        $bugfix | Should -BeOfType ([version])
        $bugfix.ToString() | Should -BeExactly '0.4.8'
        (& $versionScript -Version 0.4.7 -Increment Minor).ToString() | Should -BeExactly '0.5.0'
        (& $versionScript -Version 0.4.7).ToString() | Should -BeExactly '0.5.0'
    }

    It 'Uses the highest stable published version and ignores prereleases' {
        $published = @('0.4.9', '0.5.2+metadata', '1.0.0-preview1')
        (& $versionScript -Version 0.4.7 -PublishedVersion $published -Increment Build).ToString() | Should -BeExactly '0.5.3'
        (& $versionScript -Version 0.4.7 -PublishedVersion $published -Increment Minor).ToString() | Should -BeExactly '0.6.0'
    }

    It 'Preserves a newer manifest baseline with <Case> published versions' -ForEach @(
        @{ Case = 'older'; Published = @('0.3.9') }
        @{ Case = 'empty'; Published = @() }
        @{ Case = 'null'; Published = $null }
    ) {
        (& $versionScript -Version 0.4.7 -PublishedVersion $Published -Increment Build).ToString() | Should -BeExactly '0.4.8'
    }

    It 'Normalizes an omitted build component before incrementing' {
        (& $versionScript -Version 0.4 -Increment Build).ToString() | Should -BeExactly '0.4.1'
    }

    It 'Rejects invalid stable published versions instead of selecting a potentially conflicting release' {
        { & $versionScript -Version 0.4.7 -PublishedVersion @('invalid') -Increment Build } | Should -Throw
    }
}
