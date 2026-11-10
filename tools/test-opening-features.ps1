#Requires -Version 5.1
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$folder=Join-Path $repo ('.local-tests\opening-features-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder -Force | Out-Null
$exe=Join-Path $folder 'OpeningFeatureTests.exe'
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /target:exe /platform:x64 /reference:System.Drawing.dll /reference:System.Web.Extensions.dll ('/out:'+$exe) (Join-Path $repo 'windows\WallpaperLibrary.cs') (Join-Path $repo 'windows\PortraitCrop.cs') (Join-Path $repo 'windows\PortraitScene.cs') (Join-Path $repo 'windows\MediaStorage.cs') (Join-Path $repo 'windows\StartupTrace.cs') (Join-Path $repo 'windows\NativeTriggerPolicy.cs') (Join-Path $repo 'tools\OpeningFeatureTests.cs')
if($LASTEXITCODE -ne 0){throw 'Opening feature fixture compilation failed'}
& $exe $folder
if($LASTEXITCODE -ne 0){throw 'Opening feature fixture failed'}
