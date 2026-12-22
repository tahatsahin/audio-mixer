[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Version,
    [string] $OutputDirectory = 'artifacts',
    [switch] $SkipLaunch
)

. (Join-Path $PSScriptRoot 'portable-common.ps1')
$name = Get-PortableArchiveName $Version
$output = Get-PortableDirectory ($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory))
$parent = Get-PortableDirectory (Join-Path $output 'packages')
$archive = Join-Path $parent $name
$expected = "$(Get-PortableHash $archive)  $name"
if ((Get-Content -LiteralPath "$archive.sha256" -Raw).TrimEnd() -cne $expected) {
    throw "ZIP checksum mismatch: $name"
}

$work = New-PortableWorkDirectory $parent
try {
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($archive)
    $payload = Join-Path $work 'extracted'
    try {
        $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        foreach ($entry in $zip.Entries) {
            Assert-PortableEntryPath $entry.FullName
            if (-not $names.Add($entry.FullName)) { throw "Duplicate ZIP entry: $($entry.FullName)" }
        }
        [IO.Compression.ZipFileExtensions]::ExtractToDirectory($zip, $payload)
    }
    finally { $zip.Dispose() }

    $inventory = Get-PortableInventory $payload
    Assert-PortableManifest $inventory $Version
    Write-Output "Verified and extracted $($inventory.Count) package files from $name."

    if (-not $SkipLaunch) {
        $startArgs = @{
            FilePath = $inventory['AudioMix.exe'].FullName
            ArgumentList = '--verify-portable-package'
            WorkingDirectory = $payload
            WindowStyle = 'Hidden'
            PassThru = $true
        }
        $process = Start-Process @startArgs
        try {
            if (-not $process.WaitForExit(30000)) {
                $process.Kill()
                $process.WaitForExit()
                throw 'AudioMix did not exit within 30 seconds in package smoke-test mode.'
            }
            if ($process.ExitCode -ne 0) { throw "AudioMix package smoke launch failed (exit $($process.ExitCode))." }
            Write-Output 'AudioMix.exe launched from the extracted ZIP and initialized WPF resources.'
        }
        finally { $process.Dispose() }
    }
}
finally { Remove-PortableWorkDirectory $parent $work }
