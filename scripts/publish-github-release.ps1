[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Tag,
    [Parameter(Mandatory)] [string] $AssetDirectory
)

. (Join-Path $PSScriptRoot 'portable-common.ps1')
$version = Get-ReleaseVersion $Tag
$assets = (Resolve-Path -LiteralPath $AssetDirectory).ProviderPath
$metadata = Get-Content -LiteralPath (Join-Path $assets 'build-metadata.json') -Raw | ConvertFrom-Json
$commit = & git rev-parse --verify HEAD
$prerelease = $version.Contains('-')
if ($LASTEXITCODE -ne 0 -or $commit -cnotmatch '^[0-9a-f]{40}$' -or
    $metadata.tag -cne $Tag -or $metadata.version -cne $version -or
    $metadata.sourceCommit -cne $commit -or $metadata.informationalVersion -cne "$version+$commit" -or
    $metadata.prerelease -ne $prerelease -or $metadata.runtime -ne $portableRuntime) {
    throw 'The downloaded build metadata does not match the tagged checkout.'
}

$binaries = @((Get-InstallerName $version), (Get-PortableArchiveName $version))
$expectedChecksums = @(foreach ($name in $binaries) {
    "$(Get-PortableHash (Join-Path $assets $name))  $name"
})
$recordedChecksums = @(Get-Content -LiteralPath (Join-Path $assets 'SHA256SUMS.txt'))
if (($expectedChecksums -join "`n") -cne ($recordedChecksums -join "`n")) {
    throw 'The downloaded release binaries do not match SHA256SUMS.txt.'
}
$releaseFiles = foreach ($name in $binaries + @('SHA256SUMS.txt', 'build-metadata.json')) {
    $file = Get-Item -LiteralPath (Join-Path $assets $name)
    [pscustomobject]@{ Name = $name; Path = $file.FullName; Size = $file.Length; Digest = "sha256:$(Get-PortableHash $file.FullName)" }
}

if (-not $env:GITHUB_TOKEN -or -not $env:GITHUB_REPOSITORY -or -not $env:GITHUB_API_URL) {
    throw 'The release publishing job requires the built-in GitHub token and repository context.'
}
$repoApi = "$env:GITHUB_API_URL/repos/$env:GITHUB_REPOSITORY"
$headers = @{
    Authorization = "Bearer $env:GITHUB_TOKEN"
    Accept = 'application/vnd.github+json'
    'X-GitHub-Api-Version' = '2022-11-28'
}

function Invoke-ReleaseApi([string] $Method, [string] $Path, $Body) {
    $request = @{ Method = $Method; Uri = "$repoApi/$Path"; Headers = $headers }
    if ($null -ne $Body) {
        $request.ContentType = 'application/json; charset=utf-8'
        $request.Body = $Body | ConvertTo-Json -Depth 5
    }
    Invoke-RestMethod @request
}

function Assert-RemoteTag {
    $reference = Invoke-ReleaseApi Get "git/ref/tags/$([uri]::EscapeDataString($Tag))"
    $target = $reference.object
    while ($target.type -eq 'tag') {
        $annotation = Invoke-ReleaseApi Get "git/tags/$($target.sha)"
        $target = $annotation.object
    }
    if ($target.type -ne 'commit' -or $target.sha -cne $commit) {
        throw "Remote tag $Tag no longer points to the built commit $commit."
    }
}

$releases = @(
    for ($index = 1; ; $index++) {
        $page = Invoke-ReleaseApi Get "releases?per_page=100&page=$index"
        foreach ($item in $page) {
            if ($item.tag_name -eq $Tag) {
                $state = if ($item.draft) { 'draft' } else { 'published' }
                throw "A $state release already exists for $Tag. Inspect $($item.html_url) before retrying."
            }
            $item
        }
        if (@($page).Count -lt 100) { break }
    }
)

