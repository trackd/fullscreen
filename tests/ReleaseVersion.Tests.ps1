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

Describe 'Designer extension release version' {
    BeforeAll {
        $setter = Join-Path $PSScriptRoot '../.github/Set-DesignerVersion.ps1'
    }

    It 'Uses the highest Marketplace version for the next patch and preserves the extension manifest' {
        $source = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot '../src/fullscreen.Designer.VSCode/package.json')
        $path = Join-Path $TestDrive 'package.json'
        Set-Content -LiteralPath $path -Value $source -NoNewline
        $manifest = $source | ConvertFrom-Json
        $version = & $versionScript -Version $manifest.version -PublishedVersion @('0.2.3', '0.2.1') -Increment Build
        & $setter -Version $version -Path $path

        $updated = Get-Content -Raw -LiteralPath $path
        ($updated | ConvertFrom-Json).version | Should -BeExactly '0.2.4'
        $updated | Should -BeExactly ($source.Replace('"version": "' + $manifest.version + '"', '"version": "0.2.4"'))
    }

    It 'Rejects non-three-component versions without modifying the manifest' {
        $path = Join-Path $TestDrive 'invalid.json'
        $source = "{`n  `"version`": `"0.1.6`"`n}"
        Set-Content -LiteralPath $path -Value $source -NoNewline
        { & $setter -Version 0.2 -Path $path } | Should -Throw '*three-component*'
        { & $setter -Version 0.2.3.4 -Path $path } | Should -Throw '*three-component*'
        (Get-Content -LiteralPath $path -Raw) | Should -BeExactly $source
    }
}
