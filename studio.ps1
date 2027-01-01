[CmdletBinding()]
param(
    [ValidateSet('Check','Initialize','ConfigureProfiles','PrepareAll','NewWorkspace','Open','Test','EditTests','PlayTests','Execute','RenderPreview','RenderReview','RenderFilm','PrepareModels','PrepareCharacters','PrepareVehicles','GenerateLandscape','GenerateVfx','GenerateMaterials','ImportVisuals','Encode','VerifyRenders')][string]$Action = 'Open',
    [string]$UnityEditorPath = $env:UNITY_EDITOR_PATH,
    [string[]]$ReceiptPath,
    [string]$FFmpegPath,
    [string]$LandscapePreset,
    [string]$VfxPreset,
    [string]$MaterialPreset,
    [string]$ReferenceProject,
    [string]$ExecuteMethod,
    [string[]]$UnityArgs,
    [ValidateRange(1,86400)][int]$EditorTimeoutSeconds = 1800,
    [switch]$ForceD3D11,
    [switch]$NoGraphics
)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
if ($Action -in @('Encode','VerifyRenders')) {
    if (-not $ReceiptPath) { throw 'Supply -ReceiptPath (one or more completed shot receipts).' }
    $launcher = Get-Command py.exe -ErrorAction Stop
    $encoder = Join-Path $root 'scripts/encode_video.py'
    $encoderArgs = @($encoder, '--root', (Join-Path $root 'renders'))
    if ($Action -eq 'VerifyRenders') {
        $encoderArgs += '--verify-only'
    } else {
        if (-not $FFmpegPath) { $FFmpegPath = (Get-Command ffmpeg.exe -ErrorAction Stop).Source }
        $FFmpegPath = (Resolve-Path -LiteralPath $FFmpegPath).Path
        $encoderArgs += @('--ffmpeg', $FFmpegPath)
    }
    $encoderArgs += @('--') + $ReceiptPath
    & $launcher.Source @encoderArgs
    if ($LASTEXITCODE -ne 0) { throw "$Action failed. PNG originals remain unchanged." }
    return
}
$version = ((Get-Content (Join-Path $root 'ProjectSettings\ProjectVersion.txt') -First 1) -split ':',2)[1].Trim()
if (-not $UnityEditorPath) {
    $UnityEditorPath = Join-Path $env:ProgramFiles "Unity\Hub\Editor\$version\Editor\Unity.exe"
}
if (-not (Test-Path -LiteralPath $UnityEditorPath -PathType Leaf)) {
    throw "Unity $version not found. Install in Unity Hub or supply -UnityEditorPath."
}
if (-not (Get-Command git -ErrorAction SilentlyContinue)) {
    throw 'Install Git for Windows and ensure git.exe is on PATH (required to manage the project checkout).'
}
$UnityEditorPath = (Resolve-Path -LiteralPath $UnityEditorPath).Path
$editorVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($UnityEditorPath).ProductVersion
if (-not $editorVersion -or $editorVersion -notmatch ('^' + [regex]::Escape($version) + '(?:$|\s|\(|_[0-9a-f]{12}$)')) {
    throw "Unity version mismatch: expected $version, executable reports '$editorVersion'."
}

