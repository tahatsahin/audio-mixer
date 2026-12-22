[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Version,
    [string] $OutputDirectory = 'artifacts'
)

. (Join-Path $PSScriptRoot 'portable-common.ps1')
[void](Get-PortableArchiveName $Version)
$repository = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repository 'src/AudioMix.Desktop/AudioMix.Desktop.csproj'
$output = Get-PortableDirectory ($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory))
$parent = Get-PortableDirectory (Join-Path $output 'publish')
$destination = Join-Path $parent $portableRuntime
$work = New-PortableWorkDirectory $parent
$payload = Join-Path $work 'payload'
$backup = Join-Path $work 'previous'
$promoted = $false

Push-Location -LiteralPath $repository
try {
    $publishArgs = @('publish', $project, '-c', 'Release', '-r', 'win-x64', '--self-contained', 'true',
        '-o', $payload, "-p:Version=$Version", '-p:UseAppHost=true', '-p:PublishTrimmed=false',
        '-p:PublishAot=false', '-p:PublishSingleFile=false', '-p:PublishReadyToRun=false',
        '-p:CopyOutputSymbolsToPublishDirectory=false', '-p:DebugType=None',
        '-p:ContinuousIntegrationBuild=true', '-p:Deterministic=true', "-p:PathMap=$repository=/_/")
    & dotnet @publishArgs
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed (exit $LASTEXITCODE)." }

    $runtimeConfig = Get-Content -LiteralPath (Join-Path $payload 'AudioMix.runtimeconfig.json') -Raw | ConvertFrom-Json
    $assetsPath = Join-Path (Split-Path -Parent $project) 'obj/project.assets.json'
    $assets = Get-Content -LiteralPath $assetsPath -Raw | ConvertFrom-Json
    foreach ($framework in $runtimeConfig.runtimeOptions.includedFrameworks) {
        $packId = "$($framework.name).runtime.$portableRuntime".ToLowerInvariant()
        $pack = $assets.packageFolders.PSObject.Properties.Name | ForEach-Object {
            Join-Path $_ "$packId/$($framework.version)"
        } | Where-Object { Test-Path -LiteralPath $_ -PathType Container } | Select-Object -First 1
        if (-not $pack) { throw "Could not locate restored runtime pack $packId." }
        foreach ($notice in $portableNotices | Where-Object { $_ -clike "licenses/$($framework.name)-*" }) {
            $name = $notice.Substring("licenses/$($framework.name)-".Length)
            Copy-Item -LiteralPath (Join-Path $pack $name) -Destination (Join-Path $payload $notice)
        }
    }

    $inventory = Get-PortableInventory $payload
    Assert-PortablePayload $inventory $Version
    $manifest = [ordered]@{
        schema = 1
        version = $Version
        runtime = $portableRuntime
        files = @(
            foreach ($entry in $inventory.GetEnumerator()) {
                [ordered]@{ path = $entry.Key; size = $entry.Value.Length; sha256 = Get-PortableHash $entry.Value.FullName }
            }
        )
    }
    [IO.File]::WriteAllText((Join-Path $payload $portableManifest), ($manifest | ConvertTo-Json -Depth 4 -Compress))

    if (Test-Path -LiteralPath $destination) {
        $old = Get-PortableInventory $destination
        if ($old.Count -gt 0) {
            if (-not $old.ContainsKey($portableManifest)) { throw "Refusing to replace unmarked directory: $destination" }
            $marker = Get-Content -LiteralPath $old[$portableManifest].FullName -Raw | ConvertFrom-Json
            if ($marker.schema -ne 1 -or $marker.runtime -ne $portableRuntime) {
                throw "Refusing to replace a directory with an unrecognized manifest: $destination"
            }
        }
        Move-Item -LiteralPath $destination -Destination $backup
    }
    Move-Item -LiteralPath $payload -Destination $destination
    $promoted = $true
    Write-Output "Published AudioMix $Version to $destination"
}
finally {
    try {
        if (-not $promoted -and (Test-Path -LiteralPath $backup)) {
            Move-Item -LiteralPath $backup -Destination $destination
        }
        Remove-PortableWorkDirectory $parent $work
    }
    finally { Pop-Location }
}
