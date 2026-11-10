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
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

class EnhancedLauncher:ApplicationContext {
  delegate bool EnumProc(IntPtr h,IntPtr data);
  [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc callback,IntPtr data);
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out RECT rect);
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int width,int height,uint flags);
  [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int command);
  [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
  [StructLayout(LayoutKind.Sequential)] struct RECT {public int left,top,right,bottom;}
  [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)] struct STARTUPINFO {public int cb;public string reserved,desktop,title;public uint x,y,w,h,cx,cy,fill,flags;public short show,reserved2;public IntPtr reservedPtr,input,output,error;}
  [StructLayout(LayoutKind.Sequential)] struct PROCESS_INFORMATION {public IntPtr process,thread;public uint pid,tid;}
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)] static extern bool CreateProcess(string app,StringBuilder command,IntPtr pa,IntPtr ta,bool inherit,uint flags,IntPtr env,string cwd,ref STARTUPINFO startup,out PROCESS_INFORMATION process);
  [DllImport("kernel32.dll")] static extern uint ResumeThread(IntPtr thread);
  [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
  readonly string root,state;
  readonly OpeningSplash splash=new OpeningSplash();
  readonly WebView2 browser=new WebView2();
  readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=100};
  readonly EventWaitHandle activate;
  readonly JavaScriptSerializer json=new JavaScriptSerializer();
  readonly Stopwatch startup=Stopwatch.StartNew();
  readonly Stopwatch filmClock=new Stopwatch();
  readonly StartupTrace trace;
  bool windowWasReady,backgroundWasReady;
  WorkspaceStartupLog workspaceLog;
  bool rendererReady,firstFrame,acquiredFocus;
  bool replayRequested,replaying,replayOnly;
  readonly bool detached;
  string rendererFailure;
  IntPtr foregroundBeforeShow,foregroundYieldedTo;
  double filmDuration=10;
  double? skippedAt;
  Process app,helper;string exe;bool preflightComplete,launching,started,playing,filmEnded,released,closing,revealAllowed,waitingShown;DateTime helperAttempt=DateTime.MinValue,statusRead=DateTime.MinValue;bool workspaceReady;IntPtr target;
  int port=19341;
  static Mutex singleton;
  TaskbarIdentity taskbar;IntPtr taskbarWindow;string taskbarIcon;DateTime taskbarAttempt=DateTime.MinValue;
  static string StateDirectory(){return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OpenAI","CodexOpening");}
  EnhancedLauncher(string directory):this(directory,null){}
  EnhancedLauncher(string directory,Process existing){
    detached=existing!=null;
    root=Path.GetFullPath(directory);state=StateDirectory();Directory.CreateDirectory(state);trace=new StartupTrace(state,detached?"startup-replay":"startup-enhanced");trace.Write("launcher-start");
    if(!detached)activate=new EventWaitHandle(false,EventResetMode.AutoReset,"Local\\CodexOpeningEnhancedActivate");
    foregroundBeforeShow=GetForegroundWindow();
    splash.Text="Codex 开屏";splash.FormBorderStyle=FormBorderStyle.None;splash.ShowInTaskbar=false;splash.StartPosition=FormStartPosition.Manual;splash.AutoScaleMode=AutoScaleMode.None;splash.BackColor=Color.Black;splash.Bounds=new Rectangle(-10000,-10000,960,640);splash.Opacity=0;
    browser.Dock=DockStyle.Fill;browser.DefaultBackgroundColor=Color.Black;splash.Controls.Add(browser);
    splash.FormClosing+=(s,e)=>{if(!closing){e.Cancel=true;if(playing){StartApp();Release("dismissed");}}};
    splash.Show();timer.Tick+=(s,e)=>Tick();timer.Start();
    if(detached){app=existing;started=preflightComplete=replaying=replayOnly=true;trace.Write("replay-request",new{pid=app.Id});PrepareRenderer();}
    else Initialize();
  }
  void Log(string text){try{File.AppendAllText(Path.Combine(state,detached?"replay.log":"enhanced.log"),DateTime.UtcNow.ToString("o")+" "+text+Environment.NewLine);}catch{}}
  void Status(string phase,string message=null){trace.Write(phase,new{pid=app==null?0:app.Id,port=port});if(detached)return;try{string file=Path.Combine(state,"enhanced-status.json"),temp=file+".tmp";File.WriteAllText(temp,json.Serialize(new{phase=phase,message=message,time=DateTime.UtcNow.ToString("o"),pid=app==null?0:app.Id,port=port}));if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);}catch{}}
  static Dictionary<string,object> Settings(string state){try{return new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(Path.Combine(state,"manager-settings.json")))??new Dictionary<string,object>();}catch{return new Dictionary<string,object>();}}
  static bool Option(Dictionary<string,object> settings,string name){object value;return settings.TryGetValue(name,out value)&&true.Equals(value);}
  static Process ManagedTarget(out bool replay){
    var json=new JavaScriptSerializer();
    string state=StateDirectory();Process target=null;
    replay=false;
    try{
      var session=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(Path.Combine(state,"managed-session.json")));
      int pid=Convert.ToInt32(session["pid"]);long ticks=Convert.ToInt64(session["startTicks"]);
      target=LaunchConnection.ManagedStoreProcess(pid,ticks,Process.GetCurrentProcess().SessionId);
      if(target==null)return null;
      string statusFile=Path.Combine(state,"enhanced-status.json");
      if(File.Exists(statusFile)){
        var status=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(statusFile));
        var phase=(string)status["phase"];int statusPid=Convert.ToInt32(status["pid"]);
        if((phase=="playing"||phase=="preparing-background")&&(statusPid==0||statusPid==pid)){target.Dispose();return null;}
      }
      var settings=Settings(state);
      replay=Option(settings,"Enabled")&&Option(settings,"ReplayOnEnhanced")&&OpenClientWindow(pid)==IntPtr.Zero;
      return target;
    }catch{if(target!=null)target.Dispose();return null;}
  }
  static string Shell(string script){var info=new ProcessStartInfo("powershell.exe","-NoProfile -NonInteractive -EncodedCommand "+Convert.ToBase64String(Encoding.Unicode.GetBytes(script))){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,WindowStyle=ProcessWindowStyle.Hidden};using(var p=Process.Start(info)){var output=p.StandardOutput.ReadToEndAsync();var error=p.StandardError.ReadToEndAsync();if(!p.WaitForExit(15000)){p.Kill();throw new Exception("系统查询超时，请稍后重试。");}Task.WaitAll(output,error);if(p.ExitCode!=0)throw new Exception("无法确认官方 Codex 安装或本机接口。");return output.Result.Trim();}}
  void Preflight(){
    var flavor=Environment.GetEnvironmentVariable("BUILD_FLAVOR");if(!String.IsNullOrEmpty(flavor)&&flavor!="prod")throw new Exception("当前环境指定了非生产 BUILD_FLAVOR；请恢复生产环境后重试。");
    if(!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("CODEX_ELECTRON_USER_DATA_PATH")))throw new Exception("检测到自定义 Codex 用户目录，请先使用普通入口。本版本增强启动仅适配官方默认生产配置。");
    var result=Shell("$p=Get-AppxPackage -Name OpenAI.Codex | Select-Object -First 1; if(!$p -or $p.SignatureKind -ne 'Store' -or $p.Status -ne 'Ok'){exit 2}; [pscustomobject]@{path=(Join-Path $p.InstallLocation 'app\\ChatGPT.exe');version=[string]$p.Version}|ConvertTo-Json -Compress");
    var info=json.Deserialize<Dictionary<string,object>>(result);exe=Path.GetFullPath((string)info["path"]);if(!File.Exists(exe))throw new Exception("未找到官方 Codex 程序。");Log("official-version "+info["version"]);
    var listeners=Shell("$r=@(Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue | Where-Object {$_.LocalPort -ge 19341 -and $_.LocalPort -le 19360}); ConvertTo-Json -Compress -InputObject @($r|ForEach-Object {[pscustomobject]@{address=$_.LocalAddress;pid=$_.OwningProcess;port=$_.LocalPort}}); exit 0");
    var rows=json.Deserialize<List<Dictionary<string,object>>>(listeners);foreach(var row in rows){int candidate=Convert.ToInt32(row["port"]);if((string)row["address"]!="127.0.0.1"||rows.Any(r=>Convert.ToInt32(r["port"])==candidate&&(string)r["address"]!="127.0.0.1"))continue;var p=LaunchConnection.OfficialProcess(Convert.ToInt32(row["pid"]),exe,Process.GetCurrentProcess().SessionId);if(p==null){Log("skip-unavailable-owner port="+candidate);continue;}if(app!=null){p.Dispose();throw new Exception("发现多个增强连接，请先正常退出多余的 Codex 会话再试。");}app=p;port=candidate;}
    if(app!=null)return;
    bool nativeRunning=false;int sessionId=Process.GetCurrentProcess().SessionId;
    foreach(var candidate in Process.GetProcessesByName("ChatGPT"))using(candidate){
      var p=LaunchConnection.OfficialProcess(candidate.Id,exe,sessionId);if(p==null)continue;
      nativeRunning=true;
      if(MainWindow(p.Id,true)!=IntPtr.Zero){app=p;replayOnly=true;return;}
      p.Dispose();
    }
    if(nativeRunning)throw new InvalidOperationException("Codex 已通过普通入口运行，当前没有背景接口。请保存工作并从托盘完全退出，再使用增强入口；程序不会强行关闭它。");
    var node=Path.Combine(Path.GetDirectoryName(exe),"resources","cua_node","bin","node.exe");if(!File.Exists(node))throw new Exception("当前 Codex 缺少背景运行组件，可继续使用原生开屏入口。");
    port=LaunchConnection.AvailablePort(Enumerable.Range(19341,20));Log("selected-loopback-port "+port);
  }
  async void Initialize(){
    try{
      Status("checking");
      var settings=Settings(state);
      bool animationEnabled=Option(settings,"Enabled");
      replayRequested=animationEnabled&&Option(settings,"ReplayOnEnhanced");
      var preflight=Task.Run((Action)Preflight);
      if(animationEnabled)PrepareRenderer();
      await preflight;if(closing)return;preflightComplete=true;trace.Write("preflight-ready",new{port=port,reusing=app!=null});
      if(app!=null){
        started=true;
        if(!replayOnly){MarkManaged();StartHelper();}
        if(replayRequested&&OpenClientWindow(app.Id)==IntPtr.Zero){
          replaying=true;trace.Write("replay-request",new{pid=app.Id});
          if(rendererFailure!=null)RendererUnavailable(rendererFailure);else Begin();
        }else{BringForward(app);Release(replayOnly?"reused-native":"reused");}
        return;
      }
      if(!animationEnabled){StartApp();Release("animation-disabled");return;}
      if(rendererFailure!=null){RendererUnavailable(rendererFailure);return;}
      Begin();
    }catch(Exception e){if(closing)return;Log("start-error "+e.Message);if(preflightComplete&&app==null)StartApp();Release("failed");Status("failed",e.Message);MessageBox.Show(e.Message,"Codex 增强启动",MessageBoxButtons.OK,MessageBoxIcon.Information);if(!preflightComplete||app==null)ExitThread();}
  }
  async void PrepareRenderer(){
    try{
      var env=await CoreWebView2Environment.CreateAsync(null,Path.Combine(state,"EnhancedWebView2"),new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required"));if(closing||released)return;
      await browser.EnsureCoreWebView2Async(env);if(closing||released)return;trace.Write("webview-created");
      browser.CoreWebView2.IsMuted=true;
      browser.CoreWebView2.Settings.AreDevToolsEnabled=false;browser.CoreWebView2.Settings.AreDefaultContextMenusEnabled=false;browser.CoreWebView2.Settings.IsStatusBarEnabled=false;
      browser.CoreWebView2.NavigationStarting+=(s,e)=>{if(!e.Uri.StartsWith(new Uri(root+Path.DirectorySeparatorChar).AbsoluteUri,StringComparison.OrdinalIgnoreCase))e.Cancel=true;};
      browser.CoreWebView2.NewWindowRequested+=(s,e)=>e.Handled=true;
      browser.CoreWebView2.PermissionRequested+=(s,e)=>e.State=CoreWebView2PermissionState.Deny;
      browser.CoreWebView2.ProcessFailed+=(s,e)=>{
        var kind=e.ProcessFailedKind;
        if(!closing&&!released&&OpeningPage.PlaybackFailed(kind))splash.BeginInvoke((Action)(()=>{
          if(closing||released)return;
          Log("renderer-process-failed "+kind);
          RendererUnavailable("renderer-failed");
        }));
      };
      var opening=new OpeningPage(browser.CoreWebView2,root,state,OpeningMedia.Read(state));
      browser.CoreWebView2.WebMessageReceived+=(s,e)=>{try{
        if(closing||released)return;
        var m=json.Deserialize<Dictionary<string,object>>(e.WebMessageAsJson);if(!m.ContainsKey("type")||(string)m["type"]!="codex-opening")return;var action=(string)m["action"];
        if(action=="ready"){object duration;if(m.TryGetValue("durationMs",out duration))filmDuration=HandoffPolicy.Duration(Convert.ToDouble(duration)/1000);rendererReady=true;trace.Write("renderer-ready",new{durationSeconds=filmDuration,mode=opening.Mode});Begin();}
        else if(action=="first-frame"&&playing&&!firstFrame){firstFrame=true;trace.Write("first-frame",new{showToFrameMs=filmClock.ElapsedMilliseconds});StartApp();}
        else if(action=="complete"&&playing)FinishFilm(m);
        else if(action=="assetError"){rendererReady=false;if(!started&&!playing&&opening.Fallback())trace.Write("video-fallback");else RendererUnavailable("asset-fallback");}
        else if(action=="reveal"&&playing&&HandoffPolicy.CanReveal(workspaceReady,target!=IntPtr.Zero))splash.Opacity=Math.Max(.03,OpeningSplash.VisibleOpacity*(1-Convert.ToDouble(m["amount"])));
      }catch(Exception error){Log("message-error "+error.Message);}};
      await opening.Prepare(true);if(closing||released)return;opening.Navigate();
    }catch(Exception e){if(closing||released)return;Log("renderer-error "+e.Message);RendererUnavailable("renderer-fallback");}
  }
  void FinishFilm(Dictionary<string,object> message){
    if(!filmEnded)trace.Write("frame-summary",StartupTrace.FrameMetrics(message));
    filmEnded=true;
    if(message.ContainsKey("skipped")&&(bool)message["skipped"]&&!skippedAt.HasValue){
      skippedAt=filmClock.Elapsed.TotalSeconds;object automatic;trace.Write("skip-requested",new{automatic=message.TryGetValue("automatic",out automatic)&&true.Equals(automatic)});
      if(replaying){Release("skipped");return;}
    }
    StartApp();
  }
  void RendererUnavailable(string reason){
    rendererFailure=reason;
    if(!preflightComplete||released||closing)return;
    StartApp();Release(reason);
  }
  async void Begin(){
    if(!preflightComplete||!rendererReady||(app!=null&&!replaying)||playing||released||closing)return;
    if(replaying&&OpenClientWindow(app.Id)!=IntPtr.Zero){Release("reused");return;}
    foregroundBeforeShow=GetForegroundWindow();
    splash.Hide();splash.Prewarming=false;
    splash.Bounds=OpeningWindowPlacement.Recall(splash);
    splash.Opacity=OpeningSplash.VisibleOpacity;splash.TopMost=true;
    playing=true;filmClock.Restart();splash.Show();splash.Activate();browser.Focus();
    Status("playing");
    try{
      string result=await browser.CoreWebView2.ExecuteScriptAsync((replaying?"window.launcherUI.allowReveal();":"")+"window.launcherUI.beginLaunch()");
      if(result!="true"&&!released&&!closing)RendererUnavailable("animation-fallback");
    }catch(Exception e){if(!closing&&!released){Log("animation-start-error "+e.Message);RendererUnavailable("animation-fallback");}}
  }
  void MarkManaged(){string file=Path.Combine(state,"managed-session.json"),temp=file+".tmp";File.WriteAllText(temp,json.Serialize(new{pid=app.Id,startTicks=app.StartTime.ToUniversalTime().Ticks.ToString(),launcherPid=Process.GetCurrentProcess().Id,port=port}));if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);}
  void StartApp(){
    if(started||launching||exe==null||closing)return;launching=true;
    try{
      var profile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Codex","web","Codex");
      var command=new StringBuilder("\""+exe+"\" --remote-debugging-address=127.0.0.1 --remote-debugging-port="+port+" --user-data-dir=\""+profile+"\"");
      var si=new STARTUPINFO{cb=Marshal.SizeOf(typeof(STARTUPINFO)),flags=1,show=1};PROCESS_INFORMATION pi;
      if(!CreateProcess(exe,command,IntPtr.Zero,IntPtr.Zero,false,4,IntPtr.Zero,Path.GetDirectoryName(exe),ref si,out pi))throw new Exception("官方 Codex 启动失败："+Marshal.GetLastWin32Error());
      try{app=Process.GetProcessById((int)pi.pid);started=true;MarkManaged();trace.Write("client-created",new{pid=app.Id,port=port});}finally{ResumeThread(pi.thread);CloseHandle(pi.thread);CloseHandle(pi.process);}
      StartHelper();Log("started "+app.Id);Status("preparing-background");
    }catch(Exception e){Log("launch-error "+e.Message);Release("launch-failed");MessageBox.Show(e.Message,"Codex 增强启动");if(app==null)ExitThread();}finally{launching=false;}
  }
  void StartHelper(){if(app==null||app.HasExited||helper!=null&&!helper.HasExited)return;helperAttempt=DateTime.UtcNow;try{var node=Path.Combine(Path.GetDirectoryName(exe),"resources","cua_node","bin","node.exe");var info=new ProcessStartInfo(node,"\""+Path.Combine(root,"extension","background-only.mjs")+"\" \""+root+"\" \""+state+"\" "+app.Id+" enhanced-background-status.json "+port){UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardError=true,WindowStyle=ProcessWindowStyle.Hidden};foreach(var name in new[]{"HTTP_PROXY","HTTPS_PROXY","ALL_PROXY","NODE_USE_ENV_PROXY"})info.EnvironmentVariables.Remove(name);helper=Process.Start(info);helper.ErrorDataReceived+=(s,e)=>{if(!String.IsNullOrEmpty(e.Data))Log("helper "+e.Data.Substring(0,Math.Min(500,e.Data.Length)));};helper.BeginErrorReadLine();}catch(Exception e){Log("background-error "+e.Message);}}
  IntPtr MainWindow(){return app==null?IntPtr.Zero:MainWindow(app.Id,false);}
  static IntPtr MainWindow(int appId,bool includeHidden,bool includeSmall=false){
    IntPtr found=IntPtr.Zero;
    int minWidth=includeHidden||includeSmall?300:650,minHeight=includeHidden||includeSmall?200:400;
    EnumWindows((h,d)=>{
      uint pid;GetWindowThreadProcessId(h,out pid);RECT r;
      if(pid!=appId||!OpeningWindowPlacement.IsPrimaryClientWindow(h))return true;
      bool minimized=IsIconic(h);
      if(!includeHidden&&(minimized||!IsWindowVisible(h)))return true;
      if(!minimized&&(!GetWindowRect(h,out r)||r.right-r.left<minWidth||r.bottom-r.top<minHeight))return true;
      found=h;return !includeHidden&&!includeSmall;
    },IntPtr.Zero);
    return found;
  }
  static IntPtr OpenClientWindow(int pid){return MainWindow(pid,false,true);}
  static void BringForward(Process client){
    if(client==null)return;
    try{
      client.Refresh();if(client.HasExited)return;
      var h=OpenClientWindow(client.Id);
      if(h==IntPtr.Zero)h=MainWindow(client.Id,true);
      uint pid;
      if(h==IntPtr.Zero||GetWindowThreadProcessId(h,out pid)==0||pid!=client.Id||!OpeningWindowPlacement.IsPrimaryClientWindow(h))return;
      if(IsIconic(h))ShowWindowAsync(h,9);
      else if(!IsWindowVisible(h))ShowWindowAsync(h,5);
      SetForegroundWindow(h);
    }catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
  }
  void Tick(){
    if(closing)return;
    if(preflightComplete&&activate!=null&&activate.WaitOne(0)&&!playing)BringForward(app);
    if(playing&&!filmEnded&&!firstFrame&&filmClock.ElapsedMilliseconds>=HandoffPolicy.FirstFrameDeadlineMs){StartApp();Release("first-frame-timeout");return;}
    if(!started){
      if(!playing&&preflightComplete&&exe!=null&&startup.Elapsed.TotalSeconds>8){StartApp();Release("prewarm-timeout");}
      return;
    }
    if(app==null||app.HasExited){Release("client-exit");ExitThread();return;}
    if(replaying&&!playing&&!released&&startup.Elapsed.TotalSeconds>8){Release("prewarm-timeout");return;}
    if(!replayOnly||playing)UpdateClient();
    if(!playing)return;
    if(replaying&&(target!=IntPtr.Zero||OpenClientWindow(app.Id)!=IntPtr.Zero)){Release("reused");return;}
    Rectangle frame;
    bool windowVisible=OpeningWindowPlacement.TryFrame(target,out frame);
    bool canReveal=HandoffPolicy.CanReveal(workspaceReady,windowVisible);
    if(!replaying&&target==IntPtr.Zero&&IsIconic(MainWindow(app.Id,true))){Release("client-minimized");return;}
    if(canReveal&&splash.Bounds!=frame)splash.Bounds=frame;
    if((canReveal||replaying&&workspaceReady)&&!revealAllowed&&(firstFrame||filmEnded)&&browser.CoreWebView2!=null){
      revealAllowed=true;browser.CoreWebView2.ExecuteScriptAsync("window.launcherUI.allowReveal();window.launcherUI.workspaceReady?.()");
    }
    var foreground=GetForegroundWindow();uint foregroundPid=0;
    if(foreground!=IntPtr.Zero)GetWindowThreadProcessId(foreground,out foregroundPid);
    if(!KeepPlayingForFocus(foreground,foregroundPid))return;
    if(replaying){
      if(filmEnded||filmClock.Elapsed.TotalSeconds>=HandoffPolicy.Deadline(filmDuration))Release(filmEnded?"replay-complete":"replay-timeout");
      return;
    }
    if(HandoffPolicy.Release(filmClock.Elapsed.TotalSeconds,filmEnded,canReveal,filmDuration,skippedAt)){Release(filmEnded&&canReveal?"ready":"handoff-timeout");return;}
    if(filmEnded&&!waitingShown&&browser.CoreWebView2!=null){waitingShown=true;trace.Write("waiting-for-workspace");browser.CoreWebView2.ExecuteScriptAsync("window.launcherUI.waiting()");}
  }
  bool KeepPlayingForFocus(IntPtr foreground,uint foregroundPid){
    bool related=foreground==splash.Handle||foregroundPid==app.Id;
    if(filmClock.ElapsedMilliseconds>=HandoffPolicy.FocusSettleMs)acquiredFocus|=related;
    if(HandoffPolicy.FocusLeft(filmClock.Elapsed.TotalMilliseconds,acquiredFocus,foreground!=IntPtr.Zero&&!related,foreground==foregroundBeforeShow)){
      if(replaying){Release("focus-left");return false;}
      if(foregroundYieldedTo!=foreground){
        // Let the foreground app cover the splash without ending a cold-start handoff.
        const uint keepBoundsNoActivate=0x0001|0x0002|0x0010;
        splash.TopMost=false;
        if(!SetWindowPos(splash.Handle,foreground,0,0,0,0,keepBoundsNoActivate))
          SetWindowPos(splash.Handle,new IntPtr(1),0,0,0,0,keepBoundsNoActivate);
        foregroundYieldedTo=foreground;
        trace.Write("focus-yielded",new{foregroundPid,workspaceReady});
      }
    }else if(related&&foregroundYieldedTo!=IntPtr.Zero){
      foregroundYieldedTo=IntPtr.Zero;splash.TopMost=true;
      trace.Write("focus-restored",new{foregroundPid,workspaceReady});
    }
    return true;
  }
  void UpdateClient(){
    target=MainWindow();if(target!=IntPtr.Zero&&!windowWasReady){windowWasReady=true;trace.Write("client-window-ready",new{pid=app.Id});}
    if(!replayOnly&&target!=IntPtr.Zero&&target!=taskbarWindow&&DateTime.UtcNow-taskbarAttempt>TimeSpan.FromSeconds(5)){
      taskbarAttempt=DateTime.UtcNow;
      try{if(taskbar!=null){taskbar.Dispose();taskbar=null;}string install=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","CodexOpening");taskbarIcon=TaskbarIdentity.CacheOfficialIcon(exe,Path.Combine(install,"icons"));taskbar=new TaskbarIdentity(target,app.Id,taskbarIcon,"\""+Path.Combine(install,"CodexOpening.exe")+"\" --launch");taskbarWindow=target;Log("taskbar-icon-applied");}catch(Exception e){Log("taskbar-icon-error "+e.Message);}
    }
    if(DateTime.UtcNow-statusRead>TimeSpan.FromMilliseconds(playing?250:1000)){
      statusRead=DateTime.UtcNow;
      if(playing&&!workspaceReady&&(target!=IntPtr.Zero||replaying)){
        try{
          if(workspaceLog==null)workspaceLog=WorkspaceStartupLog.ForProcess(app);
          if(workspaceLog.Ready())MarkWorkspaceReady("codex-app-start");
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(InvalidOperationException){}
      }
      if(replayOnly)return;
      try{
        var f=Path.Combine(state,"enhanced-background-status.json");
        if(File.Exists(f)&&File.GetLastWriteTimeUtc(f)>=app.StartTime.ToUniversalTime()){
          var m=json.Deserialize<Dictionary<string,object>>(File.ReadAllText(f));
          if(Convert.ToInt32(m["pid"])==app.Id){
            if(playing&&!workspaceReady&&m.ContainsKey("workspaceReady")&&true.Equals(m["workspaceReady"])){
              MarkWorkspaceReady("chat-editor");
            }
            var status=(string)m["state"];
            if(!backgroundWasReady&&(status=="applied"||status=="video-error")){
              backgroundWasReady=true;trace.Write("background-ready",new{pid=app.Id});
            }
          }
        }
      }catch{}
      if((helper==null||helper.HasExited)&&DateTime.UtcNow-helperAttempt>TimeSpan.FromSeconds(5))StartHelper();
    }
  }
  void MarkWorkspaceReady(string source){
    workspaceReady=true;
    trace.Write("workspace-ready",new{pid=app.Id,source=source});
  }
  void Release(string reason){
    if(released)return;
    released=true;playing=false;
    var foreground=GetForegroundWindow();bool focus=foreground==splash.Handle;
    splash.TopMost=false;splash.Hide();Log("release "+reason);Status(reason);
    try{var web=browser.CoreWebView2;if(web!=null){web.IsMuted=true;web.ExecuteScriptAsync("window.launcherUI?.stop()");}}
    catch(Exception error){Log("renderer-stop-error "+error.Message);}
    // One film per enhanced session. Dispose outside the WebView message callback.
    splash.BeginInvoke((Action)(()=>{if(closing)return;if(replayOnly)ExitThread();else if(!browser.IsDisposed)browser.Dispose();}));
    if((focus||replaying&&(foreground==foregroundBeforeShow||foreground==IntPtr.Zero))&&reason!="client-minimized"&&reason!="focus-left"&&reason!="client-exit")BringForward(app);
  }
  protected override void ExitThreadCore(){closing=true;timer.Stop();if(activate!=null)activate.Dispose();if(taskbar!=null)taskbar.Dispose();try{if(helper!=null&&!helper.HasExited)helper.StandardInput.WriteLine("stop");}catch{}browser.Dispose();splash.Dispose();if(app!=null)app.Dispose();base.ExitThreadCore();}
  static void Run(string root,Process existing){
    Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
    Application.Run(existing==null?new EnhancedLauncher(root):new EnhancedLauncher(root,existing));
  }
  [STAThread] static void Main(string[] args){
    if(args.Length==1&&args[0]=="--self-test"){HandoffPolicy.Verify();WorkspaceStartupLog.Verify();OpeningWindowPlacement.Verify();return;}
    if(args.Length!=1)return;
    try{SetProcessDpiAwarenessContext(new IntPtr(-4));}catch{}
    bool fresh;singleton=new Mutex(true,"Local\\CodexOpeningEnhanced",out fresh);
    if(fresh)Run(args[0],null);
    else{
      bool replay;
      using(var existing=ManagedTarget(out replay)){
        if(existing==null){using(var ev=new EventWaitHandle(false,EventResetMode.AutoReset,"Local\\CodexOpeningEnhancedActivate"))ev.Set();}
        else if(!replay)BringForward(existing);
        else{
          // A new build can replay even when the earlier launcher still owns the session.
          bool first;using(var guard=new Mutex(true,"Local\\CodexOpeningEnhancedReplay",out first)){
            if(first)Run(args[0],existing);
          }
        }
      }
    }
    GC.KeepAlive(singleton);
  }
}