function Invoke-UpmValidation([switch]$RequireLock) {
    $launcher = Get-Command py.exe -ErrorAction SilentlyContinue
    if (-not $launcher) { throw 'Python launcher py.exe is required for UPM validation.' }
    $validator = Join-Path $root 'scripts/validate_upm.py'
    $validatorArgs = @($validator, '--root', $root)
    if ($RequireLock) { $validatorArgs += '--require-lock' }
    else { $validatorArgs += '--manifest-only' }
    & $launcher.Source @validatorArgs
    if ($LASTEXITCODE -ne 0) { throw 'UPM validation failed. See JSON diagnostics above.' }
}
if ($ForceD3D11 -and $NoGraphics) {
    throw '-ForceD3D11 and -NoGraphics are mutually exclusive.'
}
if ($NoGraphics -and $Action -in @('Open','RenderPreview','RenderReview','RenderFilm')) {
    throw "-NoGraphics is not supported for interactive or rendering action '$Action'."
}
Invoke-UpmValidation
if ($Action -eq 'Check') {
    Write-Host "Unity: $UnityEditorPath; project: $root; required version: $version"
    Write-Host "Unity executable version: $editorVersion"
    Write-Host "PowerShell: $($PSVersionTable.PSVersion)"
    Write-Host "Git: $(& git --version)"
    Write-Host "Python: $(& py.exe --version)"
    $drive = [IO.DriveInfo]::new([IO.Path]::GetPathRoot($root))
    Write-Host ("Project drive free space: {0:N1} GiB" -f ($drive.AvailableFreeSpace / 1GB))
    Write-Host "UPM lockfile present: $(Test-Path -LiteralPath (Join-Path $root 'Packages/packages-lock.json') -PathType Leaf)"

    if (Get-Command ffmpeg.exe -ErrorAction SilentlyContinue) { Write-Host 'FFmpeg: available' }
    else { Write-Host 'FFmpeg: optional for MP4 encoding; install locally when needed.' }
    return
}
$output = Join-Path $root 'outputs'
New-Item -ItemType Directory -Force -Path $output | Out-Null
function Invoke-BoundedEditor([string]$arguments, [string]$log) {
    $started = [DateTime]::UtcNow
    $status = 'FAIL'
    $exitCode = $null
    $proc = $null
    try {
        $proc = Start-Process -FilePath $UnityEditorPath -ArgumentList $arguments -PassThru
        if (-not $proc.WaitForExit($EditorTimeoutSeconds * 1000)) {
            $status = 'TIMEOUT'
            try {
                if (-not $proc.HasExited) { $proc.Kill() }
            } catch {
                if (-not $proc.HasExited) { throw "Unity timeout; termination failed. PID $($proc.Id). See $log" }
            }
            if (-not $proc.WaitForExit(10000)) { throw "Unity timeout; process still active. PID $($proc.Id). See $log" }
            throw "Unity timed out after $EditorTimeoutSeconds seconds. See $log"
        }
        $exitCode = $proc.ExitCode
        if ($exitCode -eq 0) { $status = 'PASS' }
        return $exitCode
    } finally {
        if ($null -ne $proc) { $proc.Dispose() }
        $report = [ordered]@{
            schema = 1
            status = $status
            exit_code = $exitCode
            started_utc = $started.ToString('o')
            duration_seconds = [Math]::Round(([DateTime]::UtcNow - $started).TotalSeconds, 3)
            log = [IO.Path]::GetFileName($log)
        }
        $report | ConvertTo-Json | Set-Content -LiteralPath ([IO.Path]::ChangeExtension($log, '.json')) -Encoding UTF8
    }
}
$graphicsArgs = ''
if ($ForceD3D11) { $graphicsArgs += ' -force-d3d11' }
if ($NoGraphics) { $graphicsArgs += ' -nographics' }
function Format-UnityExtraArgs([string[]]$items) {
    if (-not $items -or $items.Count -eq 0) { return '' }
    $formatted = @()
    foreach ($item in $items) {
        if ([string]::IsNullOrWhiteSpace($item) -or $item -match '[\r\n\0]') {
            throw 'UnityArgs entries must be non-empty single-line strings.'
        }
        $escaped = $item.Replace('"', '\"')
        if ($escaped -match '\s') { $formatted += ('"' + $escaped + '"') }
        else { $formatted += $escaped }
    }
    return ($formatted -join ' ')
}
function Invoke-EditorJob([string]$method, [string]$extra = '') {
    $log = Join-Path $output ($method + '-' + [Guid]::NewGuid().ToString('N') + '.log')
    $arguments = "-batchmode -quit -projectPath `"$root`" -executeMethod $method -logFile `"$log`"$graphicsArgs"
    if ($extra) { $arguments += " $extra" }
    $exitCode = Invoke-BoundedEditor $arguments $log
    if ($exitCode -ne 0) { throw "Unity failed (exit $exitCode). See $log" }
}
function Get-PresetArguments([string]$path, [string]$flag) {
    if (-not $path) { return '' }
    $preset = $path.Replace('\', '/')
    if ($preset -notmatch '^Assets/[A-Za-z0-9_./ -]+[.]asset$' -or ($preset.Split('/') -contains '..') -or
        -not (Test-Path -LiteralPath (Join-Path $root $preset) -PathType Leaf)) {
        throw 'Preset must be an existing project-relative Assets/...asset path.'
    }
    return $flag + ' "' + $preset + '"'
}
function Invoke-Generator([string]$method, [string]$preset, [string]$flag) {
    $extra = Get-PresetArguments $preset $flag
    Invoke-EditorJob 'MatPom.Studio.Editor.StudioBootstrap.Initialize'
    Invoke-EditorJob $method $extra
}
if ($Action -eq 'GenerateLandscape') {
    Invoke-Generator 'MatPom.Landscape.Editor.LandscapeBuilder.GenerateFromCommandLine' $LandscapePreset '-landscapePreset'
    return
}
if ($Action -eq 'GenerateVfx') {
    Invoke-Generator 'MatPom.Vfx.Editor.VfxBuilder.GenerateFromCommandLine' $VfxPreset '-vfxPreset'
    return
}
if ($Action -eq 'GenerateMaterials') {
    Invoke-Generator 'MatPom.Materials.Editor.MaterialBuilder.GenerateFromCommandLine' $MaterialPreset '-materialPreset'
    return
}
if ($Action -eq 'ImportVisuals') {
    if (-not $ReferenceProject) { throw 'Supply -ReferenceProject with a hydrated local Unity project directory.' }
    $source = (Resolve-Path -LiteralPath $ReferenceProject).Path
    if (-not (Test-Path -LiteralPath (Join-Path $source 'Assets') -PathType Container) -or
        [IO.Path]::GetFullPath($source).TrimEnd([IO.Path]::DirectorySeparatorChar).Equals(
        [IO.Path]::GetFullPath($root).TrimEnd([IO.Path]::DirectorySeparatorChar), [StringComparison]::OrdinalIgnoreCase)) {
        throw 'ReferenceProject must be a different local Unity project with an Assets folder.'
    }
    if ($source.Contains('"')) { throw 'Invalid source directory.' }
    Invoke-EditorJob 'MatPom.Studio.Editor.StudioBootstrap.Initialize'
    Invoke-EditorJob 'MatPom.Materials.Editor.ReferencePaletteIntake.ImportFromCommandLine' ('-referenceProject "' + $source + '"')
    Invoke-EditorJob 'MatPom.Studio.Editor.StudioWorkspace.PrepareWorkspace'
    return
}
if ($Action -eq 'PrepareCharacters') {
    Invoke-EditorJob 'MatPom.Characters.Editor.CharacterIntake.PrepareInbox'
    return
}
if ($Action -eq 'PrepareVehicles') {
    Invoke-EditorJob 'MatPom.Studio.Editor.StudioVehicleStudy.Create'
    return
}
if ($Action -eq 'PrepareModels') {
    Invoke-EditorJob 'MatPom.Assets.Editor.ModelIntake.PrepareInbox'
    return
}
if ($Action -eq 'NewWorkspace') {
    Invoke-EditorJob 'MatPom.Studio.Editor.StudioWorkspace.CreateNewWorkspace'
    return
}
# The committed lock is the acceptance reference; do not silently rewrite it.
$acceptanceLockHash = $null
if ($Action -in @('PrepareAll','Test','Open','RenderPreview','RenderReview','RenderFilm')) {
    if ($Action -eq 'Test') {
        Invoke-UpmValidation -RequireLock
        $acceptanceLockHash = (Get-FileHash -LiteralPath (Join-Path $root 'Packages/packages-lock.json') -Algorithm SHA256).Hash
        $receiptId = [Guid]::NewGuid().ToString('N')
        $receiptArgument = "-studioWorkspaceReceipt $receiptId"
        Invoke-EditorJob 'MatPom.Studio.Editor.StudioWorkspace.PrepareWorkspaceForAcceptance' $receiptArgument
        if (-not (Test-Path -LiteralPath (Join-Path $output "workspace-$receiptId.txt") -PathType Leaf)) {
            throw 'Missing workspace acceptance receipt from the first Editor process.'
        }
    } else {
        Invoke-EditorJob 'MatPom.Studio.Editor.StudioWorkspace.PrepareWorkspace'
    }
    Invoke-UpmValidation -RequireLock
    if ($Action -eq 'Test') {
        Invoke-EditorJob 'MatPom.Studio.Editor.StudioWorkspace.VerifyWorkspaceReuse' $receiptArgument
        $Action = 'EditTests'
    } else {
        Invoke-EditorJob 'MatPom.Studio.Editor.StudioWorkspace.VerifyWorkspace'
    }
    if ($Action -eq 'PrepareAll') { return }
}
if ($Action -eq 'EditTests') {
    $result = Join-Path $output ('editmode-' + [Guid]::NewGuid().ToString('N') + '.xml')
    $log = [IO.Path]::ChangeExtension($result, '.log')
    $arguments = "-batchmode -projectPath `"$root`" -runTests -testPlatform EditMode -testResults `"$result`" -logFile `"$log`"$graphicsArgs"
    $exitCode = Invoke-BoundedEditor $arguments $log
    if ($exitCode -ne 0 -or -not (Test-Path -LiteralPath $result -PathType Leaf)) { throw "Unity EditMode tests failed or no result: $log" }
    [xml]$report = Get-Content -LiteralPath $result -Raw
    if ($report.'test-run'.result -ne 'Passed' -or [int]$report.'test-run'.passed -lt 1 -or
        [int]$report.'test-run'.total -ne [int]$report.'test-run'.passed -or
        [int]$report.'test-run'.failed -ne 0 -or [int]$report.'test-run'.skipped -ne 0 -or
        [int]$report.'test-run'.inconclusive -ne 0) { throw "EditMode test report was not passing: $result" }
    $manifest = Get-Content -LiteralPath (Join-Path $root 'Packages/manifest.json') -Raw | ConvertFrom-Json
    $suites = @($report.SelectNodes("//test-suite[@type='Assembly']"))
    $expectedAssemblies = @('UnityStudio.Tests.EditMode')
    foreach ($package in $manifest.testables) {
        if ($package -eq 'com.matpom.imaging') {
            # Imaging's test assembly intentionally does not use the .Editor.Tests suffix.
            $expectedAssemblies += 'MatPom.Imaging.Tests'
            continue
        }
        $suffix = $package.Substring('com.matpom.'.Length)
        $title = (($suffix -split '[.-]' | ForEach-Object { $_.Substring(0,1).ToUpperInvariant() + $_.Substring(1) }) -join '')
        $expectedAssemblies += "MatPom.$title.Editor.Tests"
    }
    foreach ($assembly in $expectedAssemblies) {
        $matching = @($suites | Where-Object {
            ($_.name -eq $assembly -or $_.name -eq "$assembly.dll" -or $_.fullname -eq $assembly) -and
            $_.result -eq 'Passed' -and [int]$_.passed -gt 0
        })
        if ($matching.Count -eq 0) { throw "Missing passing EditMode assembly $assembly. See $result" }
    }
    Invoke-UpmValidation -RequireLock
    if ($acceptanceLockHash -and (Get-FileHash -LiteralPath (Join-Path $root 'Packages/packages-lock.json') -Algorithm SHA256).Hash -ne $acceptanceLockHash) {
        throw 'UPM lockfile changed during workspace acceptance. Review the difference; no files were reset.'
    }
    Write-Host "EditMode tests passed: $result"
    if ($acceptanceLockHash) { Write-Host 'Workspace reuse and lock verification: PASS. GPU/Recorder: NOT_RUN.' }
    return
}
if ($Action -eq 'Execute') {
    if (-not $ExecuteMethod -or $ExecuteMethod -notmatch '^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)+$') {
        throw 'Supply -ExecuteMethod as a qualified C# identifier (Namespace.Type.Method).'
    }
    $extra = Format-UnityExtraArgs $UnityArgs
    Invoke-EditorJob $ExecuteMethod $extra
    return
}
if ($Action -eq 'PlayTests') {
    $result = Join-Path $output ('playmode-' + [Guid]::NewGuid().ToString('N') + '.xml')
    $log = [IO.Path]::ChangeExtension($result, '.log')
    $arguments = "-batchmode -projectPath `"$root`" -runTests -testPlatform PlayMode -testResults `"$result`" -logFile `"$log`"$graphicsArgs"
    $exitCode = Invoke-BoundedEditor $arguments $log
    if ($exitCode -ne 0 -or -not (Test-Path -LiteralPath $result -PathType Leaf)) { throw "Unity PlayMode tests failed or no result: $log" }
    [xml]$report = Get-Content -LiteralPath $result -Raw
    if ($report.'test-run'.result -ne 'Passed' -or [int]$report.'test-run'.passed -lt 1 -or
        [int]$report.'test-run'.total -ne [int]$report.'test-run'.passed -or
        [int]$report.'test-run'.failed -ne 0 -or [int]$report.'test-run'.skipped -ne 0 -or
        [int]$report.'test-run'.inconclusive -ne 0) { throw "PlayMode test report was not passing: $result" }
    $suites = @($report.SelectNodes("//test-suite[@type='Assembly']"))
    $assembly = 'UnityStudio.Tests.PlayMode'
    $matching = @($suites | Where-Object {
        ($_.name -eq $assembly -or $_.name -eq "$assembly.dll" -or $_.fullname -eq $assembly) -and
        $_.result -eq 'Passed' -and [int]$_.passed -gt 0
    })
    if ($matching.Count -eq 0) { throw "Missing passing PlayMode assembly $assembly. See $result" }
    Invoke-UpmValidation -RequireLock
    Write-Host "PlayMode tests passed: $result"
    return
}
if ($Action -eq 'Initialize') {
    Invoke-EditorJob 'MatPom.Studio.Editor.StudioBootstrap.Initialize'
}
if ($Action -eq 'ConfigureProfiles') {
    Invoke-EditorJob 'MatPom.Studio.Editor.StudioBootstrap.ApplyRecommendedProfiles'
    Invoke-UpmValidation -RequireLock
    return
}
if ($Action -in @('RenderPreview','RenderReview','RenderFilm')) {
    $method = 'MatPom.Studio.Editor.StudioWorkspace.' + $Action
    Start-Process -FilePath $UnityEditorPath -ArgumentList "-projectPath `"$root`" -executeMethod $method$graphicsArgs"
    return
}
if ($Action -eq 'Open') {
    Start-Process -FilePath $UnityEditorPath -ArgumentList "-projectPath `"$root`" -executeMethod MatPom.Studio.Editor.StudioWorkspace.OpenWorkspace$graphicsArgs"
}