$previous = $null
foreach ($candidate in ($releases | Where-Object { -not $_.draft -and ($prerelease -or -not $_.prerelease) } |
        Sort-Object published_at -Descending)) {
    $candidateRef = "refs/tags/$($candidate.tag_name)"
    & git show-ref --verify --quiet $candidateRef
    if ($LASTEXITCODE -ne 0) { continue }
    & git merge-base --is-ancestor $candidateRef $commit
    if ($LASTEXITCODE -eq 0) {
        $previous = $candidate.tag_name
        break
    }
}

Assert-RemoteTag
$generate = @{ tag_name = $Tag; target_commitish = $commit }
if ($previous) { $generate.previous_tag_name = $previous }
$generated = Invoke-ReleaseApi Post 'releases/generate-notes' $generate
$notes = @()
$changelogPath = Join-Path (Split-Path -Parent $PSScriptRoot) 'CHANGELOG.md'
if (Test-Path -LiteralPath $changelogPath) {
    $changelog = Get-Content -LiteralPath $changelogPath -Raw
    $section = [regex]::Match($changelog, "(?ms)^##[ \t]+\[?$([regex]::Escape($version))\]?(?:[ \t]+[^\r\n]*)?\r?\n(.*?)(?=^##[ \t]|\z)")
    if ($section.Success) { $notes += "## Changelog`n`n$($section.Groups[1].Value.Trim())" }
}
if ($generated.body) { $notes += $generated.body.Trim() }
$repoUrl = "$env:GITHUB_SERVER_URL/$env:GITHUB_REPOSITORY"
if ($previous) { $notes += "Previous release comparison: [$previous to $Tag]($repoUrl/compare/$([uri]::EscapeDataString($previous))...$Tag)." }
$notes += "## Install or upgrade`n`nRun the installer as your Windows user, or extract the entire portable ZIP and open AudioMix.exe. Exit AudioMix from the tray before upgrading. Existing settings and classification overrides remain in your user profile. Verify the downloads with SHA256SUMS.txt."
$notes += "## Platform and limitations`n`nTargets supported Windows 11 x64 releases. The package includes the .NET Desktop Runtime. AudioMix monitors one playback endpoint at a time. Hosted tests and package smoke checks do not verify physical audio hardware or clean-machine behavior."
if ((Get-AuthenticodeSignature -LiteralPath $releaseFiles[0].Path).Status -eq 'NotSigned') {
    $notes += 'The installer is unsigned and may trigger Windows SmartScreen.'
}

$draft = Invoke-ReleaseApi Post 'releases' @{
    tag_name = $Tag
    target_commitish = $commit
    name = "AudioMix $Tag"
    body = $notes -join "`n`n"
    draft = $true
    prerelease = $prerelease
    make_latest = 'false'
}
Write-Output "Draft created: $($draft.html_url)"
foreach ($file in $releaseFiles) {
    $uploadUri = $draft.upload_url.Split('{')[0] + '?name=' + [uri]::EscapeDataString($file.Name)
    Invoke-RestMethod -Method Post -Uri $uploadUri -Headers $headers -ContentType 'application/octet-stream' -InFile $file.Path | Out-Null
}

$uploaded = Invoke-ReleaseApi Get "releases/$($draft.id)"
if (-not $uploaded.draft -or $uploaded.tag_name -cne $Tag -or $uploaded.assets.Count -ne $releaseFiles.Count) {
    throw "Draft state or asset count changed unexpectedly for $Tag."
}
foreach ($file in $releaseFiles) {
    $asset = @($uploaded.assets | Where-Object { $_.name -ceq $file.Name })
    if ($asset.Count -ne 1 -or $asset[0].state -ne 'uploaded' -or
        $asset[0].size -ne $file.Size -or $asset[0].digest -cne $file.Digest) {
        throw "Uploaded asset verification failed for $($file.Name). The release remains a draft."
    }
}
Assert-RemoteTag
$latest = if ($prerelease) { 'false' } else { 'legacy' }
$release = Invoke-ReleaseApi Patch "releases/$($draft.id)" @{
    draft = $false
    prerelease = $prerelease
    make_latest = $latest
}
Write-Output "Published $($release.html_url)"
