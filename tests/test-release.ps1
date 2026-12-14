$ErrorActionPreference='Stop'
$ProgressPreference='SilentlyContinue'
Push-Location (Split-Path $PSScriptRoot)
try {
    $qa=Join-Path $env:TEMP ('qa-'+[guid]::NewGuid().ToString('N'))
    $zip=(Resolve-Path .\dist\Azimut-Portable.zip).Path
    Expand-Archive -LiteralPath $zip -DestinationPath $qa
    if(!(Test-Path -LiteralPath "$qa\portable.flag") -or (Test-Path -LiteralPath "$qa\Data") -or (Get-FileHash "$qa\Azimut.exe").Hash -ne (Get-FileHash .\Azimut.exe).Hash){throw 'ZIP mismatch'}
    $resources=Get-ChildItem -File maps,navigator\floors | ForEach-Object { "/resource:$($_.FullName),$($_.Name)" }
    $resources+='/resource:navigator\FloorCredits.txt,FloorCredits.txt'
    $resources+='/resource:navigator\quests.txt,quests.txt'
    $sources=Get-ChildItem -Path navigator -Filter '*.cs' -File | ForEach-Object { $_.FullName }
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /target:exe /main:ReleaseChecks /optimize+ /codepage:65001 "/out:$qa\ReleaseChecks.exe" /win32icon:navigator\Navigator.ico /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Runtime.Serialization.dll /r:System.IO.Compression.dll @resources MapData.cs MapView.cs ScreenshotFeed.cs @sources tests\ReleaseChecks.cs
    if($LASTEXITCODE){throw 'Test build failed'}
    Set-Location -LiteralPath $qa
    New-Item -ItemType File -Path 'test.flag'|Out-Null
    $qa
    & .\ReleaseChecks.exe $zip
    if($LASTEXITCODE){throw 'Release checks failed'}
} finally {
    Pop-Location
}
