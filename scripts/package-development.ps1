[CmdletBinding()]
param(
    [Parameter(Mandatory)] [ValidateRange(1, 2147483647)] [int] $RunNumber,
    [ValidateRange(1, 2147483647)] [int] $RunAttempt = 1,
    [string] $OutputDirectory = 'artifacts/development',
    [string] $CompilerPath
)

. (Join-Path $PSScriptRoot 'portable-common.ps1')
$output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
$repository = Split-Path -Parent $PSScriptRoot

Push-Location -LiteralPath $repository
try {
    $baseVersion = & dotnet msbuild src/AudioMix.Desktop/AudioMix.Desktop.csproj -getProperty:Version
    if ($LASTEXITCODE -ne 0) { throw 'Could not read the AudioMix application version.' }
    $baseVersion = ($baseVersion | Select-Object -Last 1).Trim()
    if ((Get-PackageNumericVersion $baseVersion) -ne $baseVersion) {
        throw 'Development packaging requires a three-part base version.'
    }
    $commit = & git rev-parse --verify HEAD
    if ($LASTEXITCODE -ne 0 -or $commit -cnotmatch '^[0-9a-f]{40}$') { throw 'Could not read the source commit.' }
    $sdk = & dotnet --version
    if ($LASTEXITCODE -ne 0) { throw 'Could not read the .NET SDK version.' }

    $version = "$baseVersion-dev.$RunNumber.$RunAttempt"
    & (Join-Path $PSScriptRoot 'publish.ps1') -Version $version -OutputDirectory $output
    $executable = Get-Item -LiteralPath (Join-Path $output 'publish/win-x64/AudioMix.exe')
    if ($executable.VersionInfo.ProductVersion -cne "$version+$commit") {
        throw 'The published AudioMix executable does not identify this version and source commit.'
    }
    & (Join-Path $PSScriptRoot 'package.ps1') -Version $version -OutputDirectory $output -IncludeInstaller -CompilerPath $CompilerPath
    & (Join-Path $PSScriptRoot 'verify-package.ps1') -Version $version -OutputDirectory $output

    $packages = Join-Path $output 'packages'
    $filenames = @((Get-PortableArchiveName $version), (Get-InstallerName $version))
    $checksums = foreach ($filename in $filenames) {
        $path = Join-Path $packages $filename
        $line = "$(Get-PortableHash $path)  $filename"
        if ((Get-Content -LiteralPath "$path.sha256" -Raw).TrimEnd() -cne $line) {
            throw "Checksum mismatch for $filename."
        }
        $line
    }
    [IO.File]::WriteAllLines((Join-Path $packages 'SHA256SUMS.txt'), [string[]]$checksums)
    $metadata = [ordered]@{
        channel = 'development'
        version = $version
        baseVersion = $baseVersion
        informationalVersion = $executable.VersionInfo.ProductVersion
        sourceCommit = $commit
        sourceRef = $env:GITHUB_REF
        workflowRunId = $env:GITHUB_RUN_ID
        runNumber = $RunNumber
        runAttempt = $RunAttempt
        dotnetSdk = $sdk
        runtime = $portableRuntime
        files = $filenames
    }
    [IO.File]::WriteAllText((Join-Path $packages 'build-metadata.json'), ($metadata | ConvertTo-Json -Depth 3))
    if ($env:GITHUB_OUTPUT) { "version=$version" >> $env:GITHUB_OUTPUT }
}
finally { Pop-Location }
