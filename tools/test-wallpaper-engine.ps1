#Requires -Version 5.1
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$testRoot=Join-Path $repo ('.local-tests\wallpaper-library-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $testRoot | Out-Null
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe=Join-Path $testRoot 'WallpaperEngineVideoTests.exe'
& $compiler /nologo /codepage:65001 /target:exe /reference:System.Web.Extensions.dll ('/out:'+$exe) (Join-Path $repo 'windows\WallpaperEngineVideo.cs') (Join-Path $repo 'windows\OpeningMedia.cs') (Join-Path $repo 'windows\MediaStorage.cs') (Join-Path $repo 'tools\WallpaperEngineVideoTests.cs')
if($LASTEXITCODE -ne 0){throw 'Wallpaper Engine fixture compilation failed.'}
& $exe $testRoot
if($LASTEXITCODE -ne 0){throw 'Wallpaper Engine fixture failed.'}
