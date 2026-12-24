param(
    [string]$RepoRoot = (Split-Path -Parent $PSScriptRoot),
    [string]$ExpectedVersion = ''
)

$ErrorActionPreference = 'Stop'
$root = [System.IO.Path]::GetFullPath($RepoRoot)
$version = (& (Join-Path $PSScriptRoot 'get-version.ps1') -PropsPath (Join-Path $root 'Directory.Build.props')).Trim()
$expected = $ExpectedVersion.Trim().TrimStart('v', 'V')
if ($expected -and $expected -ne $version) {
    throw "Version mismatch: expected $expected but Directory.Build.props has $version."
}

function Read-ProjectVersion([string]$relativePath) {
    $path = Join-Path $root $relativePath
    if (-not (Test-Path -LiteralPath $path)) { throw "Missing project file: $relativePath" }
    [xml]$xml = Get-Content -LiteralPath $path -Raw
    $values = @($xml.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ })
    return @($values | ForEach-Object { ([string]$_).Trim() })
}

foreach ($project in @('src/NitroTac.App/NitroTac.App.csproj', 'src/NitroTac.Core/NitroTac.Core.csproj', 'tests/NitroTac.Tests/NitroTac.Tests.csproj')) {
    $versions = Read-ProjectVersion $project
    if ($versions.Count -gt 0 -and ($versions | Where-Object { $_ -ne $version })) {
        throw "Version mismatch in ${project}: $($versions -join ', ') (expected $version from Directory.Build.props)."
    }
}

$installerPath = Join-Path $root 'installer/NITRO_TAC.iss'
$installer = Get-Content -LiteralPath $installerPath -Raw
if ($installer -match '#define\s+MyApp(?:Short)?Version(?:4)?\s+"') {
    throw 'installer/NITRO_TAC.iss hardcodes a version. Keep Directory.Build.props as the single version source.'
}
if ($installer -notmatch '#ifndef\s+MyAppVersion') {
    throw 'installer/NITRO_TAC.iss must require MyAppVersion from Directory.Build.props defines.'
}

$workflowPath = Join-Path $root '.github/workflows/release.yml'
$workflow = Get-Content -LiteralPath $workflowPath -Raw
if ($workflow -notmatch 'Directory\.Build\.props' -or $workflow -notmatch 'scripts/get-version\.ps1') {
    throw '.github/workflows/release.yml must read the version from Directory.Build.props via scripts/get-version.ps1.'
}

$readmePath = Join-Path $root 'README.md'
$readme = Get-Content -LiteralPath $readmePath -Raw
if ($readme -notmatch [regex]::Escape("<h1 align=`"center`">NITRO TAC $version</h1>")) {
    throw "README.md heading must match NITRO TAC $version."
}
if ($readme -notmatch [regex]::Escape("releases/download/v$version/NITRO_TAC_${version}_Setup.exe")) {
    throw "README.md download link must point to v$version/NITRO_TAC_${version}_Setup.exe."
}
if ($readme -notmatch [regex]::Escape("badge/version-$version-")) {
    throw "README.md version badge must match $version."
}

$notesPath = Join-Path $root "docs/release-notes/v$version.md"
if (-not (Test-Path -LiteralPath $notesPath)) {
    throw "Missing release notes for ${version}: docs/release-notes/v$version.md"
}

Write-Output "Version OK: $version"
