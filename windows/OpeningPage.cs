/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

internal sealed class OpeningSplash : Form {
  [DllImport("user32.dll")]
  static extern bool SetWindowPos(IntPtr window,IntPtr after,int x,int y,int width,int height,uint flags);

  // A fully opaque splash can keep Chromium from painting underneath.
  internal const double VisibleOpacity=254.0/255;
  internal bool Prewarming=true;
  IntPtr foregroundYieldedTo;
  protected override bool ShowWithoutActivation {get{return Prewarming;}}

  internal void ResetFocus(){foregroundYieldedTo=IntPtr.Zero;}

  internal bool UpdateForeground(IntPtr foreground,bool related){
    if(related){
      if(foregroundYieldedTo==IntPtr.Zero)return false;
      foregroundYieldedTo=IntPtr.Zero;
      TopMost=true;
      return true;
    }
    if(foreground==IntPtr.Zero||foregroundYieldedTo==foreground)return false;
    foregroundYieldedTo=foreground;
    // Keep playback alive while allowing the foreground application to cover it.
    const uint keepBoundsNoActivate=0x0001|0x0002|0x0010;
    TopMost=false;
    if(!SetWindowPos(Handle,foreground,0,0,0,0,keepBoundsNoActivate))
      SetWindowPos(Handle,new IntPtr(1),0,0,0,0,keepBoundsNoActivate);
    return true;
  }
}

internal sealed class OpeningPage {
  readonly CoreWebView2 web;
  readonly string root,state,portraitDirectory;
  OpeningMedia choice;
  internal string Mode {get{return choice.Mode;}}
  internal bool ShowsWorkspaceReady {get{return choice.Mode!=OpeningMedia.Dossier&&choice.SkipAfterSeconds==0;}}
  internal static bool PlaybackFailed(CoreWebView2ProcessFailedKind kind){
    return kind==CoreWebView2ProcessFailedKind.BrowserProcessExited||
      kind==CoreWebView2ProcessFailedKind.RenderProcessExited||kind==CoreWebView2ProcessFailedKind.RenderProcessUnresponsive;
  }
  internal OpeningPage(CoreWebView2 web,string root,string state,OpeningMedia choice){
    this.web=web;this.root=root;
    var storage=MediaStorage.Read(state);
    this.state=storage.FindRoot(MediaStorage.Videos,choice.FileName);
    this.choice=choice.Available(this.state).ForPackage(root);
    var images=storage.FindExistingRoot(MediaStorage.Images,this.choice.CustomPortrait);
    if(images!=null)portraitDirectory=Path.Combine(images,MediaStorage.Images);
  }
  internal async Task Prepare(bool managed){
    string setup="window.CODEX_OPENING_PREWARM=true;";
    bool portrait=File.Exists(OpeningMedia.BuiltInPortrait(root));
    if(!portrait)setup+="window.CODEX_OPENING_NO_PORTRAIT=true;";
    if(portrait||choice.Mode==OpeningMedia.Video){
      web.SetVirtualHostNameToFolderMapping(OpeningMedia.AssetHost,OpeningMedia.BuiltInDirectory(root),CoreWebView2HostResourceAccessKind.DenyCors);
      setup+="window.CODEX_OPENING_EXTERNAL_ASSETS=true;";
    }
    if(portraitDirectory!=null){
      web.SetVirtualHostNameToFolderMapping(OpeningMedia.PortraitHost,portraitDirectory,CoreWebView2HostResourceAccessKind.DenyCors);
      setup+="window.CODEX_OPENING_CUSTOM_PORTRAIT='https://"+OpeningMedia.PortraitHost+"/"+choice.CustomPortrait+"';";
      string path=Path.Combine(portraitDirectory,choice.CustomPortrait);
      var bounds=await Task.Run(()=>PortraitScene.ReadBounds(path));
      if(bounds!=null)setup+="window.CODEX_OPENING_PORTRAIT_SCENE="+new JavaScriptSerializer().Serialize(bounds)+";";
    }
    if(managed)setup+="window.CODEX_OPENING_HOLD_REVEAL=true;";
    if(choice.Mode!=OpeningMedia.Dossier&&choice.SkipAfterSeconds>0)setup+="window.CODEX_OPENING_SKIP_AFTER_SECONDS="+choice.SkipAfterSeconds.ToString(CultureInfo.InvariantCulture)+";";
    if(choice.Mode==OpeningMedia.Custom){
      web.SetVirtualHostNameToFolderMapping(OpeningMedia.Host,OpeningMedia.DirectoryFor(state),CoreWebView2HostResourceAccessKind.DenyCors);
      setup+="window.CODEX_OPENING_VIDEO='https://"+OpeningMedia.Host+"/"+choice.FileName+"';";
    }
    await web.AddScriptToExecuteOnDocumentCreatedAsync(setup);
  }
  internal void Navigate(){web.Navigate(new Uri(Path.Combine(root,choice.Page)).AbsoluteUri);}
  internal bool Fallback(){
    if(choice.Mode==OpeningMedia.Dossier)return false;
    choice=choice.AsDossier();Navigate();return true;
  }
}
