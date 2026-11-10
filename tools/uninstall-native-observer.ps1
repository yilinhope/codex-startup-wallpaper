#Requires -Version 5.1
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$exe=Join-Path $repo '.build\observer\CodexOpeningObserver.exe'
$key='HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$value=(Get-ItemProperty -Path $key -Name CodexOpeningObserver -ErrorAction SilentlyContinue).CodexOpeningObserver
if($value -and $value.Contains($exe)){Remove-ItemProperty -Path $key -Name CodexOpeningObserver}
Get-Process -Name CodexOpeningObserver -ErrorAction SilentlyContinue | Where-Object {$_.Path -eq $exe} | Stop-Process
Write-Output 'Observer stopped and login startup removed. Project files preserved.'
