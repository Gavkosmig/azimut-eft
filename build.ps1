$ErrorActionPreference='Stop'
Push-Location $PSScriptRoot
try {
    $compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    if (!(Test-Path -LiteralPath $compiler)) {
        $compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
    }
    $resources=Get-ChildItem -File maps,navigator\floors | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
    $resources+='/resource:navigator\FloorCredits.txt,FloorCredits.txt'
    $resources+='/resource:navigator\quests.txt,quests.txt'
    $sources=Get-ChildItem -Path navigator -Filter '*.cs' -File | ForEach-Object { $_.FullName }
    & $compiler /nologo /target:winexe /optimize+ /codepage:65001 /out:Azimut.exe /win32icon:navigator\Navigator.ico /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Runtime.Serialization.dll /r:System.IO.Compression.dll @resources MapData.cs MapView.cs ScreenshotFeed.cs @sources
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
} finally {
    Pop-Location
}
