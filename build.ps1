[CmdletBinding()]
param([switch]$Tests,[switch]$Offline)
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $net = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    if (!(Test-Path -LiteralPath "$net\csc.exe")) { throw 'Windows x64 with .NET Framework 4.7.2 or newer is required.' }
    $deps = @(
        @('de.zip','https://alphacephei.com/vosk/models/vosk-model-small-de-0.15.zip','b7e53c90b1f0a38456f4cd62b366ecd58803cd97cd42b06438e2c131713d5e43'),
        @('en.zip','https://alphacephei.com/vosk/models/vosk-model-small-en-us-0.15.zip','30f26242c4eb449f948e42cb302dd7a686cb29a3423a8367f99ff41780942498'),
        @('vosk.whl','https://files.pythonhosted.org/packages/c0/4c/deb0861f7da9696f8a255f1731bb73e9412cca29c4b3888a3fcb2a930a59/vosk-0.3.45-py3-none-win_amd64.whl','6994ddc68556c7e5730c3b6f6bad13320e3519b13ce3ed2aa25a86724e7c10ac')
    )
    $opts = @('/nologo','/codepage:65001','/optimize+','/platform:x64','/win32manifest:VoxPad.manifest','/win32icon:VoxPad.ico')
    foreach ($xaml in 'Main.xaml','Strings.de.xaml','Strings.en.xaml') { $opts += "/resource:$xaml,$xaml" }
    foreach ($asset in 'VoxPad.toc','VoxPad.lua','Bindings.lua') {
        $path = Join-Path 'addon\VoxPad' $asset
        if ($asset -eq 'Bindings.lua' -and (Get-Content -LiteralPath $path -Raw).Replace("`r`n","`n") -cne "-- VoxPad 1 | Generated spell bindings`nlocal _, vp = ...`nvp.data = [==[`n]==]`n") {
            throw 'The packaged add-on must not contain any personal bindings.'
        }
        $opts += "/resource:$path,Addon.$asset"
    }
    $opts += '/resource:THIRD_PARTY_NOTICES.md,THIRD_PARTY_NOTICES.md'
    foreach ($notice in 'Apache-2.0.txt','GCC-Runtime-Exception.txt','GPL-3.0.txt','Winpthreads.txt') {
        $opts += "/resource:third-party\$notice,$notice"
    }
    New-Item -ItemType Directory -Force -Path 'Pakete' | Out-Null
    foreach($d in $deps) {
        $path = Join-Path 'Pakete' $d[0]
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) {
            if ($Offline) {throw "Offline build missing $path"}
            Write-Host "Downloading $path"
            Invoke-WebRequest -UseBasicParsing -Uri $d[1] -OutFile "$path.partial"
            if ((Get-FileHash -LiteralPath "$path.partial").Hash -ne $d[2]) {throw "Checksum mismatch for $path"}
            Move-Item -LiteralPath "$path.partial" -Destination $path
        }
        if ((Get-FileHash -LiteralPath $path).Hash -ne $d[2]) {throw "Checksum mismatch for $path"}
        $opts += "/resource:$path,$($d[0])"
    }
    foreach ($assembly in 'PresentationCore','PresentationFramework','WindowsBase','System.Speech') {
        $opts += "/reference:$net\WPF\$assembly.dll"
    }
    foreach ($assembly in 'System.Xaml','System.Xml.Linq','System.IO.Compression','System.Web.Extensions') {
        $opts += "/reference:$net\$assembly.dll"
    }
    & "$net\csc.exe" /nologo /codepage:65001 /optimize+ /platform:x64 /target:winexe /win32manifest:VoxPad.manifest /reference:System.Windows.Forms.dll /out:Pakete\VoxPadUpdate.exe UpdateHost.cs UpdateFiles.cs
    if ($LASTEXITCODE -ne 0) { throw 'Update helper build failed' }
    $opts += '/resource:Pakete\VoxPadUpdate.exe,VoxPadUpdate.exe'
    $files = @('App.cs','Language.cs','Core.cs','Windows.cs','Audio.cs','MicHistory.cs','Offline.cs','WordPatterns.cs','Training.cs','Profiles.cs','WowSpells.cs','SpellBook.cs','WowTransfer.cs','Backup.cs','UpdateFiles.cs','Updates.cs')
    $files += 'WowInstall.cs','WowAuto.cs','QuickStart.cs','WowClasses.cs','WowBackup.cs','WowCharacter.cs'
    & "$net\csc.exe" @opts /target:winexe /out:VoxPad.exe @files
    if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
    if ($Tests) {
        & "$net\csc.exe" @opts /target:exe /main:VoxPad.Pruefung /out:Tests.exe @files Tests.cs FeatureTests.cs BackupTests.cs SpellTests.cs WowTests.cs QuickTests.cs WowBackupTests.cs
        if ($LASTEXITCODE -ne 0) { throw 'Test build failed' }
    }
} finally { Pop-Location }
