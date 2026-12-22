$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$portableRuntime = 'win-x64'
$portableManifest = 'portable-manifest.json'
$portableNotices = @(
    'licenses/AudioMix-LICENSE.txt',
    'licenses/CommunityToolkit.Mvvm-LICENSE.md',
    'licenses/CommunityToolkit.Mvvm-ThirdPartyNotices.txt',
    'licenses/NAudio-LICENSE.txt',
    'licenses/Microsoft.NETCore.App-LICENSE.TXT',
    'licenses/Microsoft.NETCore.App-THIRD-PARTY-NOTICES.TXT',
    'licenses/Microsoft.WindowsDesktop.App-LICENSE'
)

function Get-PackageNumericVersion([string] $Version) {
    if ($Version -cnotmatch '^(?<Base>(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*))(?:-(?:(?:alpha|beta|rc)(?:\.(?:0|[1-9][0-9]*))?|dev\.[1-9][0-9]*\.[1-9][0-9]*))?\z') {
        throw 'Use MAJOR.MINOR.PATCH, an alpha, beta, or rc prerelease, or a development version.'
    }
    $baseVersion = $Matches.Base
    foreach ($component in $baseVersion.Split('.')) {
        if ($component.Length -gt 5 -or [int]$component -gt 65534) {
            throw 'Windows assembly version components must be between 0 and 65534.'
        }
    }
    $baseVersion
}

function Get-ReleaseVersion([string] $Tag) {
    if (-not $Tag.StartsWith('v', [StringComparison]::Ordinal) -or $Tag -cmatch '-dev\.') {
        throw "Unsupported release tag: $Tag"
    }
    $version = $Tag.Substring(1)
    [void](Get-PackageNumericVersion $version)
    $version
}

function Get-PortableArchiveName([string] $Version) {
    [void](Get-PackageNumericVersion $Version)
    "AudioMix-Portable-$Version-$portableRuntime.zip"
}

function Get-InstallerName([string] $Version) {
    "AudioMix-Setup-$Version-$portableRuntime.exe"
}

function Get-PortableDirectory([string] $Path) {
    $item = Get-Item -LiteralPath $Path -Force -ErrorAction SilentlyContinue
    if ($null -eq $item) {
        $item = New-Item -ItemType Directory -Path $Path -Force
    }
    if (-not $item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Expected an ordinary directory at $Path."
    }
    $item.FullName
}

function Get-PortableFiles([string] $Directory) {
    $item = Get-Item -LiteralPath $Directory -Force
    if (-not $item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Expected an ordinary directory at $Directory."
    }
    foreach ($child in Get-ChildItem -LiteralPath $Directory -Force) {
        if ($child.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Unexpected reparse point: $($child.FullName)"
        }
        if ($child.PSIsContainer) { Get-PortableFiles $child.FullName }
        else { $child }
    }
}

function New-PortableWorkDirectory([string] $Parent) {
    (New-Item -ItemType Directory -Path (Join-Path $Parent ('.audiomix-' + [guid]::NewGuid().ToString('N')))).FullName
}

function Remove-PortableWorkDirectory([string] $Parent, [string] $Work) {
    $resolved = (Resolve-Path -LiteralPath $Work).ProviderPath
    if ((Split-Path -Parent $resolved) -ne $Parent -or (Split-Path -Leaf $resolved) -cnotmatch '^\.audiomix-[0-9a-f]{32}$') {
        throw "Refusing to remove a directory outside the packaging workspace: $resolved"
    }
    Get-PortableFiles $resolved | Out-Null
    Remove-Item -LiteralPath $resolved -Recurse -Force
}

