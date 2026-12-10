param(
    [string]$DotNetPath = 'dotnet'
)

$ErrorActionPreference = 'Stop'
$projectPath = Join-Path $PSScriptRoot 'BackgroundClickerWpf\BackgroundClickerWpf.csproj'
$outputPath = Join-Path $PSScriptRoot 'BackgroundClickerWpf\bin\Release\net472'
$releasePath = Join-Path $PSScriptRoot 'artifacts\v1.0.0'

& $DotNetPath build $projectPath --configuration Release --nologo
if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }

New-Item -ItemType Directory -Path $releasePath -Force | Out-Null
$packageFiles = @('BackgroundClickerWpf.exe', 'BackgroundClickerWpf.exe.config')
foreach ($name in $packageFiles) {
    Copy-Item -LiteralPath (Join-Path $outputPath $name) -Destination (Join-Path $releasePath $name) -Force
}

$zipPath = Join-Path $releasePath 'BackgroundClickerWpf-v1.0.0-win.zip'
$packagePaths = @($packageFiles | ForEach-Object { Join-Path $releasePath $_ })
Compress-Archive -LiteralPath $packagePaths -DestinationPath $zipPath -Force
$hashPaths = $packagePaths + @($zipPath)
$checksums = foreach ($path in $hashPaths) {
    $hash = Get-FileHash -LiteralPath $path -Algorithm SHA256
    '{0}  {1}' -f $hash.Hash.ToLowerInvariant(), [IO.Path]::GetFileName($path)
}
$checksums | Set-Content -LiteralPath (Join-Path $releasePath 'SHA256SUMS.txt') -Encoding ascii
Write-Output "Release files: $releasePath"

