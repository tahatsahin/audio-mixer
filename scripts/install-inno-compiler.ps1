[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $OutputDirectory
)

. (Join-Path $PSScriptRoot 'portable-common.ps1')
$directory = Get-PortableDirectory ($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputDirectory))
$work = New-PortableWorkDirectory $directory
try {
    $bootstrap = Join-Path $work 'innosetup-6.7.4.exe'
    $url = 'https://github.com/jrsoftware/issrc/releases/download/is-6_7_4/innosetup-6.7.4.exe'
    $expectedHash = 'a549929319f9120716677c685535ca4671e4b937b5fdc87e2585f32d8eb30e8c'
    Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $bootstrap
    if ((Get-PortableHash $bootstrap) -cne $expectedHash) { throw 'Inno Setup download checksum mismatch.' }
    $signature = Get-AuthenticodeSignature -LiteralPath $bootstrap
    if ($signature.Status -ne 'Valid' -or
        $signature.SignerCertificate.GetNameInfo([Security.Cryptography.X509Certificates.X509NameType]::SimpleName, $false) -ne 'Pyrsys B.V.') {
        throw "Inno Setup download failed its publisher signature check ($($signature.Status))."
    }

    $destination = Join-Path $directory 'Inno Setup 6.7.4'
    $arguments = @('/CURRENTUSER', '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART',
        '/NOICONS', '/TASKS=""', "/DIR=""$destination""")
    $process = Start-Process -FilePath $bootstrap -ArgumentList $arguments -WindowStyle Hidden -Wait -PassThru
    try {
        if ($process.ExitCode -ne 0) { throw "Inno Setup installation failed (exit $($process.ExitCode))." }
    }
    finally { $process.Dispose() }
    (Get-Item -LiteralPath (Join-Path $destination 'ISCC.exe')).FullName
}
finally { Remove-PortableWorkDirectory $directory $work }
