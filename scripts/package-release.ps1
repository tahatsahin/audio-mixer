[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Tag,
    [string] $OutputDirectory = 'artifacts/tagged-release',
    [string] $CompilerPath
)

. (Join-Path $PSScriptRoot 'portable-common.ps1')
$version = Get-ReleaseVersion $Tag
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)

Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
try {
    $commit = & git rev-parse --verify HEAD
    if ($LASTEXITCODE -ne 0 -or $commit -cnotmatch '^[0-9a-f]{40}$') { throw 'Could not identify the source commit.' }
    $sdk = & dotnet --version
    if ($LASTEXITCODE -ne 0) { throw 'Could not identify the .NET SDK.' }

    & (Join-Path $PSScriptRoot 'publish.ps1') -Version $version -OutputDirectory $output
    $executable = Get-Item -LiteralPath (Join-Path $output 'publish/win-x64/AudioMix.exe')
    if ($executable.VersionInfo.ProductVersion -cne "$version+$commit") {
        throw 'The packaged app does not identify the requested version and source commit.'
    }
    & (Join-Path $PSScriptRoot 'package.ps1') -Version $version -OutputDirectory $output -IncludeInstaller -CompilerPath $CompilerPath
    & (Join-Path $PSScriptRoot 'verify-package.ps1') -Version $version -OutputDirectory $output

    $packages = Join-Path $output 'packages'
    $checksums = foreach ($name in @((Get-InstallerName $version), (Get-PortableArchiveName $version))) {
        $path = Join-Path $packages $name
        $checksum = "$(Get-PortableHash $path)  $name"
        if ((Get-Content -LiteralPath "$path.sha256" -Raw).TrimEnd() -cne $checksum) {
            throw "Checksum mismatch: $name"
        }
        $checksum
    }
    [IO.File]::WriteAllLines((Join-Path $packages 'SHA256SUMS.txt'), [string[]]$checksums)
    $metadata = [ordered]@{
        tag = $Tag
        version = $version
        prerelease = $version.Contains('-')
        sourceCommit = $commit
        informationalVersion = $executable.VersionInfo.ProductVersion
        dotnetSdk = $sdk
        runtime = $portableRuntime
    }
    [IO.File]::WriteAllText((Join-Path $packages 'build-metadata.json'), ($metadata | ConvertTo-Json))
}
finally { Pop-Location }
