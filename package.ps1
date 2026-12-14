param([string]$Iscc = "ISCC.exe")
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    & .\build.ps1
    $v = [version](Get-Item .\Azimut.exe).VersionInfo.FileVersion
    $version = $v.ToString(3)
    New-Item -ItemType Directory -Force -Path obj,dist | Out-Null
    $portable = Join-Path (Resolve-Path .\obj).Path ('portable-' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $portable | Out-Null
    try {
        foreach ($file in 'Azimut.exe','README.md','maps/LICENSE.md','maps/CREDITS.txt','navigator/FloorCredits.txt','docs/azimut-route-b79b4188.png','docs/azimut-search-16673287.png') {
            $destination=Join-Path $portable $file
            New-Item -ItemType Directory -Force -Path (Split-Path $destination) | Out-Null
            Copy-Item -LiteralPath $file -Destination $destination
        }
        Set-Content -LiteralPath "$portable/portable.flag" -Value 'Store settings in Data beside Azimut.exe.' -Encoding ASCII
        Compress-Archive -Path "$portable/*" -DestinationPath .\dist\Azimut-Portable.zip -Force
    } finally {
        if ((Split-Path -Parent $portable) -eq (Resolve-Path .\obj).Path -and (Split-Path -Leaf $portable) -match '^portable-[0-9a-f]{32}$') {
            Remove-Item -LiteralPath $portable -Recurse -Force
        }
    }
    Set-Content -LiteralPath .\obj\installed.flag -Value 'Installed by Azimut Setup.' -Encoding ASCII
    & $Iscc '/Qp' "/DAppVersion=$version" .\packaging\Azimut.iss
    if ($LASTEXITCODE -ne 0) { throw 'Inno Setup compilation failed.' }
    $artifacts = Get-Item .\dist\Azimut-Setup.exe, .\dist\Azimut-Portable.zip
    $artifacts | ForEach-Object {
        (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + $_.Name
    } | Set-Content -LiteralPath .\dist\SHA256SUMS.txt -Encoding ASCII
    Get-Content .\dist\SHA256SUMS.txt
} finally {
    Pop-Location
}
