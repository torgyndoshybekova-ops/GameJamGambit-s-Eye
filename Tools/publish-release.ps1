# Publishes Builds\GambitsEye-vX.Y.Z-Windows.zip as GitHub release vX.Y.Z on the current, already pushed commit.
#
#   powershell -ExecutionPolicy Bypass -File Tools\publish-release.ps1 -Version 0.9.1
#
# Order: Tools\build-windows.ps1 -> commit ProjectSettings.asset -> git push -> this script.
# Needs the GitHub CLI logged in once (gh auth login) with write access to the repository.
# 0.x versions go out as pre-releases, 1.0.0 and later as the latest release.
# If the release already exists, the zip on it is replaced.
#   ... -DryRun    print the release notes instead of publishing
param([Parameter(Mandatory = $true)][string]$Version, [switch]$DryRun)
# Exit codes are checked by hand: in Windows PowerShell 5.1 "Stop" turns any redirected stderr line of gh/git into an error
$ErrorActionPreference = "Continue"
[Console]::OutputEncoding = New-Object System.Text.UTF8Encoding $false
$repo = Split-Path -Parent $PSScriptRoot
$zip = Join-Path $repo "Builds\GambitsEye-v$Version-Windows.zip"
$tag = "v$Version"

function Fail([string]$why) { Write-Host "FAILED: $why"; exit 1 }

if ($Version -notmatch '^\d+\.\d+\.\d+$') { Fail "version '$Version' is not X.Y.Z" }
if (-not (Test-Path $zip)) { Fail "no $zip; build it first with Tools\build-windows.ps1" }
if (-not (Get-Command gh -ErrorAction SilentlyContinue)) { Fail "GitHub CLI (gh) is not installed" }
$null = gh auth status 2>&1
if ($LASTEXITCODE -ne 0 -and -not $DryRun) { Fail "gh is not logged in; run: gh auth login" }

$url = (git -C $repo remote get-url origin).Trim()
if ($url -notmatch 'github\.com[:/](.+?/.+?)(\.git)?$') { Fail "origin is not a GitHub repository: $url" }
$slug = $Matches[1]

$head = (git -C $repo rev-parse HEAD).Trim()
git -C $repo fetch --quiet --tags origin
$pushed = git -C $repo branch -r --contains $head
if (-not $pushed) { Fail "commit $($head.Substring(0, 7)) is not on GitHub yet; push the branch first" }

# What changed since the previous release tag
$previous = git -C $repo describe --tags --abbrev=0 --match "v*" "$head^" 2>$null
$range = if ($LASTEXITCODE -eq 0 -and $previous) { "$previous..$head" } else { "-15 $head" }
$changes = @(git -C $repo log --no-merges --format="- %s" $range.Split(' ') | Select-Object -First 30)

$notes = @(
    "Windows build $tag from commit $($head.Substring(0, 7)).",
    "",
    "**How to run:** download GambitsEye-$tag-Windows.zip, unpack the whole archive,",
    "open the GambitsEye-$tag folder and start GambitsEye.exe. The version is shown in the bottom-right corner of the menu.",
    "",
    $(if ($previous) { "**Changes since ${previous}:**" } else { "**Recent changes:**" })
) + $changes
$notesFile = Join-Path $env:TEMP "gambitseye-notes-$Version.md"
[IO.File]::WriteAllText($notesFile, ($notes -join "`n"), (New-Object System.Text.UTF8Encoding $false))
if ($DryRun) {
    Write-Host "DRY RUN: release $tag of $slug on $($head.Substring(0, 7)), zip $zip"
    Get-Content $notesFile -Encoding UTF8
    Remove-Item $notesFile
    exit 0
}

$null = gh release view $tag --repo $slug 2>&1
if ($LASTEXITCODE -eq 0) {
    gh release upload $tag $zip --repo $slug --clobber
    if ($LASTEXITCODE -ne 0) { Fail "could not replace the zip on release $tag" }
} else {
    $flags = @("--target", $head, "--title", "Gambit's Eye $tag (Windows)", "--notes-file", $notesFile)
    if ($Version.StartsWith("0.")) { $flags += "--prerelease" } else { $flags += "--latest" }
    gh release create $tag $zip --repo $slug @flags
    if ($LASTEXITCODE -ne 0) { Fail "gh release create $tag failed" }
}
Remove-Item $notesFile -ErrorAction SilentlyContinue
Write-Host "RELEASE: https://github.com/$slug/releases/tag/$tag"
