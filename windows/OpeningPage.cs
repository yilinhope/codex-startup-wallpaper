/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

internal sealed class OpeningSplash : Form {
  // A fully opaque splash can keep Chromium from painting underneath.
  internal const double VisibleOpacity=254.0/255;
  internal bool Prewarming=true;
  protected override bool ShowWithoutActivation {get{return Prewarming;}}
}

internal sealed class OpeningPage {
  readonly CoreWebView2 web;
  readonly string root,state;
  OpeningMedia choice;
  internal string Mode {get{return choice.Mode;}}
  internal bool ShowsWorkspaceReady {get{return choice.Mode!=OpeningMedia.Dossier&&choice.SkipAfterSeconds==0;}}
  internal static bool PlaybackFailed(CoreWebView2ProcessFailedKind kind){
    return kind==CoreWebView2ProcessFailedKind.BrowserProcessExited||
      kind==CoreWebView2ProcessFailedKind.RenderProcessExited||kind==CoreWebView2ProcessFailedKind.RenderProcessUnresponsive;
  }
  internal OpeningPage(CoreWebView2 web,string root,string state,OpeningMedia choice){this.web=web;this.root=root;this.state=MediaStorage.Read(state).FindRoot(MediaStorage.Videos,choice.FileName);this.choice=choice.Available(this.state).ForPackage(root);}
  internal async Task Prepare(bool managed){
    string setup="window.CODEX_OPENING_PREWARM=true;";
    bool portrait=File.Exists(OpeningMedia.BuiltInPortrait(root));
    if(!portrait)setup+="window.CODEX_OPENING_NO_PORTRAIT=true;";
    if(portrait||choice.Mode==OpeningMedia.Video){
      web.SetVirtualHostNameToFolderMapping(OpeningMedia.AssetHost,OpeningMedia.BuiltInDirectory(root),CoreWebView2HostResourceAccessKind.DenyCors);
      setup+="window.CODEX_OPENING_EXTERNAL_ASSETS=true;";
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
    choice=new OpeningMedia(OpeningMedia.Dossier,null);Navigate();return true;
  }
}
