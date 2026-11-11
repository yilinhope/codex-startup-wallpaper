#Requires -Version 5.1
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
param([string]$PackageDirectory)
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$folder=Join-Path $repo ('.local-tests\installation-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder -Force | Out-Null
$state=Join-Path $folder 'manager-state'
$panel=[IO.File]::ReadAllText((Join-Path $repo 'windows\ControlPanel.cs'))
$boundary='static readonly string StateRoot=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OpenAI","CodexOpening");'
if(-not $panel.Contains($boundary)){throw 'Update the test state boundary to match ControlPanel.'}
$panel=$panel.Replace($boundary,('static readonly string StateRoot=@"'+$state.Replace('"','""')+'";'))
$panel=$panel.Replace('const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";',
  ('const string RunKey=@"Software\CodexOpeningTests\'+[Guid]::NewGuid().ToString('N')+'";'))
$panelFile=Join-Path $folder 'ControlPanel.cs'
[IO.File]::WriteAllText($panelFile,$panel)
$package=if($PackageDirectory){Join-Path $PackageDirectory 'opening-payload.zip'}else{
  Get-ChildItem -LiteralPath (Join-Path $repo '.build') -Filter 'package-*' -Directory |
    Sort-Object LastWriteTimeUtc -Descending | ForEach-Object {Join-Path $_.FullName 'opening-payload.zip'} |
    Where-Object {Test-Path -LiteralPath $_} | Select-Object -First 1
}
if(-not $package -or -not(Test-Path -LiteralPath $package)){throw 'Build a package before running installation tests.'}
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources=@('ControlPanel.Media.cs','ControlPanel.Installation.cs','InstallationLocation.cs','ReleaseMaintenance.cs','MediaStorage.cs','AboutPage.cs','AppUpdate.cs','WallpaperLibrary.cs','PortraitCrop.cs','PortraitCropDialog.cs','TaskbarIdentity.cs','ShortcutBinding.cs','OpeningMedia.cs','WallpaperEngineVideo.cs','VideoConversion.cs') |
  ForEach-Object {Join-Path $repo ('windows\'+$_)}
$run=Join-Path $folder 'run'
New-Item -ItemType Directory -Path $run | Out-Null
New-Item -ItemType Junction -Path (Join-Path $run 'linked') -Target $folder | Out-Null
foreach($build in 1,2){
  $version=Join-Path $folder 'BuildVersion.cs'
  [IO.File]::WriteAllText($version,('[assembly: System.Reflection.AssemblyTitle("Codex Opening Lite")]'+[Environment]::NewLine+
    '[assembly: System.Reflection.AssemblyInformationalVersion("1.0.4+build.'+(639299180847621957+$build)+'")]'))
  $exe=Join-Path $folder ('InstallationTests-'+$build+'.exe')
  & $compiler /nologo /codepage:65001 /target:exe /platform:x64 /main:InstallationTests /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll /reference:System.Management.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll ('/resource:'+$package+',opening-payload.zip') ('/out:'+$exe) $version $panelFile @sources (Join-Path $PSScriptRoot 'InstallationTests.cs')
  if($LASTEXITCODE -ne 0){throw 'Installation fixture compilation failed.'}
  & $exe $run $build
  if($LASTEXITCODE -ne 0){throw 'Installation regression failed.'}
}
Write-Output ('Installation fixtures: '+$folder)
