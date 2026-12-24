param(
    [Parameter(Mandatory = $true)][string]$OldPayload,
    [Parameter(Mandatory = $true)][string]$NewPayload,
    [Parameter(Mandatory = $true)][string]$BaseVersion,
    [Parameter(Mandatory = $true)][string]$Version,
    [Parameter(Mandatory = $true)][string]$OutputZip
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem

function Get-PayloadManifest([string]$root) {
    $rootFull = [System.IO.Path]::GetFullPath($root).TrimEnd('\', '/')
    if (-not (Test-Path -LiteralPath $rootFull)) { throw "Payload folder not found: $rootFull" }
    $map = @{}
    Get-ChildItem -LiteralPath $rootFull -Recurse -File | ForEach-Object {
        if ($_.Extension -ieq '.pdb') { return }
        $rel = $_.FullName.Substring($rootFull.Length + 1).Replace('\', '/')
        $hash = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        $map[$rel] = [PSCustomObject]@{
            Path = $rel
            Sha256 = $hash
            Size = $_.Length
            FullName = $_.FullName
        }
    }
    return $map
}

$old = Get-PayloadManifest $OldPayload
$new = Get-PayloadManifest $NewPayload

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
    throw "No payload changes between $BaseVersion and $Version."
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
        version = $Version
        baseVersion = $BaseVersion
        files = @($changed | ForEach-Object { [ordered]@{ path = $_.Path; sha256 = $_.Sha256; size = $_.Size } })
        removed = @($removed)
    }
    $manifestPath = Join-Path $temp 'patch-manifest.json'
    $json = $manifest | ConvertTo-Json -Depth 6
    [System.IO.File]::WriteAllText($manifestPath, $json, (New-Object System.Text.UTF8Encoding($false)))

    $outFull = [System.IO.Path]::GetFullPath($OutputZip)
    $outDir = Split-Path -Parent $outFull
    if (-not (Test-Path -LiteralPath $outDir)) { New-Item -ItemType Directory -Path $outDir -Force | Out-Null }
    if (Test-Path -LiteralPath $outFull) { Remove-Item -LiteralPath $outFull -Force }
    [System.IO.Compression.ZipFile]::CreateFromDirectory($temp, $outFull, [System.IO.Compression.CompressionLevel]::Optimal, $false)
    $zipped = Get-Item -LiteralPath $outFull
    Write-Host ("Patch: {0} ({1:N0} bytes, {2} changed files, {3} removed)" -f $outFull, $zipped.Length, $changed.Count, $removed.Count)
} finally {
    Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue
}
