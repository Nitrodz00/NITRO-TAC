param(
    [Parameter(Mandatory = $true)][string]$NewPayload,
    [Parameter(Mandatory = $true)][string]$Version,
    [string]$OldPayload,
    [string]$BaseVersion,
    [string]$OutputZip,
    [string[]]$BasePayloads
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Get-Sha256([string]$path) {
    $sha = [System.Security.Cryptography.SHA256]::Create()
    try {
        $stream = [System.IO.File]::OpenRead($path)
        try {
            return ([System.BitConverter]::ToString($sha.ComputeHash($stream))).Replace('-', '').ToLowerInvariant()
        } finally { $stream.Dispose() }
    } finally { $sha.Dispose() }
}

function Get-PayloadManifest([string]$root) {
    $rootFull = [System.IO.Path]::GetFullPath($root).TrimEnd('\', '/')
    if (-not (Test-Path -LiteralPath $rootFull)) { throw "Payload folder not found: $rootFull" }
    $map = @{}
    Get-ChildItem -LiteralPath $rootFull -Recurse -File | ForEach-Object {
        if ($_.Extension -ieq '.pdb') { return }
        $rel = $_.FullName.Substring($rootFull.Length + 1).Replace('\', '/')
        if ($rel -match '(^|/)(\.nitrotac-update\.json|patch-manifest\.json)$') { return }
        $hash = Get-Sha256 $_.FullName
        $map[$rel] = [PSCustomObject]@{
            Path = $rel
            Sha256 = $hash
            Size = $_.Length
            FullName = $_.FullName
        }
    }
    return $map
}

function New-PatchForBase([string]$newRoot, [string]$oldRoot, [string]$baseVer, [string]$targetVer, [string]$outZip) {
    if ($baseVer -notmatch '^\d+\.\d+\.\d+$') { throw "Invalid base version '$baseVer'." }
    if ($targetVer -notmatch '^\d+\.\d+\.\d+$') { throw "Invalid target version '$targetVer'." }
    if ($baseVer -eq $targetVer) { throw "Base version and target version must differ ($targetVer)." }

    $old = Get-PayloadManifest $oldRoot
    $new = Get-PayloadManifest $newRoot

    $changed = @()
    foreach ($key in ($new.Keys | Sort-Object)) {
        if (-not $old.ContainsKey($key) -or $old[$key].Sha256 -ne $new[$key].Sha256 -or $old[$key].Size -ne $new[$key].Size) {
            $changed += $new[$key]
        }
    }
    $removed = @()
    foreach ($key in ($old.Keys | Sort-Object)) {
        if (-not $new.ContainsKey($key)) { $removed += $key }
    }
    if ($changed.Count -eq 0 -and $removed.Count -eq 0) {
        throw "No payload changes between $baseVer and $targetVer."
    }

    $temp = Join-Path ([System.IO.Path]::GetTempPath()) ("nitro_patch_" + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $temp -Force | Out-Null
    try {
        foreach ($file in $changed) {
            $dst = Join-Path $temp ($file.Path.Replace('/', '\'))
            $dir = Split-Path -Parent $dst
            if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
            Copy-Item -LiteralPath $file.FullName -Destination $dst -Force
        }

        $manifest = [ordered]@{
            format = 1
            version = $targetVer
            baseVersion = $baseVer
            files = @($changed | ForEach-Object { [ordered]@{ path = $_.Path; sha256 = $_.Sha256; size = $_.Size } })
            removed = @($removed)
        }
        $manifestPath = Join-Path $temp 'patch-manifest.json'
        $json = $manifest | ConvertTo-Json -Depth 6
        [System.IO.File]::WriteAllText($manifestPath, $json, (New-Object System.Text.UTF8Encoding($false)))

        $outFull = [System.IO.Path]::GetFullPath($outZip)
        $outDir = Split-Path -Parent $outFull
        if (-not (Test-Path -LiteralPath $outDir)) { New-Item -ItemType Directory -Path $outDir -Force | Out-Null }
        if (Test-Path -LiteralPath $outFull) { Remove-Item -LiteralPath $outFull -Force }
        [System.IO.Compression.ZipFile]::CreateFromDirectory($temp, $outFull, [System.IO.Compression.CompressionLevel]::Optimal, $false)
        $zipped = Get-Item -LiteralPath $outFull
        Write-Host ("Patch: {0} ({1:N0} bytes, {2} changed files, {3} removed)" -f $outFull, $zipped.Length, $changed.Count, $removed.Count)
    } finally {
        Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue
    }
}

$newFull = [System.IO.Path]::GetFullPath($NewPayload)
$jobs = @()
if ($BasePayloads -and $BasePayloads.Count -gt 0) {
    foreach ($spec in $BasePayloads) {
        $parts = ([string]$spec).Split('|')
        if ($parts.Length -ne 3 -or [string]::IsNullOrWhiteSpace($parts[0]) -or [string]::IsNullOrWhiteSpace($parts[1]) -or [string]::IsNullOrWhiteSpace($parts[2])) {
            throw "Invalid -BasePayloads entry '$spec'. Expected 'baseVersion|oldPayloadPath|outputZipPath'."
        }
        $jobs += [PSCustomObject]@{ BaseVersion = $parts[0].Trim(); OldPayload = $parts[1].Trim(); OutputZip = $parts[2].Trim() }
    }
} else {
    if ([string]::IsNullOrWhiteSpace($OldPayload) -or [string]::IsNullOrWhiteSpace($BaseVersion) -or [string]::IsNullOrWhiteSpace($OutputZip)) {
        throw "Provide -OldPayload, -BaseVersion and -OutputZip, or use -BasePayloads 'baseVersion|oldPayloadPath|outputZipPath' for multiple supported bases."
    }
    $jobs += [PSCustomObject]@{ BaseVersion = $BaseVersion.Trim(); OldPayload = $OldPayload.Trim(); OutputZip = $OutputZip.Trim() }
}

foreach ($job in $jobs) {
    New-PatchForBase -newRoot $newFull -oldRoot $job.OldPayload -baseVer $job.BaseVersion -targetVer $Version.Trim() -outZip $job.OutputZip
}
