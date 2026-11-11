#Requires -Version 5.1
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
param(
  [string]$OutputDirectory,
  [ValidateSet('Both','Full','Lite')][string]$Edition='Both'
)
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$version=(Get-Content -LiteralPath (Join-Path $repo 'package.json') -Raw | ConvertFrom-Json).version
if($version -cnotmatch '\A(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\z'){
  throw 'package.json version must be a release version such as 1.0.0.'
}
& (Join-Path $PSScriptRoot 'install-native-observer.ps1') -BuildOnly
if($LASTEXITCODE -ne 0){throw 'Observer build failed.'}
$work=Join-Path $repo ('.build\package-'+[Guid]::NewGuid().ToString('N'))
$stage=Join-Path $work 'payload'
$dist=if($OutputDirectory){[IO.Path]::GetFullPath($OutputDirectory)}else{Join-Path $repo 'dist'}
New-Item -ItemType Directory -Path $stage,$dist -Force | Out-Null
$manifest=Join-Path $dist 'CodexOpening-update.json'
if(Test-Path -LiteralPath $manifest -PathType Leaf){Remove-Item -LiteralPath $manifest}
$assets=@()
$resources=@(
  'dossier-preview.html','dossier-preview.css','dossier-preview.js','dossier-motion.js','dossier-water.js',
  'opening.html','opening.css','opening-video.js',
  'assets\icons\launch-mark.png',
  'extension\background-only.mjs','extension\background-policy.mjs','extension\appearance.mjs','extension\wallpapers.mjs',
  'extension\codex-channel.mjs','extension\chat-wallpaper.css','extension\glass.css','LICENSE','THIRD_PARTY_NOTICES.md'
)
foreach($name in $resources){
  $target=Join-Path $stage $name
  New-Item -ItemType Directory -Path (Split-Path $target) -Force | Out-Null
  Copy-Item -LiteralPath (Join-Path $repo $name) -Destination $target
}
foreach($name in @('CodexOpeningObserver.exe','CodexEnhancedLauncher.exe','Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll')){
  Copy-Item -LiteralPath (Join-Path $repo ('.build\observer\'+$name)) -Destination $stage
}
New-Item -ItemType Directory -Path (Join-Path $stage 'licenses') -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $repo '.build\webview2-sdk\LICENSE.txt') -Destination (Join-Path $stage 'licenses\WebView2-LICENSE.txt')
Copy-Item -LiteralPath (Join-Path $repo '.build\webview2-sdk\NOTICE.txt') -Destination (Join-Path $stage 'licenses\WebView2-NOTICE.txt')
Add-Type -AssemblyName System.IO.Compression.FileSystem
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$buildVersion=Join-Path $work 'BuildVersion.cs'
$buildId=([DateTime]::UtcNow.Ticks).ToString([Globalization.CultureInfo]::InvariantCulture)
$sources=@('ControlPanel.cs','ControlPanel.Media.cs','ControlPanel.Installation.cs','InstallationLocation.cs','ReleaseMaintenance.cs','MediaStorage.cs','AboutPage.cs','AppUpdate.cs','WallpaperLibrary.cs','PortraitCrop.cs','PortraitCropDialog.cs','TaskbarIdentity.cs','ShortcutBinding.cs','OpeningMedia.cs','WallpaperEngineVideo.cs','VideoConversion.cs') |
  ForEach-Object { Join-Path $repo ('windows\'+$_) }

$zip=Join-Path $work 'opening-payload.zip'
[IO.Compression.ZipFile]::CreateFromDirectory($stage,$zip)
$variants=if($Edition -eq 'Both'){@('Lite','Full')}else{@($Edition)}
foreach($variant in $variants){
  $lite=$variant -eq 'Lite'
  $suffix=if($lite){'-lite'}else{'-full'}
  $title=if($lite){'Codex Opening Lite'}else{'Codex Opening'}
  $fileName=if($lite){'CodexOpening-Lite.exe'}else{'CodexOpening-Full.zip'}
  $releaseFile=Join-Path $dist $fileName
  $exe=$releaseFile
  if(-not $lite){
    $loose=Join-Path $work 'full'
    $assetDir=Join-Path $loose 'assets'
    New-Item -ItemType Directory -Path $assetDir | Out-Null
    foreach($asset in @('codex-dragon-dossier-silver.png','codex-dragon-opening.mp4')){
      Copy-Item -LiteralPath (Join-Path $repo ('assets\'+$asset)) -Destination $assetDir
    }
    $exe=Join-Path $loose 'CodexOpening.exe'
  }
  [IO.File]::WriteAllText($buildVersion, @"
[assembly: System.Reflection.AssemblyTitle("$title")]
[assembly: System.Reflection.AssemblyVersion("$version.0")]
[assembly: System.Reflection.AssemblyFileVersion("$version.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("$version+build.$buildId")]
"@)
  & $compiler /nologo /codepage:65001 /target:winexe /platform:x64 /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll /reference:System.Management.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll ('/resource:'+$zip+',opening-payload.zip') ('/win32icon:'+(Join-Path $repo 'assets\icons\launch.ico')) ('/out:'+$exe) $buildVersion $sources
  if($LASTEXITCODE -ne 0){throw "Control panel compilation failed: $variant."}
  $verifyLog=Join-Path $repo ('.build\package-verify'+$suffix+'.log')
  $errorLog=Join-Path $repo ('.build\package-verify-error'+$suffix+'.log')
  $verify=Start-Process -FilePath $exe -ArgumentList '--verify' -WindowStyle Hidden -Wait -PassThru -RedirectStandardOutput $verifyLog -RedirectStandardError $errorLog
  if($verify.ExitCode -ne 0){throw ("Embedded package validation failed ($variant): "+(Get-Content $errorLog -Raw))}
  Get-Content $verifyLog
  if(-not $lite){
    $archive=Join-Path $work 'CodexOpening-Full.zip'
    [IO.Compression.ZipFile]::CreateFromDirectory($loose,$archive)
    Move-Item -LiteralPath $archive -Destination $releaseFile -Force
  }
  $checksum=Get-FileHash -Algorithm SHA256 -LiteralPath $releaseFile
  $checksum | Select-Object Hash,Path
  $assets+=[ordered]@{name=$fileName;size=(Get-Item -LiteralPath $releaseFile).Length;digest='sha256:'+$checksum.Hash.ToLowerInvariant()}
}
if($Edition -eq 'Both'){
  $metadata=[ordered]@{tag_name='v'+$version;assets=$assets}|ConvertTo-Json -Depth 4
  [IO.File]::WriteAllText($manifest,$metadata)
}
