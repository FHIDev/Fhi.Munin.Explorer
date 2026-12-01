<#
.SYNOPSIS
    The package's dependency floors at a commit, and whether a release raises one without telling hosts.

.DESCRIPTION
    A host that pins a dependency below the package's floor gets NU1605 at restore (Fhi.Metadata-l9l2n.202).
    Reads git, not the working tree; assert-package-contents.sh holds the reading to the packed nuspec.

    With -Ref alone: prints one "<id> <version>" line per floor, sorted.
    With -Version as well: prints each floor beside the previous release's (the newest v* tag in
    -Ref's history other than v<Version>), and exits 1 when a floor rose or a dependency was added
    and no "Notes for hosts" fragment in changelog.d at -Ref names both the package and the new version.

.EXAMPLE
    pwsh ./scripts/dependency-floors.ps1 -Ref HEAD -Version 2.26.0
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Ref,
    [string]$Version = ''
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$ProjectFiles = @('Directory.Build.props', 'src/Fhi.Munin.Explorer/Fhi.Munin.Explorer.csproj')

function Get-GitText([string]$Spec) {
    $text = git show $Spec 2>$null
    if ($LASTEXITCODE -ne 0) { return $null }
    return ($text -join "`n")
}

function ConvertTo-Floor([string]$Raw, [string]$Id, [string]$Spec) {
    $v = $Raw.Trim()
    if ($v -notmatch '^\d+(\.\d+){0,3}(-[0-9A-Za-z.-]+)?$') {
        throw "$Spec`: PackageReference $Id has Version '$Raw', which is not a plain version this script can compare. Read the floor from the packed nuspec by hand."
    }
    $parts = ($v -split '-', 2)
    $numbers = @($parts[0] -split '\.')
    while ($numbers.Count -lt 3) { $numbers += '0' }
    $normal = $numbers -join '.'
    if ($parts.Count -eq 2) { $normal += "-$($parts[1])" }
    return $normal
}

function Get-Floors([string]$At) {
    $floors = [ordered]@{}
    foreach ($file in $ProjectFiles) {
        $text = Get-GitText "${At}:$file"
        if ($null -eq $text) { continue }
        [xml]$doc = $text
        foreach ($item in $doc.SelectNodes('//*[local-name()="PackageReference"]')) {
            $id = $item.GetAttribute('Include')
            if (-not $id) { continue }
            $private = $item.GetAttribute('PrivateAssets')
            $child = $item.SelectSingleNode('*[local-name()="PrivateAssets"]')
            if ($child) { $private = $child.InnerText }
            if ($private -and $private.Trim() -ieq 'all') { continue }
            $raw = $item.GetAttribute('Version')
            $vchild = $item.SelectSingleNode('*[local-name()="Version"]')
            if ($vchild) { $raw = $vchild.InnerText }
            if (-not $raw) { throw "${At}:$file`: PackageReference $id has no Version." }
            $floors[$id] = ConvertTo-Floor $raw $id "${At}:$file"
        }
    }
    return $floors
}

# Numeric parts first; at equal numbers a release outranks its prerelease, as NuGet orders them.
function Compare-Floor([string]$A, [string]$B) {
    $pa = $A -split '-', 2; $pb = $B -split '-', 2
    $na = [version](@($pa[0] -split '\.')[0..2] -join '.')
    $nb = [version](@($pb[0] -split '\.')[0..2] -join '.')
    if ($na -ne $nb) { return $na.CompareTo($nb) }
    $preA = if ($pa.Count -eq 2) { $pa[1] } else { $null }
    $preB = if ($pb.Count -eq 2) { $pb[1] } else { $null }
    if ($preA -eq $preB) { return 0 }
    if ($null -eq $preA) { return 1 }
    if ($null -eq $preB) { return -1 }
    return [string]::CompareOrdinal($preA, $preB)
}

