[CmdletBinding()]
param(
    [ValidateSet('win-x64', 'win-arm64')]
    [string] $Runtime = 'win-x64',

    [string] $Version,

    [switch] $FrameworkDependent
)

$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repository 'src/AudioMix.Desktop/AudioMix.Desktop.csproj'

Push-Location -LiteralPath $repository
try {
    if (-not $Version) {
        $evaluated = & dotnet msbuild $project '-getProperty:Version'
        if ($LASTEXITCODE -ne 0) { throw 'Could not read the project version.' }
        $Version = ($evaluated | Select-Object -Last 1).Trim()
    }
    if ($Version -cnotmatch '^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)$') {
        throw 'Use a MAJOR.MINOR.PATCH release version.'
    }

    $deployment = if ($FrameworkDependent) { 'framework-dependent' } else { 'self-contained' }
    $stem = "AudioMix-$Version-$Runtime-$deployment"
    $output = New-Item -ItemType Directory -Force -Path (Join-Path $repository 'artifacts/release')
    $work = New-Item -ItemType Directory -Path (Join-Path $output.FullName ([guid]::NewGuid().ToString('N')))
    $publish = Join-Path $work.FullName 'publish'
    try {
        $selfContained = (-not $FrameworkDependent.IsPresent).ToString().ToLowerInvariant()
        $publishArgs = @('publish', $project, '-c', 'Release', '-r', $Runtime, '--self-contained', $selfContained,
            '-o', $publish, "-p:Version=$Version", '-p:PublishTrimmed=false', '-p:PublishSingleFile=false',
            '-p:CopyOutputSymbolsToPublishDirectory=false')
        & dotnet @publishArgs
        if ($LASTEXITCODE -ne 0) { throw 'AudioMix publish failed.' }

        $exe = Get-Item -LiteralPath (Join-Path $publish 'AudioMix.exe')
        $info = $exe.VersionInfo
        $fileVersion = '{0}.{1}.{2}.{3}' -f $info.FileMajorPart, $info.FileMinorPart, $info.FileBuildPart, $info.FilePrivatePart
        if ($info.ProductName -ne 'AudioMix' -or ($info.ProductVersion -split '\+', 2)[0] -ne $Version -or
            $fileVersion -ne "$Version.0") {
            throw 'The packaged executable metadata does not match the release version.'
        }
        foreach ($notice in @('NAudio-LICENSE.txt', 'CommunityToolkit.Mvvm-LICENSE.md', 'CommunityToolkit.Mvvm-ThirdPartyNotices.txt')) {
            if (-not (Test-Path -LiteralPath (Join-Path $publish "licenses/$notice") -PathType Leaf)) {
                throw "The published package is missing $notice."
            }
        }

        if (-not $FrameworkDependent) {
            # Copy the notices from the exact runtime packs used in this publish.
            $runtimeConfig = Get-Content -LiteralPath (Join-Path $publish 'AudioMix.runtimeconfig.json') -Raw | ConvertFrom-Json
            $assetsPath = Join-Path (Split-Path -Parent $project) 'obj/project.assets.json'
            $assets = Get-Content -LiteralPath $assetsPath -Raw | ConvertFrom-Json
            foreach ($framework in $runtimeConfig.runtimeOptions.includedFrameworks) {
                $packId = "$($framework.name).runtime.$Runtime".ToLowerInvariant()
                $pack = $assets.packageFolders.PSObject.Properties.Name | ForEach-Object {
                    Join-Path $_ "$packId/$($framework.version)"
                } | Where-Object { Test-Path -LiteralPath $_ -PathType Container } | Select-Object -First 1
                if (-not $pack) { throw "Could not locate the restored runtime pack $packId." }
                $notices = Get-ChildItem -LiteralPath $pack -File | Where-Object { $_.Name -match '^(LICENSE|THIRD-PARTY-NOTICES)(\.|$)' }
                if (-not $notices) { throw "The runtime pack $packId provides no license files." }
                foreach ($notice in $notices) {
                    Copy-Item -LiteralPath $notice.FullName -Destination (Join-Path $publish "licenses/$($framework.name)-$($notice.Name)")
                }
            }
        }
        else {
            # The framework-dependent ZIP still contains the Microsoft .NET app host.
            $dotnetRoot = & dotnet msbuild $project '-getProperty:NetCoreRoot'
            if ($LASTEXITCODE -ne 0) { throw 'Could not locate the .NET SDK notices.' }
            $dotnetRoot = ($dotnetRoot | Select-Object -Last 1).Trim()
            foreach ($name in @('LICENSE.txt', 'ThirdPartyNotices.txt')) {
                Copy-Item -LiteralPath (Join-Path $dotnetRoot $name) -Destination (Join-Path $publish "licenses/dotnet-$name")
            }
        }

        Add-Type -AssemblyName System.IO.Compression
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $temporaryArchive = Join-Path $work.FullName "$stem.zip"
        $zip = [IO.Compression.ZipFile]::Open($temporaryArchive, [IO.Compression.ZipArchiveMode]::Create)
        try {
            foreach ($file in Get-ChildItem -LiteralPath $publish -File -Recurse -Force) {
                if ($file.Extension -eq '.pdb') { continue }
                $entry = $file.FullName.Substring($publish.Length + 1).Replace('\', '/')
                [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, $entry) | Out-Null
            }
        }
        finally { $zip.Dispose() }
        $archive = Join-Path $output.FullName "$stem.zip"
        Move-Item -LiteralPath $temporaryArchive -Destination $archive -Force
        $checksum = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
        "$checksum  $stem.zip" | Set-Content -LiteralPath "$archive.sha256" -Encoding ASCII
        Write-Output "GitHub release tag: v$Version"
        Write-Output "Package: $archive"
    }
    finally {
        $resolvedWork = (Resolve-Path -LiteralPath $work.FullName).ProviderPath
        if ((Split-Path -Parent $resolvedWork) -eq $output.FullName -and
            (Split-Path -Leaf $resolvedWork) -match '^[0-9a-f]{32}$') {
            Remove-Item -LiteralPath $resolvedWork -Recurse -Force
        }
    }
}
finally {
    Pop-Location
}
