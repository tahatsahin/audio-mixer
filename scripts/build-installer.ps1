[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Version,
    [string] $OutputDirectory = 'artifacts',
    [string] $PublishedDirectory,
    [string] $InstallerOutputDirectory,
    [ValidateSet('win-x64')] [string] $TargetArchitecture = 'win-x64',
    [string] $CompilerPath
)

. (Join-Path $PSScriptRoot 'portable-common.ps1')
$numericVersion = Get-PackageNumericVersion $Version
$resolver = $ExecutionContext.SessionState.Path
$output = $resolver.GetUnresolvedProviderPathFromPSPath($OutputDirectory)
if (-not $PublishedDirectory) { $PublishedDirectory = Join-Path $output 'publish/win-x64' }
if (-not $InstallerOutputDirectory) { $InstallerOutputDirectory = Join-Path $output 'packages' }
$publish = (Resolve-Path -LiteralPath $PublishedDirectory).ProviderPath
$inventory = Get-PortableInventory $publish
Assert-PortableManifest $inventory $Version
$parent = Get-PortableDirectory ($resolver.GetUnresolvedProviderPathFromPSPath($InstallerOutputDirectory))

if (-not $CompilerPath) {
    $compilerCommand = Get-Command ISCC.exe -CommandType Application -ErrorAction SilentlyContinue
    if (-not $compilerCommand) { throw 'Install Inno Setup 6.7.4 and pass -CompilerPath or put ISCC.exe on PATH.' }
    $CompilerPath = $compilerCommand.Source
}
$compiler = Get-Item -LiteralPath $CompilerPath

$name = Get-InstallerName $Version
$destination = Join-Path $parent $name
foreach ($path in @($destination, "$destination.sha256")) {
    $existing = Get-Item -LiteralPath $path -Force -ErrorAction SilentlyContinue
    if ($null -ne $existing -and ($existing.PSIsContainer -or ($existing.Attributes -band [IO.FileAttributes]::ReparsePoint))) {
        throw "Refusing to replace a non-file installer output: $path"
    }
}

$work = New-PortableWorkDirectory $parent
try {
    $script = Join-Path (Split-Path -Parent $PSScriptRoot) 'installer/AudioMix.iss'
    & $compiler.FullName /Q "/DAppVersion=$Version" "/DAppNumericVersion=$numericVersion" "/DPublishedDir=$publish" "/DInstallerOutputDir=$work" "/DTargetArchitecture=$TargetArchitecture" $script
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup compilation failed (exit $LASTEXITCODE)." }

    $installer = Get-Item -LiteralPath (Join-Path $work $name)
    if ($installer.VersionInfo.ProductName.Trim() -ne 'AudioMix' -or
        $installer.VersionInfo.ProductVersion.Trim() -ne $Version -or $installer.VersionInfo.FileVersion.Trim() -ne "$numericVersion.0") {
        throw "Unexpected installer metadata: $($installer.VersionInfo.ProductName), product $($installer.VersionInfo.ProductVersion), file $($installer.VersionInfo.FileVersion). Expected AudioMix $Version ($numericVersion.0)."
    }
    [IO.File]::WriteAllText("$($installer.FullName).sha256", "$(Get-PortableHash $installer.FullName)  $name" + [char]10)
    Move-Item -LiteralPath $installer.FullName -Destination $destination -Force
    Move-Item -LiteralPath "$($installer.FullName).sha256" -Destination "$destination.sha256" -Force
    Write-Output "Built $destination"
}
finally { Remove-PortableWorkDirectory $parent $work }
