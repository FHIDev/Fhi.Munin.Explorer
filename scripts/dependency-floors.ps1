<#
.SYNOPSIS
    The package's dependency floors at a commit, and whether a release raises one without telling hosts.

.DESCRIPTION
    A host that pins a dependency below the package's floor gets NU1605 at restore, unless the ASP.NET Core shared
    framework carries that package at or above the pin: a Web SDK host then gets the NU1510 warning, which asks it
    to remove the pin (Fhi.Metadata-l9l2n.202, l9l2n.230).
    Reads git, not the working tree; assert-package-contents.sh holds the reading to the packed nuspec.

    With -Ref alone: prints one "<id> <version>" line per floor, sorted.
    With -Version as well: prints each floor beside the previous release's (the newest release-version
    tag, v1.2.3 or v1.2.3-pre, in -Ref's history other than v<Version>), and exits 1 when a floor rose
    or a dependency was added and no "Notes for hosts" bullet in changelog.d at -Ref names both the
    package and the new version in its lead (a leading bold, else its first sentence). Conditions on a
    PackageReference are not read: a conditioned one counts as shipped, which the nuspec check flags.
    Exit 2 means the script could not read the floors (a git failure, a version it cannot compare, the
    project file gone, or no earlier tag in a release run).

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
trap { Write-Host "::error::dependency-floors.ps1 could not read the floors: $_"; exit 2 }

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
    $numbers = @($parts[0] -split '\.' | ForEach-Object { [string][long]$_ })
    while ($numbers.Count -lt 3) { $numbers += '0' }
    # pack writes 1.2.3.0 as 1.2.3, as NuGet normalises a zero fourth part away.
    if ($numbers.Count -eq 4 -and $numbers[3] -eq '0') { $numbers = $numbers[0..2] }
    $normal = $numbers -join '.'
    if ($parts.Count -eq 2) { $normal += "-$($parts[1])" }
    return $normal
}

