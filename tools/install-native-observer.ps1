#Requires -Version 5.1
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
param([switch]$BuildOnly)
$ErrorActionPreference='Stop'
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$build=Join-Path $repo '.build\observer'
$sdk=Join-Path $repo '.build\webview2-sdk'
New-Item -ItemType Directory -Path $build -Force | Out-Null
if(-not(Test-Path (Join-Path $sdk 'lib\net462\Microsoft.Web.WebView2.Core.dll'))){
  $archive=Join-Path $repo '.build\webview2-sdk.zip'
  Invoke-WebRequest -UseBasicParsing 'https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.4314.35/microsoft.web.webview2.1.0.4314.35.nupkg' -OutFile $archive
  Expand-Archive -LiteralPath $archive -DestinationPath $sdk -Force
}
$core=Join-Path $sdk 'lib\net462\Microsoft.Web.WebView2.Core.dll'
$forms=Join-Path $sdk 'lib\net462\Microsoft.Web.WebView2.WinForms.dll'
$exe=Join-Path $build 'CodexOpeningObserver.exe'
Get-Process -Name CodexOpeningObserver -ErrorAction SilentlyContinue | Where-Object {$_.Path -eq $exe} | ForEach-Object {Stop-Process -Id $_.Id; if(-not $_.WaitForExit(5000)){throw 'Previous observer did not stop.'}}
Copy-Item -LiteralPath $core,$forms -Destination $build -Force
Copy-Item -LiteralPath (Join-Path $sdk 'runtimes\win-x64\native\WebView2Loader.dll') -Destination $build -Force
$compiler=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$openingSources=@((Join-Path $repo 'windows\OpeningMedia.cs'),(Join-Path $repo 'windows\MediaStorage.cs'),(Join-Path $repo 'windows\OpeningPage.cs'),(Join-Path $repo 'windows\OpeningWindowPlacement.cs'),(Join-Path $repo 'windows\PortraitScene.cs'))
& $compiler /nologo /codepage:65001 /target:winexe /platform:x64 /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll /reference:System.Management.dll ('/reference:'+$core) ('/reference:'+$forms) ('/out:'+$exe) (Join-Path $repo 'windows\NativeStartupObserver.cs') (Join-Path $repo 'windows\StartupTrace.cs') (Join-Path $repo 'windows\NativeTriggerPolicy.cs') (Join-Path $repo 'windows\HandoffPolicy.cs') @openingSources
if($LASTEXITCODE -ne 0){throw 'Observer compilation failed.'}
& $compiler /nologo /codepage:65001 /target:winexe /platform:x64 /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll ('/reference:'+$core) ('/reference:'+$forms) ('/out:'+(Join-Path $build 'CodexEnhancedLauncher.exe')) (Join-Path $repo 'windows\EnhancedLauncher.cs') (Join-Path $repo 'windows\InstallationLocation.cs') (Join-Path $repo 'windows\LaunchConnection.cs') (Join-Path $repo 'windows\HandoffPolicy.cs') (Join-Path $repo 'windows\TaskbarIdentity.cs') (Join-Path $repo 'windows\StartupTrace.cs') @openingSources
if($LASTEXITCODE -ne 0){throw 'Enhanced launcher compilation failed.'}
if($BuildOnly){Write-Output 'Observer build complete.';exit}
$key='HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$command='"'+$exe+'" "'+$repo+'"'
New-ItemProperty -Path $key -Name 'CodexOpeningObserver' -Value $command -PropertyType String -Force | Out-Null
Start-Process -FilePath $exe -ArgumentList ('"'+$repo+'" --seed-existing') -WindowStyle Hidden
Write-Output 'Installed observer with current-user login startup; official shortcuts unchanged.'
