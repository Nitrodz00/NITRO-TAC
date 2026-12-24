param(
    [string]$RepoRoot = (Split-Path -Parent $PSScriptRoot),
    [switch]$SkipInstaller,
    [switch]$SkipSmoke
)

$ErrorActionPreference = 'Stop'
$root = [System.IO.Path]::GetFullPath($RepoRoot)
Set-Location -LiteralPath $root

$failures = 0
function Pass([string]$message) { Write-Host "[QA PASS] $message" -ForegroundColor Green }
function Fail([string]$message) {
    $script:failures++
    Write-Host "[QA FAIL] $message" -ForegroundColor Red
    throw "QA release gate failed: $message"
}

function Get-Sha256([string]$path) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $stream = [System.IO.File]::OpenRead($path)
        try {
            return ([System.BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '').ToLowerInvariant()
        } finally { $stream.Dispose() }
    } finally { $sha.Dispose() }
}

function Normalize-VersionValue([string]$text) {
    if ([string]::IsNullOrWhiteSpace($text)) { return '' }
    $m = [regex]::Match($text, '\d+(\.\d+){0,3}')
    if (-not $m.Success) { return '' }
    $parts = $m.Value.Split('.')
    $nums = @(0, 0, 0, 0)
    for ($i = 0; $i -lt [Math]::Min(4, $parts.Length); $i++) { $nums[$i] = [int]$parts[$i] }
    return ($nums -join '.')
}

function Find-Iscc {
    $candidates = @(
        "${env:ProgramFiles}\Inno Setup 7\ISCC.exe",
        "${env:ProgramFiles}\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 7\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe"
    )
    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path -LiteralPath $candidate)) { return $candidate }
    }
    $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    return $null
}

