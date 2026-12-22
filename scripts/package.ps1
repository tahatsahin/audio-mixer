[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Version,
    [string] $OutputDirectory = 'artifacts',
    [switch] $IncludeInstaller,
    [string] $CompilerPath
)

. (Join-Path $PSScriptRoot 'portable-common.ps1')
$name = Get-PortableArchiveName $Version
$output = Get-PortableDirectory ($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory))
$publish = Join-Path $output 'publish/win-x64'
$inventory = Get-PortableInventory $publish
Assert-PortableManifest $inventory $Version
$parent = Get-PortableDirectory (Join-Path $output 'packages')
$destination = Join-Path $parent $name
foreach ($path in @($destination, "$destination.sha256")) {
    $existing = Get-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue
    if ($null -ne $existing -and ($existing.PSIsContainer -or ($existing.Attributes -band [IO.FileAttributes]::ReparsePoint))) {
        throw "Refusing to replace a non-file package output: $path"
    }
}

$work = New-PortableWorkDirectory $parent
try {
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = Join-Path $work $name
    $zip = [IO.Compression.ZipFile]::Open($archive, [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($entry in $inventory.GetEnumerator()) {
            $item = $zip.CreateEntry($entry.Key, [IO.Compression.CompressionLevel]::Optimal)
            $item.LastWriteTime = [DateTimeOffset]::new(2000, 1, 1, 0, 0, 0, [TimeSpan]::Zero)
            $item.ExternalAttributes = 0
            $source = $entry.Value.OpenRead()
            try {
                $stream = $item.Open()
                try { $source.CopyTo($stream) }
                finally { $stream.Dispose() }
            }
            finally { $source.Dispose() }
        }
    }
    finally { $zip.Dispose() }
    [IO.File]::WriteAllText("$archive.sha256", "$(Get-PortableHash $archive)  $name" + [char]10)
    Move-Item -LiteralPath $archive -Destination $destination -Force
    Move-Item -LiteralPath "$archive.sha256" -Destination "$destination.sha256" -Force
    Write-Output "Packaged $destination"
}
finally { Remove-PortableWorkDirectory $parent $work }

if ($IncludeInstaller) {
    & (Join-Path $PSScriptRoot 'build-installer.ps1') -Version $Version -OutputDirectory $output -CompilerPath $CompilerPath
}