function Get-Floors([string]$At) {
    $floors = [ordered]@{}
    foreach ($file in $ProjectFiles) {
        $text = Get-GitText "${At}:$file"
        if ($null -eq $text -and $file -eq $ProjectFiles[-1]) { throw "${At} has no $file; if the project moved since that release, compare its floors by hand once and update `$ProjectFiles." }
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

function Get-Numbers([string]$Release) {
    $n = @($Release -split '\.' | ForEach-Object { [long]$_ })
    while ($n.Count -lt 4) { $n += [long]0 }
    return $n
}

# NuGet's order: numbers first, a release above its prerelease, then the labels part by part,
# numeric parts as numbers and below alphanumeric ones, case ignored.
function Compare-Floor([string]$A, [string]$B) {
    $pa = $A -split '-', 2; $pb = $B -split '-', 2
    $na = Get-Numbers $pa[0]; $nb = Get-Numbers $pb[0]
    for ($i = 0; $i -lt 4; $i++) { if ($na[$i] -ne $nb[$i]) { return $na[$i].CompareTo($nb[$i]) } }
    $preA = if ($pa.Count -eq 2) { $pa[1] } else { $null }
    $preB = if ($pb.Count -eq 2) { $pb[1] } else { $null }
    if ($null -eq $preA -and $null -eq $preB) { return 0 }
    if ($null -eq $preA) { return 1 }
    if ($null -eq $preB) { return -1 }
    $la = @($preA -split '\.'); $lb = @($preB -split '\.')
    for ($i = 0; $i -lt [math]::Min($la.Count, $lb.Count); $i++) {
        $x = $la[$i]; $y = $lb[$i]
        $xn = $x -match '^\d+$'; $yn = $y -match '^\d+$'
        if ($xn -and $yn) { $c = ([long]$x).CompareTo([long]$y) }
        elseif ($xn) { $c = -1 }
        elseif ($yn) { $c = 1 }
        else { $c = [string]::Compare($x, $y, [StringComparison]::OrdinalIgnoreCase) }
        if ($c -ne 0) { return [math]::Sign($c) }
    }
    return $la.Count.CompareTo($lb.Count)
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
        if ($first -notmatch '^category:\s*Notes for hosts$') { continue }
        $bullets = @()
        $open = $false
        foreach ($line in ($text -split "`r?`n" | Select-Object -Skip 1)) {
            if ($line -match '^\s*[-*]\s') { $bullets += $line; $open = $true }
            elseif ($line.Trim() -eq '') { $open = $false }
            elseif ($bullets.Count -gt 0 -and $open) { $bullets[-1] += " $line" }
        }
        $notes += [pscustomobject]@{ Name = $name; Bullets = $bullets }
    }
    return $notes
}

# Package and version must share one bullet's lead, the only part the feed shows; the
# lookarounds keep Logging from matching Logging.Abstractions and 10.0.15 from 10.0.150 or 10.0.15-rc.
function Test-Named($Note, [string]$Id, [string]$Floor) {
    $idPattern = '(?<![\w.])' + [regex]::Escape($Id) + '(?![\w]|\.\w)'
    $versionPattern = '(?<![\w.])v?' + [regex]::Escape($Floor) + '(?![\w-]|\.\w)'
    foreach ($bullet in $Note.Bullets) {
        # The lead as flatten-release-notes.sh lifts it: a leading bold, else the first sentence.
        $body = $bullet -replace '^\s*[-*]\s+', ''
        $text = if ($body -match '^\*\*([^*]+)\*\*') { $Matches[1] } else { $body -replace '[.?!] .*$', '' }
        if (($text -imatch $idPattern) -and ($text -match $versionPattern)) { return $true }
    }
    return $false
}

$sha = git rev-parse --verify --quiet "$Ref^{commit}"
if ($LASTEXITCODE -ne 0 -or -not $sha) { throw "'$Ref' is not a commit." }
$current = Get-Floors $sha

if (-not $Version) {
    foreach ($id in ($current.Keys | Sort-Object)) { "$id $($current[$id])" }
    exit 0
}

# The suffix setting sorts v1.0.0-rc.1 below v1.0.0; git's default puts it above.
$tags = @(git -c versionsort.suffix=- tag --merged $sha --list 'v*' --sort=-v:refname)
if ($LASTEXITCODE -ne 0) { throw "git tag --merged $sha failed." }
# Only tags release.yml accepts as a version; a refused or stray v* tag is no release.
$released = '^v(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-[0-9A-Za-z.]+)?$'
$previousTag = $tags | Where-Object { $_ -match $released -and $_ -ne "v$Version" } | Select-Object -First 1
Write-Host ''
if (-not $previousTag) {
    Write-Host "Dependency floors: no earlier v* tag in the history of $Ref, so nothing to compare (run 'git fetch --tags' first if one should be there)."
    foreach ($id in ($current.Keys | Sort-Object)) { Write-Host ("  {0,-50} {1}" -f $id, $current[$id]) }
    if ($env:GITHUB_ACTIONS -eq 'true') {
        Write-Host '::error::dependency-floors.ps1 could not read the floors: a release run must have the earlier tags to compare with; fetch them (fetch-depth: 0).'
        exit 2
    }
    exit 0
}

$previous = Get-Floors $previousTag
$notes = @(Get-HostNotes $sha)
$unnoted = @()
Write-Host "Dependency floors, $previousTag -> $Version (a host pinning one lower gets NU1605, or NU1510 where the shared framework carries it at or above the pin):"
Write-Host ("  {0,-50} {1,-14} {2,-14} {3}" -f 'package', $previousTag, $Version, '')
foreach ($id in (@($current.Keys) + @($previous.Keys) | Sort-Object -Unique)) {
    $old = if ($previous.Contains($id)) { $previous[$id] } else { $null }
    $new = if ($current.Contains($id)) { $current[$id] } else { $null }
    $status = ''
    if ($null -eq $new) { $status = 'removed' }
    elseif ($null -eq $old -or (Compare-Floor $new $old) -gt 0) {
        $status = if ($null -eq $old) { 'ADDED' } else { 'RAISED' }
        $by = @($notes | Where-Object { Test-Named $_ $id $new } | ForEach-Object Name)
        if ($by.Count -gt 0) { $status += " (noted in $($by -join ', '))" }
        else { $status += ' - no host note in a lead'; $unnoted += [pscustomobject]@{ Id = $id; Floor = $new } }
    }
    elseif ((Compare-Floor $new $old) -lt 0) { $status = 'lowered' }
    $oldText = if ($null -eq $old) { '-' } else { $old }
    $newText = if ($null -eq $new) { '-' } else { $new }
    Write-Host ("  {0,-50} {1,-14} {2,-14} {3}" -f $id, $oldText, $newText, $status)
}

if ($unnoted.Count -eq 0) { exit 0 }

Write-Host ''
Write-Host "::error::$($unnoted.Count) dependency floor(s) rose since $previousTag with no 'Notes for hosts' bullet naming the package and its new version in its lead (its leading bold, else its first sentence)."
Write-Host 'A host that pins one of them lower gets NU1605 at restore, or the NU1510 warning where the ASP.NET Core shared framework carries it at or above the pin. Add a fragment such as changelog.d/<bead>-hosts.md:'
Write-Host ''
Write-Host 'category: Notes for hosts'
foreach ($u in $unnoted) {
    Write-Host "- **$($u.Id) $($u.Floor) is the package's new floor.** A host that pins it lower gets NU1605 at restore; raise the pin to $($u.Floor) or later with this update. Where the ASP.NET Core shared framework carries the package at or above the pin, a Web SDK host gets the NU1510 warning instead, and removing the pin clears it."
}
exit 1
