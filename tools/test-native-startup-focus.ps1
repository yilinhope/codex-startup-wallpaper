#Requires -Version 5.1
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$sdk=Join-Path $repo '.build\observer'
if(-not(Test-Path -LiteralPath (Join-Path $sdk 'Microsoft.Web.WebView2.Core.dll'))){
  throw 'Run tools/install-native-observer.ps1 -BuildOnly first.'
}
$folder=Join-Path $repo ('.local-tests\native-startup-focus-'+[Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder -Force | Out-Null
$source=[IO.File]::ReadAllText((Join-Path $repo 'windows\NativeStartupObserver.cs'))
$foreground='[DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();'
$process='[DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);'
if(-not $source.Contains($foreground) -or -not $source.Contains($process)){
  throw 'Update the test boundary declarations to match NativeStartupObserver.'
}
# Keep real windows and Z-order on a private desktop, with deterministic foreground observations.
$source=$source.Replace($foreground,'static IntPtr GetForegroundWindow(){return NativeStartupFocusTests.Foreground;}')
$source=$source.Replace($process,'static uint GetWindowThreadProcessId(IntPtr h,out uint pid){return NativeStartupFocusTests.WindowProcess(h,out pid);}')
$observer=Join-Path $folder 'NativeStartupObserver.cs'
[IO.File]::WriteAllText($observer,$source)
foreach($name in 'Microsoft.Web.WebView2.Core.dll','Microsoft.Web.WebView2.WinForms.dll','WebView2Loader.dll'){
  Copy-Item -LiteralPath (Join-Path $sdk $name) -Destination $folder
}
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources=@('StartupTrace.cs','NativeTriggerPolicy.cs','HandoffPolicy.cs','OpeningMedia.cs','MediaStorage.cs','OpeningPage.cs','OpeningWindowPlacement.cs','PortraitScene.cs') |
  ForEach-Object {Join-Path $repo ('windows\'+$_)}
$exe=Join-Path $folder 'NativeStartupFocusTests.exe'
& $compiler /nologo /codepage:65001 /target:exe /platform:x64 /main:NativeStartupFocusTests /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll /reference:System.Management.dll ('/reference:'+(Join-Path $sdk 'Microsoft.Web.WebView2.Core.dll')) ('/reference:'+(Join-Path $sdk 'Microsoft.Web.WebView2.WinForms.dll')) ('/out:'+$exe) $observer (Join-Path $PSScriptRoot 'NativeStartupFocusTests.cs') @sources
if($LASTEXITCODE -ne 0){throw 'Native startup focus fixture compilation failed.'}
& $exe (Join-Path $folder 'state')
if($LASTEXITCODE -ne 0){throw 'Native startup focus regression failed.'}