function Get-HostNotes([string]$At) {
    $notes = @()
    $names = git ls-tree --name-only "${At}:changelog.d" 2>$null
    if ($LASTEXITCODE -ne 0) { return $notes }
    foreach ($name in $names) {
        if ($name -notlike '*.md' -or $name -eq 'README.md') { continue }
        $text = Get-GitText "${At}:changelog.d/$name"
        if ($null -eq $text) { continue }
        $first = ($text -split "`n", 2)[0].Trim()
        if ($first -match '^category:\s*Notes for hosts$') { $notes += [pscustomobject]@{ Name = $name; Text = $text } }
    }
    return $notes
}

function Test-Named([string]$Text, [string]$Id, [string]$Floor) {
    $idPattern = '(?<![\w.])' + [regex]::Escape($Id) + '(?![\w]|\.\w)'
    $versionPattern = '(?<![\w.])' + [regex]::Escape($Floor) + '(?![\w]|\.\w)'
    return ($Text -imatch $idPattern) -and ($Text -match $versionPattern)
}

$sha = git rev-parse --verify --quiet "$Ref^{commit}"
if ($LASTEXITCODE -ne 0 -or -not $sha) { throw "'$Ref' is not a commit." }
$current = Get-Floors $sha

if (-not $Version) {
    foreach ($id in ($current.Keys | Sort-Object)) { "$id $($current[$id])" }
    exit 0
}

$previousTag = git tag --merged $sha --list 'v*' --sort=-v:refname |
    Where-Object { $_ -ne "v$Version" } | Select-Object -First 1
Write-Host ''
if (-not $previousTag) {
    Write-Host "Dependency floors: no earlier v* tag in the history of $Ref, so nothing to compare (run 'git fetch --tags' first if one should be there)."
    foreach ($id in ($current.Keys | Sort-Object)) { Write-Host ("  {0,-50} {1}" -f $id, $current[$id]) }
    exit 0
}

$previous = Get-Floors $previousTag
$notes = @(Get-HostNotes $sha)
$unnoted = @()
Write-Host "Dependency floors, $previousTag -> $Version (a host pinning any of these lower gets NU1605):"
Write-Host ("  {0,-50} {1,-14} {2,-14} {3}" -f 'package', $previousTag, $Version, '')
foreach ($id in (@($current.Keys) + @($previous.Keys) | Sort-Object -Unique)) {
    $old = if ($previous.Contains($id)) { $previous[$id] } else { $null }
    $new = if ($current.Contains($id)) { $current[$id] } else { $null }
    $status = ''
    if ($null -eq $new) { $status = 'removed' }
    elseif ($null -eq $old -or (Compare-Floor $new $old) -gt 0) {
        $status = if ($null -eq $old) { 'ADDED' } else { 'RAISED' }
        $by = @($notes | Where-Object { Test-Named $_.Text $id $new } | ForEach-Object Name)
        if ($by.Count -gt 0) { $status += " (noted in $($by -join ', '))" }
        else { $status += ' - no host note'; $unnoted += [pscustomobject]@{ Id = $id; Floor = $new } }
    }
    elseif ((Compare-Floor $new $old) -lt 0) { $status = 'lowered' }
    $oldText = if ($null -eq $old) { '-' } else { $old }
    $newText = if ($null -eq $new) { '-' } else { $new }
    Write-Host ("  {0,-50} {1,-14} {2,-14} {3}" -f $id, $oldText, $newText, $status)
}

if ($unnoted.Count -eq 0) { exit 0 }

Write-Host ''
Write-Host "::error::$($unnoted.Count) dependency floor(s) rose since $previousTag with no 'Notes for hosts' fragment naming the package and its new version."
Write-Host 'A host that pins one of them lower gets NU1605 at restore. Add a fragment such as changelog.d/<bead>-hosts.md:'
Write-Host ''
Write-Host 'category: Notes for hosts'
foreach ($u in $unnoted) {
    Write-Host "- **$($u.Id) $($u.Floor) is now the lowest version a host can pin.** A host that pins it lower gets NU1605 at restore; raise the pin to $($u.Floor) or later with this update."
}
exit 1
