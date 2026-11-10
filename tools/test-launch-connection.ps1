#Requires -Version 5.1
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$folder=Join-Path $repo ('.local-tests\connection-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder -Force | Out-Null
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe=Join-Path $folder 'LaunchConnectionTests.exe'
& $compiler /nologo /target:exe /platform:x64 ('/out:'+$exe) (Join-Path $repo 'windows\LaunchConnection.cs') (Join-Path $repo 'tools\LaunchConnectionTests.cs')
if($LASTEXITCODE -ne 0){throw 'Connection fixture compilation failed'}
& $exe
if($LASTEXITCODE -ne 0){throw 'Connection fixture failed'}