function Get-PortableHash([string] $Path) {
    (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
}

function Assert-PortableEntryPath([string] $Path) {
    foreach ($part in $Path.Split('/')) {
        if ($part -cnotmatch '^[A-Za-z0-9_.-]+$' -or $part.EndsWith('.') -or
            $part -match '^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)') {
            throw "Invalid package path: $Path"
        }
    }
}

function Get-PortableInventory([string] $Directory) {
    $inventory = [Collections.Generic.SortedDictionary[string, IO.FileInfo]]::new([StringComparer]::Ordinal)
    foreach ($file in Get-PortableFiles $Directory) {
        $name = $file.FullName.Substring($Directory.Length + 1).Replace('\', '/')
        Assert-PortableEntryPath $name
        $inventory.Add($name, $file)
    }
    ,$inventory
}

function Assert-PortablePayload($Inventory, [string] $Version) {
    $required = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($name in @('AudioMix.exe', 'AudioMix.deps.json', 'AudioMix.runtimeconfig.json', 'AudioMix.dll',
        'AudioMix.Core.dll', 'AudioMix.Application.dll', 'AudioMix.Infrastructure.Windows.dll',
        'CommunityToolkit.Mvvm.dll', 'NAudio.Wasapi.dll', 'hostfxr.dll', 'hostpolicy.dll', 'coreclr.dll',
        'System.Private.CoreLib.dll', 'PresentationFramework.dll', 'System.Windows.Forms.dll',
        'vcruntime140_cor3.dll') + $portableNotices) {
        [void]$required.Add($name)
        if (-not $Inventory.ContainsKey($name)) { throw "Required package file is missing: $name" }
    }

    $info = $Inventory['AudioMix.exe'].VersionInfo
    $fileVersion = '{0}.{1}.{2}.{3}' -f $info.FileMajorPart, $info.FileMinorPart, $info.FileBuildPart, $info.FilePrivatePart
    $numericVersion = "$(Get-PackageNumericVersion $Version).0"
    $assemblyVersion = [Reflection.AssemblyName]::GetAssemblyName($Inventory['AudioMix.dll'].FullName).Version
    if ($info.ProductName -ne 'AudioMix' -or ($info.ProductVersion -split '\+', 2)[0] -ne $Version -or
        $fileVersion -ne $numericVersion -or $assemblyVersion.ToString() -ne $numericVersion) {
        throw "AudioMix version metadata does not match $Version."
    }
    $reader = [IO.BinaryReader]::new($Inventory['AudioMix.exe'].OpenRead())
    try {
        if ($reader.ReadUInt16() -ne 0x5A4D) { throw 'AudioMix.exe is not a Windows executable.' }
        $reader.BaseStream.Position = 0x3c
        $reader.BaseStream.Position = $reader.ReadUInt32()
        if ($reader.ReadUInt32() -ne 0x00004550 -or $reader.ReadUInt16() -ne 0x8664) {
            throw 'AudioMix.exe is not an x64 Windows executable.'
        }
    }
    finally { $reader.Dispose() }

    $config = Get-Content -LiteralPath $Inventory['AudioMix.runtimeconfig.json'].FullName -Raw | ConvertFrom-Json
    $included = $config.runtimeOptions.PSObject.Properties['includedFrameworks']
    if ($config.runtimeOptions.tfm -ne 'net10.0' -or $null -eq $included -or
        'Microsoft.NETCore.App' -notin $included.Value.name -or
        'Microsoft.WindowsDesktop.App' -notin $included.Value.name -or
        $config.runtimeOptions.PSObject.Properties['framework'] -or $config.runtimeOptions.PSObject.Properties['frameworks']) {
        throw 'The payload must include the self-contained .NET 10 Windows Desktop runtime.'
    }

    $deps = Get-Content -LiteralPath $Inventory['AudioMix.deps.json'].FullName -Raw | ConvertFrom-Json
    $target = $deps.runtimeTarget.name
    if ($target -ne '.NETCoreApp,Version=v10.0/win-x64') { throw 'Unexpected dependency runtime target.' }
    $graph = $deps.targets.PSObject.Properties[$target].Value
    foreach ($library in $graph.PSObject.Properties.Value) {
        foreach ($kind in @('runtime', 'native', 'resources')) {
            $assets = $library.PSObject.Properties[$kind]
            if ($null -eq $assets) { continue }
            foreach ($asset in $assets.Value.PSObject.Properties) {
                $name = [IO.Path]::GetFileName($asset.Name)
                if ($kind -eq 'resources') { $name = "$($asset.Value.locale)/$name" }
                [void]$required.Add($name)
                if (-not $Inventory.ContainsKey($name)) { throw "Dependency listed in AudioMix.deps.json is missing: $name" }
            }
        }
    }

    $credentialPattern = '-----BEGIN (?:[A-Z]+ )*PRIVATE KEY-----|github_pat_[A-Za-z0-9_]{20,}|gh[pousr]_[A-Za-z0-9]{20,}|(?:AKIA|ASIA)[A-Z0-9]{16}|eyJ[A-Za-z0-9_-]{20,}\.eyJ[A-Za-z0-9_-]{20,}'
    foreach ($entry in $Inventory.GetEnumerator()) {
        # Windows Desktop also ships localized resources outside the dependency graph.
        if ($entry.Key -ne $portableManifest -and -not $required.Contains($entry.Key) -and
            -not ($entry.Key -cmatch '^[a-z]{2}(?:-[A-Za-z]{2,4})?/([A-Za-z0-9_.-]+)\.resources\.dll$' -and
                  $required.Contains("$($Matches[1]).dll"))) {
            throw "Unexpected file in portable payload: $($entry.Key)"
        }
        if ($entry.Value.Extension -in @('.json', '.md', '.txt', '') -and
            (Select-String -LiteralPath $entry.Value.FullName -Pattern $credentialPattern -Quiet)) {
            throw "A credential pattern was found in $($entry.Key)."
        }
    }
}

function Assert-PortableManifest($Inventory, [string] $Version) {
    if (-not $Inventory.ContainsKey($portableManifest)) { throw 'The portable manifest is missing.' }
    $manifest = Get-Content -LiteralPath $Inventory[$portableManifest].FullName -Raw | ConvertFrom-Json
    if ($manifest.schema -ne 1 -or $manifest.version -ne $Version -or $manifest.runtime -ne $portableRuntime) {
        throw "The portable manifest does not describe AudioMix $Version $portableRuntime."
    }
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($entry in $manifest.files) {
        if ($entry.path -eq $portableManifest -or -not $seen.Add($entry.path) -or -not $Inventory.ContainsKey($entry.path)) {
            throw "Unexpected or missing manifest entry: $($entry.path)"
        }
        $file = $Inventory[$entry.path]
        if ($file.Length -ne $entry.size -or (Get-PortableHash $file.FullName) -cne $entry.sha256) {
            throw "Manifest checksum or size mismatch: $($entry.path)"
        }
    }
    if ($seen.Count -ne $Inventory.Count - 1) { throw 'Files were found outside the portable manifest.' }
    Assert-PortablePayload $Inventory $Version
}