try {
    Write-Host '=== NITRO TAC QA Release Gate ==='

    $version = (& (Join-Path $PSScriptRoot 'get-version.ps1')).Trim()
    & (Join-Path $PSScriptRoot 'verify-version.ps1') -RepoRoot $root | Out-Host
    Pass "single version source and cross-file consistency ($version)"

    $buildLog = Join-Path $env:TEMP "nitro-qa-build-$PID.log"
    $buildOutput = & dotnet build NITRO_TAC.slnx -c Release --nologo 2>&1 | ForEach-Object { "$_" } | Tee-Object -FilePath $buildLog
    if ($LASTEXITCODE -ne 0) { Fail "Release build failed. See $buildLog" }
    $warnings = @($buildOutput | Where-Object { $_ -match 'warning\s+[A-Z]+\d+' -and $_ -notmatch 'Warning\(s\)' })
    if ($warnings.Count -gt 0) {
        $warnings | ForEach-Object { Write-Host $_ -ForegroundColor Yellow }
        Fail "Release build produced $($warnings.Count) warning(s)"
    }
    Pass 'Release build succeeded with 0 errors and 0 warnings'

    $testOutput = & dotnet run --project tests/NitroTac.Tests/NitroTac.Tests.csproj -c Release --no-build 2>&1 | ForEach-Object { "$_" } | Tee-Object -Variable testLines
    if ($LASTEXITCODE -ne 0) {
        $testLines | Where-Object { $_ -match '^\[FAIL\]|^Total:|Exception|Unhandled' } | ForEach-Object { Write-Host $_ -ForegroundColor Yellow }
        $testLines | Select-Object -Last 30 | ForEach-Object { Write-Host $_ }
        Fail 'Automated tests exited with a non-zero code'
    }
    $totalLine = @($testLines | Where-Object { $_ -match '^Total:\s+(\d+)\s+passed,\s+(\d+)\s+failed\.' }) | Select-Object -Last 1
    if (-not $totalLine -or $totalLine -notmatch '^Total:\s+(\d+)\s+passed,\s+(\d+)\s+failed\.') {
        $testLines | Select-Object -Last 30 | ForEach-Object { Write-Host $_ }
        Fail 'Could not read the test summary line'
    }
    $passedCount = [int]$Matches[1]
    $failedCount = [int]$Matches[2]
    if ($failedCount -ne 0 -or $passedCount -le 0) { Fail "Tests failed: $passedCount passed, $failedCount failed" }
    Pass "automated tests passed ($passedCount passed, 0 failed)"

    $payload = Join-Path $root 'staging\installer\NitroTac'
    if (Test-Path -LiteralPath $payload) { Remove-Item -LiteralPath $payload -Recurse -Force }
    $publishOutput = & dotnet publish src/NitroTac.App/NitroTac.App.csproj -c Release -r win-x64 --self-contained true -o $payload --nologo 2>&1 | ForEach-Object { "$_" }
    if ($LASTEXITCODE -ne 0) {
        $publishOutput | ForEach-Object { Write-Host $_ }
        Fail 'dotnet publish failed'
    }
    $required = @(
        'NitroTac.exe',
        'NitroTac.dll',
        'Assets\app-icon.ico',
        'Assets\Keymaps\com.tencent.ig.keymap.xml',
        'Assets\Audio\pubg-theme.mp3'
    )
    foreach ($rel in $required) {
        if (-not (Test-Path -LiteralPath (Join-Path $payload $rel))) { Fail "Published payload is missing $rel" }
    }
    $badFiles = @(Get-ChildItem -LiteralPath $payload -Recurse -File | Where-Object {
        $_.Extension -ieq '.pdb' -or $_.Extension -ieq '.tmp' -or $_.Extension -ieq '.part' -or $_.Extension -ieq '.log' -or
        $_.Extension -ieq '.cs' -or $_.Name -ieq 'patch-manifest.json' -or $_.Name -ieq '.nitrotac-update.json' -or
        $_.Name -match 'NitroTac\.Tests'
    })
    if ($badFiles.Count -gt 0) {
        Fail ("Published payload contains unwanted files: " + (($badFiles | ForEach-Object { $_.FullName.Substring($payload.Length + 1) }) -join ', '))
    }
    $exeVersion = Normalize-VersionValue ([string](Get-Item -LiteralPath (Join-Path $payload 'NitroTac.exe')).VersionInfo.FileVersion)
    if ($exeVersion -ne (Normalize-VersionValue $version)) {
        Fail "Published NitroTac.exe file version '$exeVersion' does not match $version"
    }
    Pass "self-contained win-x64 payload published, clean and at version $exeVersion"

    if (-not $SkipInstaller) {
        $iscc = Find-Iscc
        if (-not $iscc) {
            Write-Host 'Inno Setup not found; downloading pinned official 7.1.1 compiler...'
            $setup = Join-Path $env:TEMP 'innosetup-7.1.1-x64.exe'
            if (-not (Test-Path -LiteralPath $setup)) {
                Invoke-WebRequest -Uri 'https://github.com/jrsoftware/issrc/releases/download/is-7_1_1/innosetup-7.1.1-x64.exe' -OutFile $setup
            }
            $proc = Start-Process -FilePath $setup -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/SP-' -Wait -PassThru
            if ($proc.ExitCode -ne 0) { Fail "Inno Setup installer failed with exit code $($proc.ExitCode)" }
            $iscc = Find-Iscc
        }
        if (-not $iscc) { Fail 'Inno Setup compiler (ISCC.exe) was not found' }

        $version4 = "$version.0"
        $isccLog = Join-Path $env:TEMP "nitro-qa-iscc-$PID.log"
        & $iscc "/DMyAppVersion=$version" "/DMyAppShortVersion=$version" "/DMyAppVersion4=$version4" 'installer\NITRO_TAC.iss' *> $isccLog
        if ($LASTEXITCODE -ne 0) {
            Get-Content -LiteralPath $isccLog -ErrorAction SilentlyContinue | ForEach-Object { Write-Host $_ }
            Fail "installer compilation failed. See $isccLog"
        }
        $installerName = "NITRO_TAC_${version}_Setup.exe"
        $installerPath = Join-Path $root "dist\$installerName"
        if (-not (Test-Path -LiteralPath $installerPath)) { Fail "Installer $installerName was not created in dist\" }
        $installerInfo = Get-Item -LiteralPath $installerPath
        if ($installerInfo.Length -lt 1048576) { Fail "Installer $installerName is unexpectedly small ($($installerInfo.Length) bytes)" }
        $installerHash = Get-Sha256 $installerPath
        if ($installerHash -notmatch '^[0-9a-f]{64}$') { Fail 'Installer SHA-256 is invalid' }

        $sums = @("$installerHash  $installerName")
        $existingPatches = @(Get-ChildItem -LiteralPath (Join-Path $root 'dist') -Filter "NITRO_TAC_*_to_${version}_patch.zip" -ErrorAction SilentlyContinue | Sort-Object Name)
        foreach ($patch in $existingPatches) {
            $patchHash = Get-Sha256 $patch.FullName
            $sums += "$patchHash  $($patch.Name)"
        }
        $sumsPath = Join-Path $root 'dist\SHA256SUMS.txt'
        $sums | Set-Content -LiteralPath $sumsPath -Encoding ascii
        $parsedHash = ''
        foreach ($line in (Get-Content -LiteralPath $sumsPath)) {
            if ($line -match '^([0-9a-fA-F]{64})\s+\*?(.+)$') {
                $file = (($Matches[2]).Trim())
                $target = Join-Path $root "dist\$file"
                if (-not (Test-Path -LiteralPath $target)) { Fail "SHA256SUMS references missing file $file" }
                $actual = Get-Sha256 $target
                if ($actual -ne $Matches[1].ToLowerInvariant()) { Fail "SHA-256 mismatch in SHA256SUMS.txt for $file" }
                if ($file -eq $installerName) { $parsedHash = $actual }
            }
        }
        if ($parsedHash -ne $installerHash) { Fail 'Installer checksum was not written correctly to SHA256SUMS.txt' }
        Pass "installer built: $installerName ($($installerInfo.Length) bytes, SHA256 $installerHash)"
    } else {
        Write-Host '[QA SKIP] installer compilation skipped by request' -ForegroundColor Yellow
    }

    if (-not $SkipSmoke) {
        $smokeExe = Join-Path $payload 'NitroTac.exe'
        $errorLog = Join-Path $env:APPDATA 'NITRO_TAC\error.log'
        $errorLengthBefore = if (Test-Path -LiteralPath $errorLog) { (Get-Item -LiteralPath $errorLog).Length } else { 0 }
        $psi = New-Object System.Diagnostics.ProcessStartInfo
        $psi.FileName = $smokeExe
        $psi.Arguments = '--smoke-test'
        $psi.WorkingDirectory = $payload
        $psi.UseShellExecute = $false
        $psi.CreateNoWindow = $true
        if ($psi.PSObject.Properties['EnvironmentVariables']) {
            $psi.EnvironmentVariables['__COMPAT_LAYER'] = 'RunAsInvoker'
        }
        $proc = [System.Diagnostics.Process]::Start($psi)
        if (-not $proc) { Fail 'Could not start NitroTac.exe for smoke test' }
        $exited = $proc.WaitForExit(30000)
        if (-not $exited) {
            try { $proc.Kill() } catch { }
            Fail 'NitroTac.exe smoke test timed out after 30 seconds'
        }
        $exitCode = $proc.ExitCode
        $errorLengthAfter = if (Test-Path -LiteralPath $errorLog) { (Get-Item -LiteralPath $errorLog).Length } else { 0 }
        if ($exitCode -ne 0) { Fail "NitroTac.exe smoke test exited with code $exitCode" }
        if ($errorLengthAfter -gt $errorLengthBefore) { Fail 'NitroTac.exe wrote new errors to %APPDATA%\NITRO_TAC\error.log during smoke test' }
        Pass 'application smoke test launched, stayed alive, and closed cleanly (exit code 0)'
    } else {
        Write-Host '[QA SKIP] application smoke test skipped by request' -ForegroundColor Yellow
    }

    if (Test-Path -LiteralPath $buildLog) { Remove-Item -LiteralPath $buildLog -Force -ErrorAction SilentlyContinue }
    Write-Host ''
    Write-Host "[QA RESULT] PASS - NITRO TAC $version" -ForegroundColor Green
    exit 0
}
catch {
    Write-Host ''
    Write-Host "[QA RESULT] FAIL - $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
