/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

class NativeStartupObserver : ApplicationContext {
  delegate bool EnumProc(IntPtr h,IntPtr data);
  delegate void EventProc(IntPtr hook,uint ev,IntPtr h,int obj,int child,uint thread,uint time);
  [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc p,IntPtr data);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out RECT r);
  [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min,uint max,IntPtr module,EventProc callback,uint pid,uint tid,uint flags);
  [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
  [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
  [StructLayout(LayoutKind.Sequential)] struct RECT {public int Left,Top,Right,Bottom;}
  class Owner : IWin32Window {public IntPtr Handle {get;private set;} public Owner(IntPtr h){Handle=h;}}
  readonly string root,log,testExe;
  readonly string stateRoot;
  readonly string previewOpening,previewPortrait;
  readonly int previewSkipAfter;
  readonly StartupTrace trace;
  readonly Stopwatch pendingClock=new Stopwatch(),playClock=new Stopwatch();
  WorkspaceStartupLog workspaceLog;
  long nextReadyPoll;
  bool showWorkspaceReady;
  bool firstFrame;
  double filmDuration=10;
  readonly bool preview;
  readonly EventWaitHandle stopSignal;
  readonly HashSet<string> seen=new HashSet<string>();
  readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=250};
  readonly OpeningSplash overlay=new OpeningSplash();
  WebView2 browser;
  readonly JavaScriptSerializer json=new JavaScriptSerializer();
  readonly EventProc callback;
  IntPtr hook,foregroundHook,target=IntPtr.Zero,pending=IntPtr.Zero;
  bool ready,playing,checking,closing;
  DateTime began,rebuildAt=DateTime.MaxValue;
  static Mutex singleton;

  NativeStartupObserver(string directory,bool seed,string test,bool previewMode,string previewOpening,int previewSkipAfter,string previewPortrait) {
    root=Path.GetFullPath(directory);testExe=test;preview=previewMode;this.previewOpening=previewOpening;this.previewSkipAfter=previewSkipAfter;this.previewPortrait=previewPortrait;
    stopSignal=new EventWaitHandle(false,EventResetMode.AutoReset,preview?"Local\\CodexOpeningPreviewStop":"Local\\CodexOpeningObserverStop");
    var state=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OpenAI","CodexOpening");
    stateRoot=state;
    Directory.CreateDirectory(state);log=Path.Combine(state,preview?"preview.log":test==null?"observer.log":"observer-test.log");trace=new StartupTrace(state,preview?"startup-preview":test==null?"startup-observer":"startup-observer-test");trace.Write("observer-start");
    overlay.Text="Codex opening";overlay.FormBorderStyle=FormBorderStyle.None;overlay.ShowInTaskbar=false;
    overlay.StartPosition=FormStartPosition.Manual;overlay.AutoScaleMode=AutoScaleMode.None;overlay.BackColor=Color.Black;
    overlay.FormClosing+=(s,e)=>{if(!closing){e.Cancel=true;End("dismissed");}};
    if(seed&&!preview)Check(true);
    callback=(h,e,w,o,c,t,ms)=>{if(o==0&&c==0&&w!=IntPtr.Zero){Inspect(w,false,e==3?"foreground":"show",unchecked((uint)Environment.TickCount)-ms);Follow();}};
    if(!preview){hook=SetWinEventHook(0x8002,0x8002,IntPtr.Zero,callback,0,0,2);foregroundHook=SetWinEventHook(3,3,IntPtr.Zero,callback,0,0,2);}
    timer.Tick+=(s,e)=>{
      if(stopSignal.WaitOne(0)){ExitThread();return;}
      if(DateTime.UtcNow>=rebuildAt){rebuildAt=DateTime.MaxValue;PrewarmRenderer();}
      if(!preview)Check(false);Follow();
    };timer.Start();
    PrewarmRenderer();Log("observer-start");
  }
  void Log(string value){try{File.AppendAllText(log,DateTime.UtcNow.ToString("o")+" "+value+Environment.NewLine);}catch{}}
  bool Official(IntPtr h,out string key) {
    key=null;if(!IsWindowVisible(h)||IsIconic(h)||!OpeningWindowPlacement.IsPrimaryClientWindow(h))return false;
    RECT r;if(!GetWindowRect(h,out r)||r.Right-r.Left<650||r.Bottom-r.Top<400)return false;
    uint pid;GetWindowThreadProcessId(h,out pid);
    try{using(var p=Process.GetProcessById((int)pid)){
      if(p.SessionId!=Process.GetCurrentProcess().SessionId)return false;
      key=pid+":"+p.StartTime.ToUniversalTime().Ticks;if(seen.Contains(key))return false;
      var path=p.MainModule.FileName;
      bool match=testExe!=null?String.Equals(path,testExe,StringComparison.OrdinalIgnoreCase):
        path.StartsWith(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps","OpenAI.Codex_"),StringComparison.OrdinalIgnoreCase)&&path.EndsWith("__2p2nqsd0c76g0\\app\\ChatGPT.exe",StringComparison.OrdinalIgnoreCase);
      if(!match)return false;
      try{var marker=Path.Combine(stateRoot,"managed-session.json");if(File.Exists(marker)){var session=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(marker));if(Convert.ToInt32(session["pid"])==p.Id&&Convert.ToInt64(session["startTicks"])==p.StartTime.ToUniversalTime().Ticks)return false;}}catch{}
      return true;
    }}catch{return false;}
  }
  void Inspect(IntPtr h,bool seed,string source,uint eventLag=0){
    string key;if(!Official(h,out key))return;seen.Add(key);
    if(seed){Log("seed-existing "+key);trace.Write("seed-existing",new{key=key});return;}
    if(source!="poll"&&NativeTriggerPolicy.Expired(eventLag)){trace.Write("skip-late",new{key=key,reason="event-backlog",eventLagMs=eventLag});return;}
    if(playing){trace.Write("skip-busy",new{key=key});return;}
    long ticks;long.TryParse(key.Substring(key.IndexOf(':')+1),out ticks);
    Log("detected "+key);trace.Write("window-detected",new{key=key,source=source,eventLagMs=eventLag,processAgeMs=Math.Max(0,(DateTime.UtcNow.Ticks-ticks)/TimeSpan.TicksPerMillisecond),rendererReady=ready});
    pending=h;pendingClock.Restart();if(ready)Begin();
  }
  void Check(bool seed) {
    if(checking)return;checking=true;
    try{EnumWindows((h,d)=>{Inspect(h,seed,"poll");return true;},IntPtr.Zero);
    }finally{checking=false;}
  }
  void PrewarmRenderer(){
    if(browser!=null)try{browser.Dispose();}catch(Exception error){Log("renderer-dispose-error "+error.Message);}
    var control=new WebView2{Dock=DockStyle.Fill,DefaultBackgroundColor=Color.Black};browser=control;
    overlay.Prewarming=true;overlay.Bounds=new Rectangle(-10000,-10000,960,640);overlay.Opacity=0;
    // WebView2 needs a shown parent to finish initial creation.
    overlay.Controls.Add(control);overlay.Show();Initialize(control);
  }
  async void Initialize(WebView2 control) {
    try{
      var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(stateRoot,"WebView2"),new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required"));
      if(closing||browser!=control)return;
      await control.EnsureCoreWebView2Async(env);
      if(closing||browser!=control)return;
      trace.Write("webview-created");
      var web=control.CoreWebView2;
      web.IsMuted=true;
      web.Settings.AreDevToolsEnabled=false;
      web.Settings.IsStatusBarEnabled=false;
      web.Settings.AreDefaultContextMenusEnabled=false;
      web.NavigationStarting+=(s,e)=>{if(!e.Uri.StartsWith(new Uri(root+Path.DirectorySeparatorChar).AbsoluteUri,StringComparison.OrdinalIgnoreCase))e.Cancel=true;};
      web.NewWindowRequested+=(s,e)=>e.Handled=true;
      web.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
      web.ProcessFailed+=(s,e)=>{
        var kind=e.ProcessFailedKind;
        if(!closing&&browser==control&&OpeningPage.PlaybackFailed(kind))overlay.BeginInvoke((Action)(()=>{
          if(closing||browser!=control||rebuildAt!=DateTime.MaxValue)return;
          ready=false;rebuildAt=DateTime.UtcNow.AddSeconds(1);
          Log("renderer-process-failed "+kind);
          End("renderer-failed");
        }));
      };
      var opening=new OpeningPage(web,root,stateRoot,OpeningMedia.Read(stateRoot,preview?previewOpening:null,previewSkipAfter,previewPortrait));
      web.WebMessageReceived+=(s,e)=>{
        if(closing||browser!=control||rebuildAt!=DateTime.MaxValue)return;
        try{var m=json.Deserialize<Dictionary<string,object>>(e.WebMessageAsJson);if(!m.ContainsKey("type")||(string)m["type"]!="codex-opening")return;
          var a=(string)m["action"];
          if(a=="ready"){object duration;if(m.TryGetValue("durationMs",out duration))filmDuration=HandoffPolicy.Duration(Convert.ToDouble(duration)/1000);showWorkspaceReady=opening.ShowsWorkspaceReady;overlay.Hide();overlay.Opacity=1;ready=true;Log("renderer-ready");trace.Write("renderer-ready",new{durationSeconds=filmDuration,mode=opening.Mode});if(preview)BeginPreview();else if(pending!=IntPtr.Zero&&!playing)Begin();}
          else if(a=="first-frame"){firstFrame=true;trace.Write("first-frame",new{showToFrameMs=playClock.ElapsedMilliseconds});}
          else if(a=="assetError"&&!playing&&opening.Fallback()){ready=false;trace.Write("video-fallback");}
          else if(a=="complete"||a=="assetError"){if(a=="complete")trace.Write("frame-summary",StartupTrace.FrameMetrics(m));object automatic;End(m.TryGetValue("automatic",out automatic)&&true.Equals(automatic)?"auto-skipped":a);}
          else if(a=="reveal"&&playing){overlay.Opacity=Math.Max(.02,(preview?1:OpeningSplash.VisibleOpacity)*(1-Convert.ToDouble(m["amount"])));}
        }catch(Exception error){Log("message-error "+error.Message);}
      };
      await opening.Prepare(false);
      if(!closing&&browser==control&&rebuildAt==DateTime.MaxValue)opening.Navigate();
    }catch(Exception e){if(!closing&&browser==control&&rebuildAt==DateTime.MaxValue){ready=false;Log("renderer-error "+e.Message);End("renderer-error");}}
  }
  async void Begin() {
    if(!ready||playing||pending==IntPtr.Zero)return;
    if(NativeTriggerPolicy.Expired(pendingClock.Elapsed.TotalMilliseconds)){trace.Write("skip-late",new{waitMs=pendingClock.ElapsedMilliseconds,reason="startup-window-expired"});Log("skip-late "+pendingClock.ElapsedMilliseconds);pending=IntPtr.Zero;return;}
    Rectangle frame;if(!OpeningWindowPlacement.TryFrame(pending,out frame))return;
    if(!ForegroundFor(pending,GetForegroundWindow()))return;
    target=pending;pending=IntPtr.Zero;
    if(!IsWindow(target)||IsIconic(target))return;
    if(showWorkspaceReady&&testExe==null){
      uint pid;GetWindowThreadProcessId(target,out pid);
      try{using(var app=Process.GetProcessById((int)pid))workspaceLog=WorkspaceStartupLog.ForProcess(app);}
      catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
    }
    nextReadyPoll=0;overlay.ResetFocus();
    playing=true;firstFrame=false;playClock.Restart();began=DateTime.UtcNow;overlay.Prewarming=false;overlay.Opacity=OpeningSplash.VisibleOpacity;overlay.Bounds=frame;overlay.TopMost=true;trace.Write("overlay-shown",new{detectedToShowMs=pendingClock.ElapsedMilliseconds});
    bool focus=GetForegroundWindow()==target;
    var control=browser;
    try{
      overlay.Show(new Owner(target));if(focus){overlay.Activate();control.Focus();}
      await control.CoreWebView2.ExecuteScriptAsync("window.launcherUI.beginLaunch()");
      if(!closing&&playing&&browser==control)Log("playing");
    }catch(Exception e){if(!closing&&playing&&browser==control){Log(e.Message);End("start-error");}}
  }
  async void BeginPreview(){
    var area=Screen.PrimaryScreen.WorkingArea;int w=Math.Min(1280,area.Width-80),h=Math.Min(720,area.Height-80);
    overlay.Bounds=new Rectangle(area.Left+(area.Width-w)/2,area.Top+(area.Height-h)/2,w,h);
    playing=true;firstFrame=false;playClock.Restart();began=DateTime.UtcNow;overlay.Prewarming=false;overlay.ResetFocus();overlay.Show();overlay.Activate();browser.Focus();trace.Write("preview-shown");
    try{await browser.CoreWebView2.ExecuteScriptAsync("window.launcherUI.beginLaunch()");Log("playing");}catch(Exception e){Log(e.Message);End("start-error");}
  }
  void CheckWorkspaceReady(){
    if(!firstFrame||workspaceLog==null||playClock.ElapsedMilliseconds<nextReadyPoll)return;
    nextReadyPoll=playClock.ElapsedMilliseconds+250;
    try{
      var web=browser.CoreWebView2;
      if(web==null||!workspaceLog.Ready())return;
      workspaceLog=null;trace.Write("workspace-ready",new{source="codex-app-start"});
      web.ExecuteScriptAsync("window.launcherUI.workspaceReady()");
    }catch(IOException){}catch(UnauthorizedAccessException){}catch(InvalidOperationException){}catch(COMException){}
  }
  bool ForegroundFor(IntPtr window,IntPtr foreground){if(foreground==overlay.Handle)return true;uint a,b;GetWindowThreadProcessId(window,out a);GetWindowThreadProcessId(foreground,out b);return a!=0&&a==b;}
  void Follow(){
    if(!playing){
      if(pending!=IntPtr.Zero&&NativeTriggerPolicy.Expired(pendingClock.Elapsed.TotalMilliseconds)){trace.Write("skip-late",new{waitMs=pendingClock.ElapsedMilliseconds,reason=ready?"not-foreground":"renderer-not-ready"});Log("skip-late "+pendingClock.ElapsedMilliseconds);pending=IntPtr.Zero;}
      else if(ready&&pending!=IntPtr.Zero)Begin();
      return;
    }
    if(!preview){
      Rectangle frame;
      if(!OpeningWindowPlacement.TryFrame(target,out frame)){End("target-hidden");return;}
      if(overlay.Bounds!=frame)overlay.Bounds=frame;
      if(playClock.ElapsedMilliseconds>=HandoffPolicy.FocusSettleMs){
        var foreground=GetForegroundWindow();
        bool related=ForegroundFor(target,foreground);
        if(overlay.UpdateForeground(foreground,related)){
          uint foregroundPid;GetWindowThreadProcessId(foreground,out foregroundPid);
          trace.Write(related?"focus-restored":"focus-yielded",new{foregroundPid});
        }
      }
      if(!firstFrame&&playClock.ElapsedMilliseconds>HandoffPolicy.FirstFrameDeadlineMs){End("first-frame-timeout");return;}
      CheckWorkspaceReady();
    }
    if((DateTime.UtcNow-began).TotalSeconds>HandoffPolicy.Deadline(filmDuration))End("timeout");
  }
  void End(string reason){
    bool focus=GetForegroundWindow()==overlay.Handle;playing=false;workspaceLog=null;
    overlay.TopMost=false;overlay.Hide();overlay.Opacity=1;
    try{var web=browser==null?null:browser.CoreWebView2;if(web!=null){web.IsMuted=true;web.ExecuteScriptAsync("window.launcherUI?.stop()");}}
    catch(Exception error){Log("renderer-stop-error "+error.Message);}
    Log("end "+reason);trace.Write("ended",new{reason=reason,playMs=playClock.ElapsedMilliseconds});
    if(focus&&IsWindow(target))SetForegroundWindow(target);
    target=IntPtr.Zero;if(preview)ExitThread();
  }
  protected override void ExitThreadCore(){if(closing)return;closing=true;timer.Stop();stopSignal.Dispose();if(hook!=IntPtr.Zero)UnhookWinEvent(hook);if(foregroundHook!=IntPtr.Zero)UnhookWinEvent(foregroundHook);trace.Write("observer-exit");if(browser!=null)browser.Dispose();overlay.Dispose();base.ExitThreadCore();}
  [STAThread] static void Main(string[] args){
    if(args.Length<1)return;string test=null,previewOpening=null,previewPortrait=null;bool seed=false,preview=false;int previewSkipAfter=0;
    foreach(var a in args){if(a=="--seed-existing")seed=true;if(a=="--preview")preview=true;if(a.StartsWith("--test-exe="))test=Path.GetFullPath(a.Substring(11));if(a.StartsWith("--opening="))previewOpening=a.Substring(10);if(a.StartsWith("--skip-after="))previewSkipAfter=OpeningMedia.ParseSkipAfter(a.Substring(13));if(a.StartsWith("--portrait="))previewPortrait=a.Substring(11);}
    bool fresh;singleton=new Mutex(true,preview?"Local\\CodexOpeningObserverPreview":test==null?"Local\\CodexOpeningObserver":"Local\\CodexOpeningObserverTest",out fresh);if(!fresh)return;
    try{SetProcessDpiAwarenessContext(new IntPtr(-4));}catch{}
    Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
    Application.Run(new NativeStartupObserver(args[0],seed,test,preview,previewOpening,previewSkipAfter,previewPortrait));GC.KeepAlive(singleton);
  }
}
