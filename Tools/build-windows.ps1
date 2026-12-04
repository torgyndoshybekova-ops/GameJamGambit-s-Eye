# Release build of Gambit's Eye for Windows with the next version number, packed as one zip.
#
#   powershell -ExecutionPolicy Bypass -File Tools\build-windows.ps1                  # next patch: 0.9.0 -> 0.9.1
#   powershell -ExecutionPolicy Bypass -File Tools\build-windows.ps1 -Version 1.0.0   # explicit number
#   ... -IfChanged    skip when nothing in Unity\ or Core\ but the version changed since the last build
#   ... -Smoke        start the built game headless for 25 s and fail on exceptions
#
# Needs Unity 6000.3.28f1 with Windows Build Support (Mono) and Unity Hub (it hands out the license).
# Close the Unity editor on this project first: batch mode cannot open a project that is already open.
# Output: Builds\GambitsEye-vX.Y.Z-Windows.zip (exe, _Data, MonoBleedingEdge, UnityPlayer.dll in one folder).
param(
    [string]$Version = "next",
    [string]$Unity = "C:\Program Files\Unity 6000.3.28f1\Editor\Unity.exe",
    [switch]$IfChanged,
    [switch]$Smoke
)
$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repo "Unity"
$builds = Join-Path $repo "Builds"
$marker = Join-Path $builds "last-build.txt"
$settings = "Unity/ProjectSettings/ProjectSettings.asset"
New-Item -ItemType Directory -Force $builds | Out-Null

function Fail([string]$why) { Write-Host "FAILED: $why"; exit 1 }

if (-not (Test-Path $Unity)) { Fail "Unity editor not found at $Unity" }
if ((Test-Path (Join-Path $project "Temp\UnityLockfile")) -and (Get-Process Unity -ErrorAction SilentlyContinue)) {
    Fail "the project is open in the Unity editor; close it and run again"
}

$head = (git -C $repo rev-parse HEAD).Trim()
if ($IfChanged -and (Test-Path $marker)) {
    $lastVersion, $last = (Get-Content $marker -Raw).Trim() -split '\s+'
    # Only the game counts: Unity project and Core package, not docs, tools or the version line itself
    git -C $repo diff --quiet $last $head -- Unity Core ":(exclude)$settings"
    if ($LASTEXITCODE -eq 0) { Write-Host "NOTHING NEW since v$lastVersion ($($last.Substring(0, 7)))"; exit 0 }
}

# Next number comes from the committed version, so a failed build never skips one
if ($Version -eq "next") {
    $committed = (git -C $repo show "HEAD:$settings") | Select-String '^\s*bundleVersion:\s*(\d+)\.(\d+)\.(\d+)'
    if (-not $committed) { Fail "no X.Y.Z bundleVersion in $settings" }
    $g = $committed.Matches[0].Groups
    $Version = "$($g[1].Value).$($g[2].Value).$([int]$g[3].Value + 1)"
}
if ($Version -notmatch '^\d+\.\d+\.\d+$') { Fail "version '$Version' is not X.Y.Z" }

# Unity Hub runs the licensing client; without it batch mode stops with "No valid Unity Editor license"
if (-not (Get-Process Unity.Licensing.Client -ErrorAction SilentlyContinue)) {
    $hub = "C:\Program Files\Unity Hub\Unity Hub.exe"
    if (Test-Path $hub) { Start-Process $hub }
    else { Start-Process explorer.exe "shell:AppsFolder\UnityTechnologies.UnityHub_2vrhnee42bhxm!UnityHub" }
    for ($i = 0; $i -lt 45 -and -not (Get-Process Unity.Licensing.Client -ErrorAction SilentlyContinue); $i++) { Start-Sleep 2 }
    if (-not (Get-Process Unity.Licensing.Client -ErrorAction SilentlyContinue)) { Fail "Unity Hub did not start its licensing client" }
    Start-Sleep 5
}

$log = Join-Path $builds "build-v$Version.log"
Write-Host "Building v$Version from $($head.Substring(0, 7)) ..."
& $Unity -batchmode -quit -projectPath $project -buildTarget Win64 -executeMethod BuildWindows.Build -gameVersion $Version -logFile $log | Out-Null
$zip = Join-Path $builds "GambitsEye-v$Version-Windows.zip"
if ($LASTEXITCODE -ne 0 -or -not (Test-Path $zip)) {
    Get-Content $log -ErrorAction SilentlyContinue | Select-String 'error CS|Exception|Build Finished|license' | Select-Object -Last 10 | ForEach-Object { $_.Line }
    Fail "Unity exited with $LASTEXITCODE; full log: $log"
}

if ($Smoke) {
    $dir = Join-Path $builds "smoke"
    if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }
    Expand-Archive $zip -DestinationPath $dir
    $exe = Get-ChildItem $dir -Recurse -Filter GambitsEye.exe | Select-Object -First 1
    $playerLog = Join-Path $builds "smoke-v$Version.log"
    $p = Start-Process $exe.FullName -ArgumentList "-batchmode -nographics -logFile `"$playerLog`"" -PassThru
    Start-Sleep 25
    $alive = -not $p.HasExited
    if ($alive) { Stop-Process -Id $p.Id -Force }
    Start-Sleep 1
    Remove-Item $dir -Recurse -Force -ErrorAction SilentlyContinue
    $exceptions = @(Select-String -Path $playerLog -Pattern 'Exception' -ErrorAction SilentlyContinue)
    if (-not $alive) { Fail "the game quit within 25 s; log: $playerLog" }
    if ($exceptions.Count -gt 0) { $exceptions | Select-Object -First 5 | ForEach-Object { $_.Line }; Fail "$($exceptions.Count) exception(s) in $playerLog" }
    Write-Host "Smoke test passed (25 s, no exceptions)"
}

"$Version $head" | Set-Content $marker
Write-Host ("VERSION: {0}" -f $Version)
Write-Host ("ZIP: {0} ({1:N1} MB)" -f $zip, ((Get-Item $zip).Length / 1MB))
