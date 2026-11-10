#Requires -Version 5.1
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
param([string]$OutputDirectory)
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$dist=if($OutputDirectory){[IO.Path]::GetFullPath($OutputDirectory)}else{Join-Path $repo 'dist'}
$version=(Get-Content -LiteralPath (Join-Path $repo 'package.json') -Raw | ConvertFrom-Json).version
$folder=Join-Path $repo ('.local-tests\media-storage-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder | Out-Null
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$storage=Join-Path $repo 'windows\MediaStorage.cs'
$opening=Join-Path $repo 'windows\OpeningMedia.cs'
$storageTest=Join-Path $folder 'MediaStorageTests.exe'
& $compiler /nologo /codepage:65001 /target:exe /platform:x64 /reference:System.Web.Extensions.dll ('/out:'+$storageTest) $storage $opening (Join-Path $repo 'tools\MediaStorageTests.cs')
if($LASTEXITCODE -ne 0){throw 'Media storage test compilation failed.'}
& $storageTest $folder
if($LASTEXITCODE -ne 0){throw 'Media storage tests failed.'}
$updatesTest=Join-Path $folder 'AppUpdateTests.exe'
& $compiler /nologo /codepage:65001 /target:exe /platform:x64 /reference:System.Web.Extensions.dll /reference:System.IO.Compression.dll /reference:System.IO.Compression.FileSystem.dll ('/out:'+$updatesTest) $storage $opening (Join-Path $repo 'windows\AppUpdate.cs') (Join-Path $repo 'tools\AppUpdateTests.cs')
if($LASTEXITCODE -ne 0){throw 'Update test compilation failed.'}
$manifest=Join-Path $dist 'CodexOpening-update.json'
foreach($asset in @('CodexOpening-Lite.exe','CodexOpening-Full.zip')){
  & $updatesTest (Join-Path $dist $asset) $manifest $version $folder
  if($LASTEXITCODE -ne 0){throw "Update tests failed for $asset."}
}
