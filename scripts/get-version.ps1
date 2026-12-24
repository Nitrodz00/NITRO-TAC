param(
    [string]$PropsPath = (Join-Path $PSScriptRoot '..\Directory.Build.props')
)

$ErrorActionPreference = 'Stop'
$resolved = [System.IO.Path]::GetFullPath($PropsPath)
if (-not (Test-Path -LiteralPath $resolved)) {
    throw "Version source not found: $resolved"
}
[xml]$xml = Get-Content -LiteralPath $resolved -Raw
$versions = @($xml.Project.PropertyGroup | ForEach-Object { $_.Version } | Where-Object { $_ })
if ($versions.Count -ne 1) {
    throw "Directory.Build.props must define exactly one <Version> value (found $($versions.Count))."
}
$version = ([string]$versions[0]).Trim()
if ($version -notmatch '^\d+\.\d+\.\d+$') {
    throw "Unsupported version format '$version' in Directory.Build.props (expected MAJOR.MINOR.PATCH)."
}
Write-Output $version
