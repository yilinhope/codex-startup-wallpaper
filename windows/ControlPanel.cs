/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyProduct("Codex Opening")]
class OpeningSettings {int transparency=92;string wallpaper="classic",custom,videoWallpaper;public OpeningSettings(){GlassEnabled=true;SoundEnabled=true;} public bool SoundEnabled {get;set;} public bool Enabled {get;set;} public bool StartWithWindows {get;set;} public bool BackgroundEnabled {get;set;} public bool GlassEnabled {get;set;} public string CustomWallpaper {get{return custom;}set{custom=WallpaperLibrary.ValidName(value)?value:null;}} public string Wallpaper {get{return wallpaper;}set{wallpaper=value=="custom"||value=="video"?value:"classic";}} public int BackgroundTransparency {get{return transparency;}set{transparency=Math.Max(0,Math.Min(100,value));}}
  public string VideoWallpaper {get{return videoWallpaper;}set{videoWallpaper=OpeningMedia.ValidName(value)?value:null;}}
  public string MediaDirectory {get;set;}
  public string[] PreviousMediaDirectories {get;set;}
  public bool CoverInput {get;set;}
  public bool CoverSidebar {get;set;}
  public bool ReadingBackdrop {get;set;}
  public bool ReplayOnEnhanced {get;set;}
  int videoSkipAfterSeconds;
  public int VideoSkipAfterSeconds {get{return videoSkipAfterSeconds;}set{videoSkipAfterSeconds=Math.Max(0,value);}}
  string openingMode=OpeningMedia.Dossier,customOpening,customPortrait;
  public string CustomPortrait {get{return customPortrait;}set{customPortrait=MediaStorage.ValidImageName(value)?value:null;}}
  public string OpeningMode {get{return openingMode;}set{openingMode=OpeningMedia.Normalize(value);}}
  public string CustomOpening {get{return customOpening;}set{customOpening=OpeningMedia.ValidName(value)?value:null;}}
}
static class UiShape {
  public static readonly Color Ink=Color.FromArgb(35,31,52), Muted=Color.FromArgb(97,90,117),
    Accent=Color.FromArgb(88,69,191), AccentDark=Color.FromArgb(72,54,162), Tint=Color.FromArgb(233,228,252),
    Rail=Color.FromArgb(244,241,250), Border=Color.FromArgb(229,224,239);
  public static GraphicsPath Round(Rectangle r,int radius){var p=new GraphicsPath();int d=radius*2;p.AddArc(r.Left,r.Top,d,d,180,90);p.AddArc(r.Right-d,r.Top,d,d,270,90);p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.Left,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;}
}
class SettingsTab : RadioButton {
  bool hover;
  public SettingsTab(){AutoSize=false;Cursor=Cursors.Hand;SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);}
  protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
  protected override void OnMouseLeave(EventArgs e){hover=false;Invalidate();base.OnMouseLeave(e);}
  protected override void OnCheckedChanged(EventArgs e){base.OnCheckedChanged(e);Invalidate();}
  protected override void OnPaint(PaintEventArgs e){
    e.Graphics.Clear(BackColor);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
    if(Checked||hover)using(var path=UiShape.Round(new Rectangle(0,0,Width-1,Height-1),8))
      using(var fill=new SolidBrush(Checked?UiShape.Tint:Color.White))e.Graphics.FillPath(fill,path);
    var text=Rectangle.Inflate(ClientRectangle,-13,0);
    TextRenderer.DrawText(e.Graphics,Text,Font,text,Checked?UiShape.AccentDark:UiShape.Ink,TextFormatFlags.Left|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
    if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(ClientRectangle,-4,-4));
  }
}
class SwitchControl : CheckBox {
  public SwitchControl(){AutoSize=false;Size=new Size(46,28);Cursor=Cursors.Hand;SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);}
  protected override void OnPaint(PaintEventArgs e){e.Graphics.Clear(BackColor);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;int height=Height*4/5, width=Width*9/10, top=(Height-height)/2, dot=height*3/4, gap=(height-dot)/2;var track=new Rectangle((Width-width)/2,top,width,height);using(var path=UiShape.Round(track,height/2))using(var brush=new SolidBrush(!Enabled?UiShape.Border:Checked?UiShape.Accent:Color.FromArgb(136,129,153))){e.Graphics.FillPath(brush,path);}using(var brush=new SolidBrush(Color.White)){e.Graphics.FillEllipse(brush,Checked?track.Right-dot-gap:track.Left+gap,top+gap,dot,dot);}if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(ClientRectangle,-1,-1));}
  protected override void OnCheckedChanged(EventArgs e){base.OnCheckedChanged(e);Invalidate();}
  protected override void OnEnabledChanged(EventArgs e){base.OnEnabledChanged(e);Invalidate();}
}
class ActionButton : Button {
  public bool Primary;
  bool hover;
  public ActionButton(){FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;Cursor=Cursors.Hand;Size=new Size(112,40);SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);}
  protected override void OnMouseEnter(EventArgs e){hover=true;Invalidate();base.OnMouseEnter(e);}
  protected override void OnMouseLeave(EventArgs e){hover=false;Invalidate();base.OnMouseLeave(e);}
  protected override void OnPaint(PaintEventArgs e){e.Graphics.Clear(BackColor);e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;Color bg=!Enabled?UiShape.Rail:Primary?(hover?UiShape.AccentDark:UiShape.Accent):(hover?UiShape.Tint:Color.White);using(var path=UiShape.Round(new Rectangle(0,0,Width-1,Height-1),8))using(var brush=new SolidBrush(bg))using(var pen=new Pen(Primary&&Enabled?bg:UiShape.Border)){e.Graphics.FillPath(brush,path);e.Graphics.DrawPath(pen,path);}TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,Enabled?(Primary?Color.White:UiShape.Ink):SystemColors.GrayText,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(e.Graphics,Rectangle.Inflate(ClientRectangle,-5,-5));}
}
partial class ControlPanel : Form {
  const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
  const string RunName="CodexOpeningObserver";
  static readonly string StateRoot=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OpenAI","CodexOpening");
  static string InstallRoot;
  static string InstalledExe {get{return Path.Combine(InstallRoot,AppUpdate.InstallerName);}}
  static readonly bool LiteEdition=AppUpdate.IsLite(FileVersionInfo.GetVersionInfo(Assembly.GetExecutingAssembly().Location));
  static readonly string SettingsFile=Path.Combine(StateRoot,"manager-settings.json");
  static readonly JavaScriptSerializer Json=new JavaScriptSerializer();
  static string payloadRoot;
  static bool packageLocationChanged;
  static Mutex settingsMutex;
  readonly CheckBox enabled=new SwitchControl{Text="启用自动开屏",AccessibleName="启用自动开屏"};
  readonly CheckBox autoStart=new SwitchControl{Text="登录 Windows 后自动运行",AccessibleName="登录 Windows 后自动运行"};
  readonly CheckBox background=new SwitchControl{Text="聊天区背景",AccessibleName="聊天区背景"};
  readonly CheckBox glass=new SwitchControl{Text="聊天区玻璃效果",AccessibleName="聊天区玻璃效果"};
  readonly TrackBar transparency=new TrackBar{Minimum=0,Maximum=100,Value=92,TickStyle=TickStyle.None,SmallChange=1,LargeChange=10,AutoSize=false,Size=new Size(476,28),AccessibleName="背景透明度，0 为完整显示，100 为完全透明"};
  readonly Label transparencyValue=new Label{AutoSize=true};
  readonly ComboBox wallpaper=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,Size=new Size(354,30),AccessibleName="聊天区壁纸"};
  readonly PictureBox wallpaperPreview=new PictureBox{Size=new Size(112,76),SizeMode=PictureBoxSizeMode.CenterImage,BackColor=Color.FromArgb(247,246,250),AccessibleName="所选壁纸缩略图"};
  readonly Label videoBadge=new Label{Size=new Size(112,76),Text="视频",TextAlign=ContentAlignment.MiddleCenter,BackColor=Color.FromArgb(247,246,250),ForeColor=Color.FromArgb(88,68,125),Visible=false};
  readonly Label wallpaperHint=new Label{AutoSize=false,Size=new Size(344,36),ForeColor=Color.FromArgb(100,87,118)};
  string customWallpaper;
  string videoWallpaper;
  bool importingImage;
  readonly Label backgroundStatus=new Label{AutoSize=true,Padding=new Padding(8,3,8,3),Margin=new Padding(0,0,10,0)};
  readonly Label backgroundDetail=new Label{AutoSize=true,Padding=new Padding(0,3,0,3),Margin=Padding.Empty,ForeColor=UiShape.Muted};
  readonly Label status=new Label{AutoSize=true};
  readonly Label notice=new Label{AutoSize=true,MaximumSize=new Size(430,0)};
  DateTime reportedLaunchFailure=DateTime.MinValue;
  readonly System.Windows.Forms.Timer timer=new System.Windows.Forms.Timer{Interval=1000};

  static string GetRun(){using(var k=Registry.CurrentUser.OpenSubKey(RunKey))return k==null?null:k.GetValue(RunName) as string;}
  static OpeningSettings ReadSettings(){
    if(File.Exists(SettingsFile))return new JavaScriptSerializer().Deserialize<OpeningSettings>(File.ReadAllText(SettingsFile));
    return new OpeningSettings{Enabled=GetRun()!=null,StartWithWindows=GetRun()!=null};
  }
  static bool IsOwned(Process p){
    try{var path=p.MainModule.FileName;var old=GetRun()??"";return path.StartsWith(InstallRoot+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||old.StartsWith("\""+path+"\"",StringComparison.OrdinalIgnoreCase);}catch{return false;}
  }
  static bool Running(){foreach(var p in Process.GetProcessesByName("CodexOpeningObserver")){using(p){if(IsOwned(p))return true;}}return false;}
  static void StopObserver(){
    EventWaitHandle signal;
    if(EventWaitHandle.TryOpenExisting("Local\\CodexOpeningObserverStop",out signal)){using(signal)signal.Set();}
    foreach(var p in Process.GetProcessesByName("CodexOpeningObserver")){using(p){if(IsOwned(p)&&!p.WaitForExit(3000))p.Kill();}}
  }
  static void StartObserver(bool seed){
    if(Running())return;
    Process.Start(new ProcessStartInfo(Path.Combine(payloadRoot,"CodexOpeningObserver.exe"),"\""+payloadRoot+"\""+(seed?" --seed-existing":"")){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=payloadRoot});
  }
  static void WriteSettings(OpeningSettings value){
    Directory.CreateDirectory(StateRoot);
    var temp=SettingsFile+".tmp";File.WriteAllText(temp,new JavaScriptSerializer().Serialize(value));
    if(File.Exists(SettingsFile))File.Replace(temp,SettingsFile,null);else File.Move(temp,SettingsFile);
  }
  static void Apply(OpeningSettings value){
    var previous=ReadSettings();
    bool changed=previous.CustomPortrait!=value.CustomPortrait||previous.OpeningMode!=value.OpeningMode||(value.OpeningMode==OpeningMedia.Custom&&previous.CustomOpening!=value.CustomOpening)||
      (value.OpeningMode!=OpeningMedia.Dossier&&previous.VideoSkipAfterSeconds!=value.VideoSkipAfterSeconds);
    WriteSettings(value);
    using(var key=Registry.CurrentUser.CreateSubKey(RunKey)){
      if(value.Enabled&&value.StartWithWindows)key.SetValue(RunName,"\""+InstalledExe+"\" --background",RegistryValueKind.String);
      else key.DeleteValue(RunName,false);
    }
    if(!value.Enabled)StopObserver();else if(changed){StopObserver();StartObserver(true);}else EnsureObserverVersion();
  }
  static byte[] Payload(){using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("opening-payload.zip")){if(stream==null)throw new Exception("程序资源不完整，请重新下载。");using(var ms=new MemoryStream()){stream.CopyTo(ms);return ms.ToArray();}}}
  static string Hash(byte[] bytes){using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();}
  static string Extract(){
    var bytes=Payload();var hash=Hash(bytes);var destination=Path.Combine(InstallRoot,"releases",hash.Substring(0,16)+(LiteEdition?"-lite":"-full"));
    var marker=Path.Combine(destination,".complete");
    if(File.Exists(marker)){File.SetLastWriteTimeUtc(marker,DateTime.UtcNow);return destination;}
    Directory.CreateDirectory(destination);
    using(var archive=new ZipArchive(new MemoryStream(bytes),ZipArchiveMode.Read)){
      foreach(var entry in archive.Entries){
        var target=Path.GetFullPath(Path.Combine(destination,entry.FullName));
        if(!target.StartsWith(destination+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new Exception("资源路径无效。");
        if(String.IsNullOrEmpty(entry.Name)){Directory.CreateDirectory(target);continue;}
        Directory.CreateDirectory(Path.GetDirectoryName(target));using(var source=entry.Open())using(var output=File.Create(target))source.CopyTo(output);
      }
    }
    File.WriteAllText(marker,hash);return destination;
  }
  static string PreparePackage(bool install,bool chooseLocation=false){
    using(var gate=new Mutex(false,"Local\\CodexOpeningInstall")){
      bool entered=false;
      try{
        try{entered=gate.WaitOne(TimeSpan.FromSeconds(30));}catch(AbandonedMutexException){entered=true;}
        if(!entered)throw new IOException("另一处正在准备 Codex 开屏，请稍后重试。");
        InstallRoot=InstallationLocation.Read(StateRoot);
        if(chooseLocation&&!InstallationLocation.Known(StateRoot,InstallRoot))InstallRoot=ChooseInstallationDirectory();
        InstallRoot=InstallationLocation.Validate(InstallRoot,StateRoot);
        var current=Assembly.GetExecutingAssembly().Location;
        var assets=!LiteEdition&&install&&!String.Equals(current,InstalledExe,StringComparison.OrdinalIgnoreCase)?
          OpeningMedia.ValidatePackageAssets(current):null;
        var directory=Extract();
        if(assets!=null){
          var marker=Path.Combine(directory,OpeningMedia.BuiltInMarker);
          packageLocationChanged=!File.Exists(marker)||!String.Equals(File.ReadAllText(marker),assets,StringComparison.OrdinalIgnoreCase);
          if(packageLocationChanged){
            var temp=marker+".tmp";File.WriteAllText(temp,assets);
            if(File.Exists(marker))File.Replace(temp,marker,null);else File.Move(temp,marker);
          }
        }
        if(install){InstallSelf();InstallationLocation.Save(StateRoot,InstallRoot);}
        return directory;
      }finally{if(entered)gate.ReleaseMutex();}
    }
  }
  static void SetReadOnly(string path,bool protect){
    var attributes=File.GetAttributes(path);
    var updated=protect?attributes|FileAttributes.ReadOnly:attributes&~FileAttributes.ReadOnly;
    if(attributes!=updated)File.SetAttributes(path,updated);
  }
  static void InstallSelf(){
    var current=Assembly.GetExecutingAssembly().Location;Directory.CreateDirectory(InstallRoot);
    if(String.Equals(current,InstalledExe,StringComparison.OrdinalIgnoreCase)){SetReadOnly(InstalledExe,true);return;}
    bool exists=File.Exists(InstalledExe);
    var installedInfo=exists?FileVersionInfo.GetVersionInfo(InstalledExe):null;
    var installed=installedInfo==null?null:installedInfo.ProductVersion;
    int comparison=AppUpdate.CompareBuilds(FileVersionInfo.GetVersionInfo(current).ProductVersion,installed);
    // The two packages from one build can replace each other at the user's request.
    if(AppUpdate.BuildId(installed)>0&&(comparison<0||comparison==0&&AppUpdate.IsLite(installedInfo)==LiteEdition)){
      SetReadOnly(InstalledExe,true);
      if(comparison<0)throw new InvalidOperationException("此文件早于已安装的 Codex 开屏。已保留新版，请从已安装的入口打开。");
      return;
    }
    var temp=InstalledExe+"."+Guid.NewGuid().ToString("N")+".new";
    bool protect=exists&&(File.GetAttributes(InstalledExe)&FileAttributes.ReadOnly)!=0;
    try{
      File.Copy(current,temp,false);SetReadOnly(temp,false);
      if(exists){SetReadOnly(InstalledExe,false);File.Replace(temp,InstalledExe,null);}
      else File.Move(temp,InstalledExe);
      protect=true;
    }finally{
      // Previously shipped packages replace this same file without a version check.
      try{if(protect&&File.Exists(InstalledExe))SetReadOnly(InstalledExe,true);}
      finally{if(File.Exists(temp))File.Delete(temp);}
    }
  }
  static void LaunchEnhanced(){Process.Start(new ProcessStartInfo(Path.Combine(payloadRoot,"CodexEnhancedLauncher.exe"),"\""+payloadRoot+"\""){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=payloadRoot});}
  static void EnsureObserverVersion(){
    if(!ReadSettings().Enabled)return;
    string desired=Path.Combine(payloadRoot,"CodexOpeningObserver.exe");bool current=false;
    foreach(var p in Process.GetProcessesByName("CodexOpeningObserver"))using(p){try{if(IsOwned(p)&&String.Equals(p.MainModule.FileName,desired,StringComparison.OrdinalIgnoreCase))current=true;}catch{}}
    if(!current||packageLocationChanged){StopObserver();StartObserver(true);packageLocationChanged=false;}
  }
  static void CreateShortcut(){
    string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"Codex 增强启动.lnk");
    object shell=null,link=null;try{shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{file});
      if(File.Exists(file)){var target=(string)link.GetType().InvokeMember("TargetPath",BindingFlags.GetProperty,null,link,null);if(!String.Equals(target,InstalledExe,StringComparison.OrdinalIgnoreCase))throw new Exception("同名快捷方式已存在且不属于本程序，未覆盖。");}
      foreach(var pair in new[]{new[]{"TargetPath",InstalledExe},new[]{"Arguments","--launch"},new[]{"WorkingDirectory",InstallRoot},new[]{"IconLocation",InstalledExe+",0"},new[]{"Description","Codex 开屏与聊天区背景"}})link.GetType().InvokeMember(pair[0],BindingFlags.SetProperty,null,link,new object[]{pair[1]});link.GetType().InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);TaskbarIdentity.ConfigureShortcut(file);
    }finally{if(link!=null)System.Runtime.InteropServices.Marshal.ReleaseComObject(link);if(shell!=null)System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);}
  }
  static System.Threading.Tasks.Task<T> OnStaThread<T>(Func<T> action){
    var completion=new System.Threading.Tasks.TaskCompletionSource<T>();var thread=new Thread(()=>{try{completion.SetResult(action());}catch(Exception e){completion.SetException(e);}});thread.IsBackground=true;thread.SetApartmentState(ApartmentState.STA);thread.Start();return completion.Task;
  }
  DialogResult ChooseShortcut(ShortcutBinding.Discovery found,out string selected){
    selected=null;
    bool empty=found.Candidates.Count==0;
    using(var dialog=new Form{Text="绑定原图标",ClientSize=empty?new Size(540,192):new Size(760,420),Font=Font,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=BackColor}){
      if(empty){
        Copy(dialog,"没有找到可绑定的快捷方式",20,20,500,28,12,true);
        Copy(dialog,"已识别商店版 Codex（可能显示为 ChatGPT）。开始菜单和部分任务栏图标没有可修改的快捷方式文件。",20,58,500,40,9,false,true);
        Copy(dialog,"可以另建一个沿用官方图标的增强入口，或选择其他位置的 .lnk。",20,105,500,22,9,false,true);
        var manualLink=Command(dialog,"手动选择…",20,136,112);manualLink.DialogResult=DialogResult.Retry;
        var dismiss=Command(dialog,"取消",262,136,88);dismiss.DialogResult=DialogResult.Cancel;
        var create=Command(dialog,"创建同图标入口…",363,136,157,true);create.DialogResult=DialogResult.Yes;
        dialog.CancelButton=dismiss;dialog.AcceptButton=create;return dialog.ShowDialog(this);
      }
      var heading=new Label{Text="找到 "+found.Candidates.Count+" 个入口。选择一个绑定；原名称、图标和备份会保留。",AutoSize=true,MaximumSize=new Size(720,0),Location=new Point(20,20)};dialog.Controls.Add(heading);
      var list=new ListView{View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,ShowItemToolTips=true,Location=new Point(20,64),Size=new Size(720,232),AccessibleName="检测到的 Codex 快捷方式"};
      list.Columns.Add("名称",170);list.Columns.Add("位置",100);list.Columns.Add("状态",70);list.Columns.Add("完整路径",350);
      foreach(var candidate in found.Candidates){var item=new ListViewItem(new[]{candidate.Name,candidate.Location,candidate.AlreadyBound?"已绑定":"可绑定",candidate.Path});item.Tag=candidate;item.ToolTipText=candidate.Path;list.Items.Add(item);}dialog.Controls.Add(list);
      dialog.Controls.Add(new Label{Text=(found.Skipped>0?found.Skipped+" 项无法读取或核验，已跳过。 ":"")+"仅识别实体 .lnk；任务栏缓存可能需要手动重新固定。",AutoSize=true,MaximumSize=new Size(720,0),Location=new Point(20,310),ForeColor=Color.FromArgb(119,112,133)});
      var manual=new ActionButton{Text="手动选择…",Location=new Point(20,365),Size=new Size(150,40),DialogResult=DialogResult.Retry};
      var cancel=new ActionButton{Text="取消",Location=new Point(490,365),DialogResult=DialogResult.Cancel};
      var confirm=new ActionButton{Text="绑定选中图标",Primary=true,Location=new Point(618,365),Enabled=false};
      list.SelectedIndexChanged+=(s,e)=>confirm.Enabled=list.SelectedItems.Count==1&&!((ShortcutBinding.Candidate)list.SelectedItems[0].Tag).AlreadyBound;
      confirm.Click+=(s,e)=>{if(confirm.Enabled)dialog.DialogResult=DialogResult.OK;};
      list.DoubleClick+=(s,e)=>{if(confirm.Enabled)dialog.DialogResult=DialogResult.OK;};
      dialog.Controls.Add(manual);dialog.Controls.Add(cancel);dialog.Controls.Add(confirm);dialog.AcceptButton=confirm;dialog.CancelButton=cancel;
      foreach(ListViewItem item in list.Items)if(!((ShortcutBinding.Candidate)item.Tag).AlreadyBound){item.Selected=true;break;}
      var result=dialog.ShowDialog(this);
      if(result==DialogResult.OK&&list.SelectedItems.Count==1)selected=((ShortcutBinding.Candidate)list.SelectedItems[0].Tag).Path;
      return result;
    }
  }
  static void Verify(){
    var assembly=Assembly.GetExecutingAssembly();
    var product=FileVersionInfo.GetVersionInfo(assembly.Location).ProductVersion??"";
    if(AppUpdate.BuildId(product)<=0||AppUpdate.ReadVersion(product.Split('+')[0])!=new Version(assembly.GetName().Version.ToString(3)))
      throw new Exception("Package version metadata missing or inconsistent");
    if(Json.Deserialize<OpeningSettings>("{}").OpeningMode!=OpeningMedia.Dossier||Json.Deserialize<OpeningSettings>("{\"OpeningMode\":\"../bad\",\"CustomOpening\":\"../bad.mp4\"}").CustomOpening!=null)throw new Exception("Opening choice migration failed");
    if(!Json.Deserialize<OpeningSettings>("{}").SoundEnabled||Json.Deserialize<OpeningSettings>("{\"SoundEnabled\":false}").SoundEnabled)throw new Exception("Sound setting migration failed");
    if(Json.Deserialize<OpeningSettings>("{}").ReplayOnEnhanced||!Json.Deserialize<OpeningSettings>("{\"ReplayOnEnhanced\":true}").ReplayOnEnhanced)throw new Exception("Replay setting migration failed");
    if(Json.Deserialize<OpeningSettings>("{}").VideoSkipAfterSeconds!=0||
       Json.Deserialize<OpeningSettings>("{\"VideoSkipAfterSeconds\":-1}").VideoSkipAfterSeconds!=0||
       Json.Deserialize<OpeningSettings>(Json.Serialize(new OpeningSettings{VideoSkipAfterSeconds=180})).VideoSkipAfterSeconds!=180)throw new Exception("Video skip setting check failed");
    if(Json.Deserialize<OpeningSettings>("{}").ReadingBackdrop||!Json.Deserialize<OpeningSettings>(Json.Serialize(new OpeningSettings{ReadingBackdrop=true})).ReadingBackdrop)throw new Exception("Reading backdrop setting check failed");
    if(Json.Deserialize<OpeningSettings>("{\"Wallpaper\":\"custom\",\"CustomWallpaper\":\"../x.png\"}").CustomWallpaper!=null)throw new Exception("Custom wallpaper validation failed");
    if(Json.Deserialize<OpeningSettings>("{}").Wallpaper!="classic"||Json.Deserialize<OpeningSettings>("{\"Wallpaper\":\"pet-dragon\"}").Wallpaper!="classic"||Json.Deserialize<OpeningSettings>("{\"Wallpaper\":\"../invalid\"}").Wallpaper!="classic"||Json.Deserialize<OpeningSettings>("{\"Wallpaper\":null}").Wallpaper!="classic")throw new Exception("Wallpaper migration/selection check failed");
    if(Json.Deserialize<OpeningSettings>("{}").BackgroundTransparency!=92||Json.Deserialize<OpeningSettings>("{\"BackgroundTransparency\":0}").BackgroundTransparency!=0||Json.Deserialize<OpeningSettings>("{\"BackgroundTransparency\":140}").BackgroundTransparency!=100||Json.Deserialize<OpeningSettings>("{\"BackgroundTransparency\":-1}").BackgroundTransparency!=0)throw new Exception("Settings migration/range check failed");
    var inputCoverage=Json.Deserialize<OpeningSettings>("{\"CoverInput\":true}");
    var sidebarCoverage=Json.Deserialize<OpeningSettings>("{\"CoverSidebar\":true}");
    if(!inputCoverage.CoverInput||inputCoverage.CoverSidebar||sidebarCoverage.CoverInput||!sidebarCoverage.CoverSidebar)throw new Exception("Wallpaper coverage settings check failed");
    if(!LiteEdition)OpeningMedia.ValidatePackageAssets(Assembly.GetExecutingAssembly().Location);
    using(var archive=new ZipArchive(new MemoryStream(Payload()),ZipArchiveMode.Read)){
      var required=new System.Collections.Generic.HashSet<string>(new[]{
        "dossier-preview.html","dossier-preview.css","dossier-preview.js","dossier-motion.js","dossier-water.js",
        "opening.html","opening.css","opening-video.js",
        "assets/icons/launch-mark.png",
        "extension/background-only.mjs","extension/background-policy.mjs","extension/appearance.mjs","extension/wallpapers.mjs",
        "extension/codex-channel.mjs","extension/chat-wallpaper.css","extension/glass.css","LICENSE","THIRD_PARTY_NOTICES.md",
        "CodexOpeningObserver.exe","CodexEnhancedLauncher.exe","Microsoft.Web.WebView2.Core.dll","Microsoft.Web.WebView2.WinForms.dll","WebView2Loader.dll",
        "licenses/WebView2-LICENSE.txt","licenses/WebView2-NOTICE.txt"
      },StringComparer.Ordinal);
      var buffer=new byte[65536];
      foreach(var entry in archive.Entries){
        if(!required.Remove(entry.FullName.Replace('\\','/')))throw new Exception("Unexpected or duplicate resource: "+entry.FullName);
        using(var stream=entry.Open())while(stream.Read(buffer,0,buffer.Length)>0){}
      }
      if(required.Count>0)throw new Exception("Missing resources: "+String.Join(", ",required));
      Console.WriteLine("PASS: embedded package, "+archive.Entries.Count+" files");
    }
  }
  int ChooseVideoUsage(string path){
    int usage=0;
    using(var dialog=new Form{Text="选择视频用途",ClientSize=new Size(508,143),Font=Font,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=BackColor,ForeColor=ForeColor}){
      dialog.Controls.Add(new Label{Text=Path.GetFileName(path),AutoEllipsis=true,Size=new Size(460,24),Location=new Point(24,18)});
      dialog.Controls.Add(new Label{Text="选择用途，保存设置后生效。",AutoSize=true,Location=new Point(24,49)});
      var names=new[]{"用作开屏","用作聊天区壁纸","两处都用"};
      for(int i=0;i<names.Length;i++){
        int selected=i+1;
        var button=new ActionButton{Text=names[i],Size=new Size(145,40),Location=new Point(24+158*i,83)};
        button.Click+=(s,e)=>{usage=selected;dialog.DialogResult=DialogResult.OK;};dialog.Controls.Add(button);
      }
      dialog.KeyPreview=true;dialog.KeyDown+=(s,e)=>{if(e.KeyCode==Keys.Escape)dialog.Close();};dialog.ShowDialog(this);
    }
    return usage;
  }
  static void OpenWorkshop(string id){
    try{Process.Start(new ProcessStartInfo(WallpaperEngineVideo.WorkshopPage(id,true).AbsoluteUri){UseShellExecute=true});}
    catch(System.ComponentModel.Win32Exception){Process.Start(new ProcessStartInfo(WallpaperEngineVideo.WorkshopPage(id,false).AbsoluteUri){UseShellExecute=true});}
  }
  string ChooseEngineVideo(WallpaperEngineVideo.Catalog catalog,Action<string> openWorkshop){
    var videos=catalog.Videos.ToList();
    using(var dialog=new Form{Text="Wallpaper Engine · 浏览视频壁纸",ClientSize=new Size(644,466),Font=Font,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,BackColor=BackColor,ForeColor=ForeColor})
    using(var poll=new System.Windows.Forms.Timer()){
      dialog.Controls.Add(new Label{Text="名称、工坊链接或 ID",AutoSize=true,Location=new Point(21,19)});
      var search=new TextBox{AccessibleName="壁纸名称、创意工坊链接或 ID",Location=new Point(160,16),Width=462};dialog.Controls.Add(search);
      var list=new ListView{AccessibleName="可导入的视频壁纸",View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,ShowItemToolTips=true,Location=new Point(22,54),Size=new Size(600,308)};
      list.Columns.Add("壁纸名称",388);list.Columns.Add("来源",112);list.Columns.Add("大小",77);dialog.Controls.Add(list);
      var info=new Label{Size=new Size(600,40),ForeColor=Color.FromArgb(119,112,133),Location=new Point(23,370)};dialog.Controls.Add(info);
      var next=new ActionButton{Text="选择用途…",Location=new Point(510,410),Enabled=false};dialog.Controls.Add(next);
      var cancel=new ActionButton{Text="取消",Location=new Point(390,410),DialogResult=DialogResult.Cancel};dialog.Controls.Add(cancel);
      var steam=new ActionButton{Text="在 Steam 中订阅",Size=new Size(160,40),Location=new Point(22,410),Visible=false};dialog.Controls.Add(steam);
      dialog.AcceptButton=next;dialog.CancelButton=cancel;
      string chosen=null,id=null;int revision=0;bool waiting=false,closed=false;
      Action updateSelection=()=>{next.Primary=next.Enabled=list.SelectedItems.Count==1;next.Invalidate();};
      Action filter=()=>{
        revision++;poll.Stop();waiting=false;steam.Visible=false;
        string query=search.Text.Trim();id=WallpaperEngineVideo.WorkshopId(query);
        bool badLink=id==null&&(query.IndexOf("://",StringComparison.Ordinal)>=0||(query.Length!=0&&query.All(c=>c>='0'&&c<='9')));
        list.BeginUpdate();list.Items.Clear();
        foreach(var video in videos.Where(v=>id!=null?v.WorkshopId==id:!badLink&&(v.Title.IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0||Path.GetFileName(v.Path).IndexOf(query,StringComparison.CurrentCultureIgnoreCase)>=0)).OrderBy(v=>v.Title,StringComparer.CurrentCultureIgnoreCase)){
          var size=video.Bytes>=1073741824L?(video.Bytes/1073741824d).ToString("0.##")+" GiB":(video.Bytes/1048576d).ToString("0.#")+" MiB";
          list.Items.Add(new ListViewItem(new[]{video.Title,video.Source,size}){Tag=video,ToolTipText=Path.GetFileName(video.Path)});
        }
        list.EndUpdate();
        if(id!=null&&list.Items.Count>0){list.Items[0].Selected=true;list.Items[0].EnsureVisible();info.Text="已定位工坊作品 · "+id;}
        else if(id!=null){info.Text="正在本机查找工坊作品 · "+id;poll.Interval=350;poll.Start();}
        else if(badLink)info.Text="请输入有效的 Steam 创意工坊作品链接或数字 ID。";
        else if(list.Items.Count==0)info.Text=query.Length==0?"还没有可导入的视频。可以粘贴工坊链接或 ID。":"没有匹配的壁纸";
        else info.Text=list.Items.Count+" 张视频壁纸";
        updateSelection();
      };
      poll.Tick+=async(s,e)=>{
        poll.Stop();string target=id;int request=revision;
        if(target==null)return;
        var result=await System.Threading.Tasks.Task.Run(()=>{string problem;var entry=catalog.Find(target,out problem);return new{entry,problem};});
        if(closed||dialog.IsDisposed||request!=revision)return;
        if(result.entry!=null){videos.Add(result.entry);filter();return;}
        if(result.problem!=null){steam.Visible=false;info.Text=result.problem;return;}
        steam.Visible=true;
        info.Text=waiting?"请在 Steam 作品页点击「订阅」。正在等待下载完成…":"本机尚未找到这件作品。可以在 Steam 中订阅并下载。";
        if(waiting){poll.Interval=2000;poll.Start();}
      };
      steam.Click+=(s,e)=>{
        try{
          openWorkshop(id);
          waiting=true;info.Text="请在 Steam 作品页点击「订阅」。正在等待下载完成…";
          poll.Interval=500;poll.Start();
        }catch(Exception){info.Text="无法打开 Steam 作品页，请在 Steam 中手动打开作品 ID："+id;}
      };
      Action select=()=>{if(list.SelectedItems.Count!=1)return;chosen=((WallpaperEngineVideo.Entry)list.SelectedItems[0].Tag).Path;dialog.DialogResult=DialogResult.OK;};
      dialog.FormClosed+=(s,e)=>{closed=true;poll.Stop();};
      search.TextChanged+=(s,e)=>filter();list.SelectedIndexChanged+=(s,e)=>updateSelection();
      list.DoubleClick+=(s,e)=>select();next.Click+=(s,e)=>select();filter();dialog.ActiveControl=search;
      return dialog.ShowDialog(this)==DialogResult.OK?chosen:null;
    }
  }
  static void Place(Control parent,Control child,int x,int y,int width,int height){
    child.Bounds=new Rectangle(x,y,width,height);parent.Controls.Add(child);
  }
  Label Copy(Control parent,string text,int x,int y,int width,int height,int size=9,bool bold=false,bool muted=false){
    var label=new Label{Text=text,UseMnemonic=false,ForeColor=muted?UiShape.Muted:UiShape.Ink};
    if(bold||size!=9)label.Font=new Font(Font.FontFamily,size,bold?FontStyle.Bold:FontStyle.Regular);
    Place(parent,label,x,y,width,height);return label;
  }
  static void Rule(Control parent,int x,int y,int width){
    Place(parent,new Panel{BackColor=UiShape.Border,TabStop=false},x,y,width,1);
  }
  Panel Page(Panel viewport,string title,string subtitle,int height){
    var canvas=new Panel{BackColor=Color.White,Size=new Size(611,height)};viewport.Controls.Add(canvas);
    Copy(canvas,title,30,26,548,38,21,true);
    Copy(canvas,subtitle,31,70,548,35,9,false,true);
    Rule(canvas,30,112,548);return canvas;
  }
  static ActionButton Command(Control parent,string text,int x,int y,int width,bool primary=false){
    var button=new ActionButton{Text=text,BackColor=parent.BackColor,Primary=primary};
    Place(parent,button,x,y,width,38);return button;
  }
  void Toggle(Control parent,CheckBox toggle,string title,string detail,int y){
    Copy(parent,title,31,y,458,22,10,true);
    Copy(parent,detail,31,y+25,458,32,9,false,true);
    toggle.BackColor=parent.BackColor;Place(parent,toggle,528,y+5,46,28);
  }

  ControlPanel():this(false,true){}
  ControlPanel(bool updated,bool observerReady){
    Text="Codex 开屏设置";Font=new Font("Microsoft YaHei UI",9);ClientSize=new Size(824,654);
    StartPosition=FormStartPosition.CenterScreen;AutoScaleMode=AutoScaleMode.Font;DoubleBuffered=true;
    FormBorderStyle=FormBorderStyle.FixedDialog;MaximizeBox=false;BackColor=Color.White;ForeColor=UiShape.Ink;
    Shown+=(s,e)=>{var area=Screen.FromControl(this).WorkingArea;if(Height>area.Height-16){Height=area.Height-16;Top=area.Top+8;}};
    var shell=new Panel{Dock=DockStyle.Fill,BackColor=Color.White};
    var footer=new Panel{Dock=DockStyle.Bottom,Height=68,BackColor=Color.White};
    Controls.Add(shell);Controls.Add(footer);Rule(footer,0,0,824);
    var content=new Panel{Dock=DockStyle.Fill,BackColor=Color.White};
    var rail=new Panel{Dock=DockStyle.Left,Width=184,BackColor=UiShape.Rail};
    shell.Controls.Add(content);shell.Controls.Add(rail);
    rail.Controls.Add(new Panel{Dock=DockStyle.Right,Width=1,BackColor=UiShape.Border,TabStop=false});
    var logo=new PictureBox{SizeMode=PictureBoxSizeMode.Zoom,TabStop=false,AccessibleName="Codex 开屏图标"};
    Icon=System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
    logo.Image=new Bitmap(Path.Combine(payloadRoot,"assets","icons","launch-mark.png"));
    Place(rail,logo,22,23,44,44);
    Copy(rail,"Codex 开屏",20,76,148,30,14,true);
    var openingView=new Panel{Dock=DockStyle.Fill,AutoScroll=true,Visible=false,Name="OpeningPage"};
    var wallpaperView=new Panel{Dock=DockStyle.Fill,AutoScroll=true,Visible=false,Name="WallpaperPage"};
    var toolsView=new Panel{Dock=DockStyle.Fill,AutoScroll=true,Visible=false,Name="MaintenancePage"};
    var aboutView=new Panel{Dock=DockStyle.Fill,AutoScroll=true,Visible=false,Name="AboutPage"};
    var pages=new[]{openingView,wallpaperView,toolsView,aboutView};
    var names=new[]{"开屏","壁纸","启动与维护","关于"};
    var tabs=new SettingsTab[pages.Length];
    for(int i=0;i<pages.Length;i++){
      var page=pages[i];content.Controls.Add(page);
      var tab=new SettingsTab{Text=names[i],AccessibleName=names[i],BackColor=rail.BackColor};
      tabs[i]=tab;Place(rail,tab,12,132+48*i,160,42);
      tab.CheckedChanged+=(s,e)=>{page.Visible=tab.Checked;if(tab.Checked)page.BringToFront();};
    }
    status.AutoSize=false;status.TextAlign=ContentAlignment.MiddleCenter;
    Place(rail,status,20,540,144,27);status.Anchor=AnchorStyles.Left|AnchorStyles.Bottom;
    var stateLabel=Copy(rail,"后台监听",20,517,144,20,9,false,true);stateLabel.Anchor=AnchorStyles.Left|AnchorStyles.Bottom;
    notice.AutoSize=false;notice.MaximumSize=Size.Empty;notice.ForeColor=UiShape.Muted;
    notice.TextAlign=ContentAlignment.MiddleLeft;notice.Text=observerReady?"更改后点击「保存设置」。":"后台监听未能启动，可重新保存设置再试。";
    Place(footer,notice,23,8,361,51);
    var cancelConversion=Command(footer,"取消转换",392,15,101);cancelConversion.Visible=false;
    var launch=Command(footer,"增强启动 Codex",509,15,151);
    var apply=Command(footer,"保存设置",674,15,126,true);

    var openingPage=Page(openingView,"开屏","选择 Codex 启动时播放的内容，也可以先预览。",730);
    Toggle(openingPage,enabled,"自动播放开屏","从官方图标启动时播放所选开屏。",135);
    Rule(openingPage,30,199,548);
    Copy(openingPage,"播放内容",31,222,490,24,10,true);
    var openingChoice=new ComboBox{Name="OpeningContent",DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="开屏内容"};
    bool hasBuiltInVideo=OpeningMedia.HasBuiltInVideo(payloadRoot);
    string builtInWallpaper=OpeningMedia.BuiltInPortrait(payloadRoot);
    bool hasDefaultWallpaper=File.Exists(builtInWallpaper);
    var openingModes=hasBuiltInVideo?new[]{OpeningMedia.Dossier,OpeningMedia.Video,OpeningMedia.Custom}:new[]{OpeningMedia.Dossier,OpeningMedia.Custom};
    openingChoice.Items.AddRange(hasBuiltInVideo?new object[]{"静音档案版 · 默认","内置龙娘视频","自选视频"}:new object[]{"静音档案版 · 默认","自选视频"});
    Place(openingPage,openingChoice,31,253,389,30);
    var preview=Command(openingPage,"预览动画",436,246,139);
    var openingHint=Copy(openingPage,"",31,294,544,33,9,false,true);
    var portraitSettings=new Panel{Name="DossierPortraitSettings",BackColor=Color.White};
    Place(openingPage,portraitSettings,0,333,611,127);
    Rule(portraitSettings,30,0,548);
    Copy(portraitSettings,"档案版形象",31,14,530,24,10,true);
    var portraitHint=Copy(portraitSettings,"",31,42,540,25,9,false,true);
    var choosePortrait=Command(portraitSettings,"选择图片并裁剪…",31,72,144);
    var resetPortrait=Command(portraitSettings,"恢复默认",188,72,107);
    var videoSettings=new Panel{Name="OpeningVideoSettings",BackColor=Color.White};
    Place(openingPage,videoSettings,0,460,611,270);
    Rule(videoSettings,30,0,548);
    Copy(videoSettings,"视频自动跳过",31,13,390,22,10,true);
    Copy(videoSettings,"设为 0 播放完整视频，仅用于视频开屏。",31,37,390,25,9,false,true);
    var videoSkipAfter=new NumericUpDown{Minimum=0,Maximum=Int32.MaxValue,AccessibleName="视频自动跳过秒数",TextAlign=HorizontalAlignment.Right};
    Place(videoSettings,videoSkipAfter,438,19,107,28);
    Copy(videoSettings,"秒",552,21,24,24,9,false,true);
    Rule(videoSettings,30,64,548);
    Copy(videoSettings,"视频素材",31,85,460,22,10,true);
    Copy(videoSettings,"导入的视频可用于开屏、聊天区壁纸，或两处同时使用。",31,111,536,27,9,false,true);
    var importVideo=Command(videoSettings,"选择本地视频…",31,139,164);
    var importEngine=Command(videoSettings,"浏览 Wallpaper Engine…",208,139,216);
    Rule(videoSettings,30,189,548);
    var replayOpening=new SwitchControl{Text="增强入口重播开屏",AccessibleName="增强入口重播开屏"};
    Toggle(videoSettings,replayOpening,"增强入口重播开屏","Codex 最小化或留在托盘时可重播，播完回到原会话。",204);

    var wallpaperPage=Page(wallpaperView,"壁纸","壁纸随增强入口应用，图片和视频共用显示范围设置。",660);
    Toggle(wallpaperPage,background,"聊天区背景","选择壁纸与透明度，再决定要覆盖的区域。",132);
    var wallpaperState=new FlowLayoutPanel{WrapContents=false,TabStop=false,Margin=Padding.Empty};
    wallpaperState.Controls.Add(backgroundStatus);wallpaperState.Controls.Add(backgroundDetail);
    Place(wallpaperPage,wallpaperState,31,183,546,27);
    Rule(wallpaperPage,30,215,548);
    Copy(wallpaperPage,"壁纸素材",31,229,550,22,10,true);
    const int imageWallpaper=1,movieWallpaper=2;
    wallpaper.Items.AddRange(new object[]{hasDefaultWallpaper?"经典龙娘 · 默认壁纸":"无壁纸 · 默认","自选图片","自选视频 · 动态壁纸"});
    Place(wallpaperPage,wallpaper,166,257,410,28);
    Place(wallpaperPage,wallpaperPreview,31,257,112,76);Place(wallpaperPage,videoBadge,31,257,112,76);
    Place(wallpaperPage,wallpaperHint,166,290,408,34);
    var importWallpaper=Command(wallpaperPage,"选择本地图片…",166,324,148);
    var resetWallpaper=Command(wallpaperPage,"恢复默认",328,324,102);
    var wallpaperVideo=Command(wallpaperPage,"选择本地视频…",31,377,148);
    var wallpaperEngine=Command(wallpaperPage,"浏览 Wallpaper Engine…",192,377,207);
    Rule(wallpaperPage,30,432,548);
    Copy(wallpaperPage,"显示范围与玻璃",31,451,544,23,10,true);
    Copy(wallpaperPage,"背景透明度 · 0% 完整显示，100% 隐藏",31,483,475,23,9,false,true);
    transparencyValue.AutoSize=false;transparencyValue.TextAlign=ContentAlignment.TopRight;
    Place(wallpaperPage,transparencyValue,526,483,48,23);
    transparency.BackColor=Color.White;Place(wallpaperPage,transparency,27,505,551,26);
    transparency.ValueChanged+=(s,e)=>transparencyValue.Text=transparency.Value+"%";
    var coverInput=new CheckBox{Text="覆盖底部输入区",AutoSize=true};
    var coverSidebar=new CheckBox{Text="覆盖左侧栏",AutoSize=true};
    Place(wallpaperPage,coverInput,31,544,145,25);Place(wallpaperPage,coverSidebar,189,544,131,25);
    Copy(wallpaperPage,"玻璃效果",441,543,86,24);
    glass.BackColor=Color.White;Place(wallpaperPage,glass,528,538,46,28);
    Rule(wallpaperPage,30,581,548);
    Copy(wallpaperPage,"正文淡底",31,598,375,22,10,true);
    Copy(wallpaperPage,"仅淡化消息背后的壁纸。壁纸生效时可即时切换。",31,623,375,26,9,false,true);
    var readingBackdrop=Command(wallpaperPage,"正文淡底：已关闭",422,600,152);

    var toolsPage=Page(toolsView,"启动与维护","管理素材目录、开机启动和桌面快捷方式。",802);
    Copy(toolsPage,"素材存储位置",31,135,535,24,10,true);
    var storagePath=new TextBox{ReadOnly=true,AccessibleName="当前素材存储位置"};
    Place(toolsPage,storagePath,31,165,393,28);
    var changeStorage=Command(toolsPage,"更改位置…",438,158,137);
    Copy(toolsPage,"导入的图片和视频都保存在这里。更改时可选择迁移。",31,204,544,24,9,false,true);
    Rule(toolsPage,30,230,548);
    Toggle(toolsPage,autoStart,"开机自启","登录 Windows 后自动运行后台监听。",265);
    Rule(toolsPage,30,330,548);
    Copy(toolsPage,"Codex 启动入口",31,351,543,24,10,true);
    Copy(toolsPage,"原生入口使用官方图标。增强入口同时支持开屏和聊天区壁纸。",31,384,546,27,9,false,true);
    Copy(toolsPage,"普通 Codex 已运行时，请完全退出，再使用增强入口。",31,412,546,28,9,false,true);
    var shortcut=Command(toolsPage,"创建增强入口快捷方式",31,451,196);
    var bind=Command(toolsPage,"绑定原图标…",240,451,153);
    var restore=Command(toolsPage,"一键还原",406,451,169);
    var bindings=new ShortcutBinding(StateRoot,InstalledExe);
    var bindingStatus=Copy(toolsPage,"",31,503,546,38,9,false,true);
    Action refreshBindings=()=>{try{int count=bindings.ActiveCount();bindingStatus.Text=count==0?"选择需要绑定的快捷方式，程序会先备份。":"已有 "+count+" 份原入口备份；还原不影响独立增强入口。";restore.Enabled=count>0;}catch{bindingStatus.Text="备份状态需检查；可点击还原查看详情。";restore.Enabled=true;}};
    refreshBindings();
    Rule(toolsPage,30,550,548);
    Copy(toolsPage,"诊断日志",31,575,407,24,10,true);
    Copy(toolsPage,"查看开屏、后台监听和聊天区背景的运行记录。",31,605,407,26,9,false,true);
    var logs=Command(toolsPage,"查看日志",453,585,122);
    Rule(toolsPage,30,651,548);
    Copy(toolsPage,"程序安装位置",31,674,535,24,10,true);
    var installPath=new TextBox{ReadOnly=true,Text=InstallRoot,AccessibleName="当前程序安装位置"};
    Place(toolsPage,installPath,31,706,364,28);
    var openInstall=Command(toolsPage,"打开安装目录",409,700,166);
    Copy(toolsPage,"开机自启、图标绑定和更新共用此目录。",31,746,544,28,9,false,true);
    openInstall.Click+=(s,e)=>{
      try{Process.Start(new ProcessStartInfo(InstallRoot){UseShellExecute=true});}
      catch(Exception ex){MessageBox.Show(this,ex.Message,"无法打开安装目录",MessageBoxButtons.OK,MessageBoxIcon.Information);}
    };
    bind.Click+=async(s,e)=>{bind.Enabled=restore.Enabled=false;notice.Text="正在查找桌面和任务栏中的官方 Codex 快捷方式…";try{
      var official=await System.Threading.Tasks.Task.Run(()=>ShortcutBinding.DiscoverOfficial());
      var found=await OnStaThread(()=>bindings.Discover(official));if(IsDisposed)return;string selected;var action=ChooseShortcut(found,out selected);
      if(action==DialogResult.Yes){
        using(var dialog=new SaveFileDialog{Title="创建同图标增强入口",Filter="Windows 快捷方式 (*.lnk)|*.lnk",FileName="ChatGPT 增强启动.lnk",DefaultExt="lnk",InitialDirectory=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),CheckPathExists=true,OverwritePrompt=false,DereferenceLinks=false}){
          if(dialog.ShowDialog(this)!=DialogResult.OK){notice.Text="已取消，未创建入口。";return;}
          bindings.CreateMatchingShortcut(dialog.FileName,official);notice.Text="已创建同图标增强入口。你可以手动固定到任务栏。";return;
        }
      }
      if(action==DialogResult.Retry){using(var dialog=new OpenFileDialog{Title="选择原有官方 Codex 快捷方式",Filter="Windows 快捷方式 (*.lnk)|*.lnk",InitialDirectory=Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),DereferenceLinks=false,CheckFileExists=true,Multiselect=false})selected=dialog.ShowDialog(this)==DialogResult.OK?dialog.FileName:null;}
      notice.Text=selected==null?"已取消，快捷方式未修改。":bindings.Bind(selected,official);
    }catch(Exception ex){if(!IsDisposed)MessageBox.Show(this,ex.Message,"未绑定快捷方式",MessageBoxButtons.OK,MessageBoxIcon.Information);}finally{if(!IsDisposed){bind.Enabled=true;refreshBindings();}}};
    restore.Click+=(s,e)=>{bind.Enabled=restore.Enabled=false;try{notice.Text=bindings.RestoreAll();if(bindings.ActiveCount()>0)MessageBox.Show(this,notice.Text,"部分入口未还原",MessageBoxButtons.OK,MessageBoxIcon.Information);}catch(Exception ex){MessageBox.Show(this,ex.Message,"未完成还原",MessageBoxButtons.OK,MessageBoxIcon.Information);}finally{bind.Enabled=true;refreshBindings();}};
    var saved=ReadSettings();
    Action showReadingBackdrop=()=>readingBackdrop.Text=saved.ReadingBackdrop?"正文淡底：已开启":"正文淡底：已关闭";
    showReadingBackdrop();
    readingBackdrop.Click+=(s,e)=>{try{
      if(changingMedia)return;
      var current=ReadSettings();
      current.ReadingBackdrop=!current.ReadingBackdrop;
      WriteSettings(current);
      saved.ReadingBackdrop=current.ReadingBackdrop;
      showReadingBackdrop();
      notice.Text=saved.ReadingBackdrop?"正文淡底已开启。":"正文淡底已关闭。";
    }catch(Exception ex){MessageBox.Show(this,ex.Message,"无法切换正文淡底",MessageBoxButtons.OK,MessageBoxIcon.Error);}};
    enabled.Checked=saved.Enabled;autoStart.Checked=saved.StartWithWindows;background.Checked=saved.BackgroundEnabled;glass.Checked=saved.GlassEnabled;
    replayOpening.Checked=saved.ReplayOnEnhanced;replayOpening.Enabled=enabled.Checked;
    enabled.CheckedChanged+=(s,e)=>replayOpening.Enabled=enabled.Checked;
    coverInput.Checked=saved.CoverInput;coverSidebar.Checked=saved.CoverSidebar;
    tabs[updated?3:0].Checked=true;
    CancellationTokenSource conversion=null;
    bool closeAfterConversion=false;
    string ffmpeg=null;
    cancelConversion.Click+=(s,e)=>{if(conversion!=null){cancelConversion.Enabled=false;conversion.Cancel();}};
    FormClosing+=(s,e)=>{if(conversion!=null&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;closeAfterConversion=true;conversion.Cancel();}};
    string customOpening=saved.CustomOpening,customPortrait=saved.CustomPortrait;bool importingVideo=false;
    openingChoice.SelectedIndex=Math.Max(0,Array.IndexOf(openingModes,saved.OpeningMode));
    videoSkipAfter.Value=saved.VideoSkipAfterSeconds;
    bool keepBuiltInChoice=!hasBuiltInVideo&&saved.OpeningMode==OpeningMedia.Video;
    Func<string> selectedOpening=()=>openingModes[Math.Max(0,openingChoice.SelectedIndex)];
    Action refreshOpening=()=>{
      var mode=selectedOpening();
      bool dossier=mode==OpeningMedia.Dossier;
      portraitSettings.Visible=dossier;
      videoSettings.Top=portraitSettings.Top+(dossier?portraitSettings.Height:0);
      openingPage.Height=videoSettings.Bottom;
      videoSkipAfter.Enabled=!dossier;
      openingHint.Text=mode==OpeningMedia.Custom?(ManagedVideoExists(customOpening)?"已导入 · 可直接预览":"请先导入视频并选择用作开屏"):
        keepBuiltInChoice?(LiteEdition?"本版暂用档案开屏；切回素材版后恢复内置视频。":"内置视频不可用。请从完整解压的素材版打开设置。"):"可直接预览，保存后应用。";
    };
    openingChoice.SelectedIndexChanged+=(s,e)=>{keepBuiltInChoice=false;refreshOpening();};refreshOpening();
    Func<OpeningMedia> chosenOpening=()=>{
      if(changingMedia)throw new IOException("正在更改素材目录，请稍后。");
      if(importingVideo||importingImage)throw new Exception("素材正在导入，请稍后重试。");
      var choice=new OpeningMedia(selectedOpening(),customOpening,(int)videoSkipAfter.Value,customPortrait);
      if(choice.Mode==OpeningMedia.Custom&&!ManagedVideoExists(choice.FileName))throw new Exception("请先选择有效的 MP4 或 WebM 视频。");
      return choice;
    };
    transparency.Value=saved.BackgroundTransparency;transparencyValue.Text=transparency.Value+"%";transparency.Enabled=enabled.Checked&&background.Checked;
    customWallpaper=saved.CustomWallpaper;videoWallpaper=saved.VideoWallpaper;wallpaper.SelectedIndex=saved.Wallpaper=="video"?movieWallpaper:saved.Wallpaper=="custom"?imageWallpaper:0;wallpaper.Enabled=enabled.Checked&&background.Checked;
    Action refreshWallpaper=()=>{
      var previous=wallpaperPreview.Image;wallpaperPreview.Image=null;if(previous!=null)previous.Dispose();
      bool movie=wallpaper.SelectedIndex==movieWallpaper,empty=wallpaper.SelectedIndex==0&&!hasDefaultWallpaper;
      videoBadge.Visible=movie||empty;wallpaperPreview.Visible=!movie&&!empty;
      if(empty){videoBadge.Text="无";wallpaperHint.Text="保持 Codex 原生背景。导入图片或视频可自定义。";return;}
      if(movie){videoBadge.Text=videoWallpaper==null?"视频":videoWallpaper.EndsWith(".webm",StringComparison.Ordinal)?"WebM":"MP4";wallpaperHint.Text=ManagedVideoExists(videoWallpaper)?"静音循环 · 增强启动后显示":"请先导入视频，并选择用作聊天区壁纸。";return;}
      try{bool custom=wallpaper.SelectedIndex==imageWallpaper;string path=custom?ManagedImagePath(customWallpaper):builtInWallpaper;wallpaperPreview.Image=WallpaperLibrary.Thumbnail(path);wallpaperHint.Text=custom?"自选图片 · 保存后用于聊天背景":"内置壁纸 · 保存后应用";}
      catch{wallpaperHint.Text="图片不可用，请重新选择，或恢复默认。";}
    };
    wallpaper.SelectedIndexChanged+=(s,e)=>refreshWallpaper();refreshWallpaper();
    Action refreshPortrait=()=>{
      choosePortrait.Enabled=!importingImage;
      resetPortrait.Enabled=customPortrait!=null&&!importingImage;
      portraitHint.Text=customPortrait==null?
        (hasDefaultWallpaper?"默认形象 · 推荐透明背景 PNG":"未设置形象 · 推荐透明背景 PNG"):
        (MediaStorage.Read(StateRoot).FindExistingRoot(MediaStorage.Images,customPortrait)!=null?
          "自选形象 · 可预览或更换图片":"图片不可用，档案版会回退到默认效果。");
    };
    Action refreshStorage=()=>{
      storagePath.Text=MediaDirectoryConfirmed()?MediaStorage.Read(StateRoot).Current:"尚未选择 · 可使用 EXE 旁的目录";
      refreshOpening();refreshWallpaper();refreshPortrait();
    };
    Func<bool,System.Threading.Tasks.Task<bool>> chooseStorage=async first=>{
      if(importingVideo||importingImage||changingMedia||updating)return false;
      bool selected=await ChooseMediaDirectory(first);
      if(!IsDisposed)refreshStorage();
      return selected;
    };
    refreshStorage();
    changeStorage.Click+=async(s,e)=>await chooseStorage(!MediaDirectoryConfirmed());
    Shown+=async(s,e)=>{if(!MediaDirectoryConfirmed())await chooseStorage(true);};
    choosePortrait.Click+=async(s,e)=>{
      if(selectedOpening()!=OpeningMedia.Dossier||importingImage||importingVideo||changingMedia||updating)return;
      using(var dialog=new OpenFileDialog{Title="选择档案版右侧形象",Filter="图片 (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg",CheckFileExists=true,Multiselect=false}){
        if(dialog.ShowDialog(this)!=DialogResult.OK)return;
        if(!MediaDirectoryConfirmed()&&!await chooseStorage(true))return;
        var mediaRoot=MediaStorage.Read(StateRoot).Current;
        importingImage=true;refreshPortrait();portraitHint.Text="正在读取图片…";
        try{
          using(var image=await System.Threading.Tasks.Task.Run(()=>WallpaperLibrary.Prepare(dialog.FileName))){
            if(IsDisposed)return;
            using(var crop=new PortraitCropDialog(image,Font)){
              if(crop.ShowDialog(this)!=DialogResult.OK)return;
              portraitHint.Text="正在保存裁剪结果…";
              var name=await System.Threading.Tasks.Task.Run(()=>{
                using(var rendered=crop.RenderCrop())return WallpaperLibrary.Store(rendered,mediaRoot);
              });
              if(IsDisposed)return;
              customPortrait=name;
              notice.Text="形象已裁剪，可先预览，再保存设置。";
            }
          }
        }catch(Exception ex){
          if(!IsDisposed)MessageBox.Show(this,ex is ArgumentException?ex.Message:"图片无法读取，请选择有效的 PNG 或 JPG。","未导入形象",MessageBoxButtons.OK,MessageBoxIcon.Information);
        }finally{importingImage=false;if(!IsDisposed)refreshPortrait();}
      }
    };
    resetPortrait.Click+=(s,e)=>{
      if(importingImage||changingMedia)return;
      customPortrait=null;refreshPortrait();notice.Text="已选回默认形象，保存设置后应用。";
    };
    Func<Func<System.Threading.Tasks.Task<string>>,System.Threading.Tasks.Task> importMedia=async source=>{
      if(importingVideo||importingImage||changingMedia||updating)return;
      if(!MediaDirectoryConfirmed()&&!await chooseStorage(true))return;
      var mediaRoot=MediaStorage.Read(StateRoot).Current;
      importingVideo=true;importVideo.Enabled=importEngine.Enabled=wallpaperVideo.Enabled=wallpaperEngine.Enabled=openingChoice.Enabled=preview.Enabled=false;
      string previousNotice=notice.Text;notice.Text="正在读取视频…";
      try{
        string path=await source();if(IsDisposed||path==null)return;
        int usage=ChooseVideoUsage(path);if(usage==0)return;
        notice.Text="正在导入视频…";
        string name;
        if(OpeningMedia.Demuxer(Path.GetExtension(path))!=null){
          ffmpeg=ffmpeg??await System.Threading.Tasks.Task.Run(()=>VideoConversion.FindInstalled());if(IsDisposed)return;
          if(ffmpeg==null){
            using(var dialog=new OpenFileDialog{Title="选择本机已有的 FFmpeg（用于转换视频）",Filter="FFmpeg 程序 (ffmpeg*.exe)|ffmpeg*.exe",CheckFileExists=true,Multiselect=false}){
              if(dialog.ShowDialog(this)!=DialogResult.OK)return;ffmpeg=dialog.FileName;
            }
          }
          conversion=new CancellationTokenSource();
          cancelConversion.Visible=cancelConversion.Enabled=true;
          var progress=new Progress<string>(message=>{if(!IsDisposed&&conversion!=null&&!conversion.IsCancellationRequested)notice.Text=message;});
          name=await System.Threading.Tasks.Task.Run(()=>VideoConversion.Import(path,mediaRoot,ffmpeg,conversion.Token,progress));
        }else name=await System.Threading.Tasks.Task.Run(()=>OpeningMedia.Import(path,mediaRoot));
        if(IsDisposed)return;
        if((usage&1)!=0){customOpening=name;openingChoice.SelectedIndex=Array.IndexOf(openingModes,OpeningMedia.Custom);}
        if((usage&2)!=0){videoWallpaper=name;if(enabled.Checked)background.Checked=true;wallpaper.SelectedIndex=movieWallpaper;refreshWallpaper();}
        notice.Text=(usage&2)!=0&&!enabled.Checked?"视频已导入。请开启自动开屏和聊天区背景，再保存设置。":"视频已导入。保存设置后应用。";
      }catch(OperationCanceledException){if(!IsDisposed)notice.Text="转换已取消。";}
      catch(Exception ex){if(!IsDisposed){notice.Text="视频未导入。";MessageBox.Show(this,ex is ArgumentException||ex is OpeningMedia.InsufficientStorageException?ex.Message:"无法读取或复制视频，请检查文件和存储空间。","未导入视频",MessageBoxButtons.OK,MessageBoxIcon.Information);}}
      finally{
        if(conversion!=null){conversion.Dispose();conversion=null;}importingVideo=false;
        if(!IsDisposed){if(closeAfterConversion)Close();else{
          cancelConversion.Visible=false;importVideo.Enabled=importEngine.Enabled=wallpaperVideo.Enabled=wallpaperEngine.Enabled=openingChoice.Enabled=preview.Enabled=true;
          if(notice.Text.StartsWith("正在",StringComparison.Ordinal))notice.Text=previousNotice;
          refreshOpening();
        }}
      }
    };
    EventHandler pickVideo=async(s,e)=>{using(var dialog=new OpenFileDialog{Title="选择开屏或聊天区视频",Filter="视频 (*.mp4;*.webm;*.mkv;*.mov;*.avi)|*.mp4;*.webm;*.mkv;*.mov;*.avi",CheckFileExists=true,Multiselect=false})if(dialog.ShowDialog(this)==DialogResult.OK)await importMedia(()=>System.Threading.Tasks.Task.FromResult(dialog.FileName));};
    EventHandler pickEngine=async(s,e)=>await importMedia(async()=>{
      notice.Text="正在扫描已安装壁纸…";
      var catalog=await System.Threading.Tasks.Task.Run(()=>WallpaperEngineVideo.OpenCatalog());if(IsDisposed)return null;
      return ChooseEngineVideo(catalog,OpenWorkshop);
    });
    importVideo.Click+=pickVideo;wallpaperVideo.Click+=pickVideo;
    importEngine.Click+=pickEngine;wallpaperEngine.Click+=pickEngine;
    importWallpaper.Click+=async(s,e)=>{using(var dialog=new OpenFileDialog{Title="选择聊天背景图片",Filter="图片 (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg",CheckFileExists=true,Multiselect=false}){
      if(importingImage||importingVideo||changingMedia||updating||dialog.ShowDialog(this)!=DialogResult.OK)return;
      if(!MediaDirectoryConfirmed()&&!await chooseStorage(true))return;
      var mediaRoot=MediaStorage.Read(StateRoot).Current;
      importingImage=true;importWallpaper.Enabled=resetWallpaper.Enabled=wallpaper.Enabled=false;wallpaperHint.Text="正在准备图片…";
      try{var name=await System.Threading.Tasks.Task.Run(()=>WallpaperLibrary.Import(dialog.FileName,mediaRoot));if(IsDisposed)return;customWallpaper=name;wallpaper.SelectedIndex=imageWallpaper;refreshWallpaper();notice.Text="图片已准备好，点击保存设置后应用。";}
      catch(Exception ex){if(!IsDisposed){wallpaperHint.Text="导入失败，原选择已保留。";MessageBox.Show(this,ex is ArgumentException?ex.Message:"图片无法读取，请选择有效的 PNG 或 JPG 图片。","未导入图片",MessageBoxButtons.OK,MessageBoxIcon.Information);}}
      finally{importingImage=false;if(!IsDisposed)importWallpaper.Enabled=resetWallpaper.Enabled=wallpaper.Enabled=enabled.Checked&&background.Checked;}
    }};
    resetWallpaper.Click+=(s,e)=>{wallpaper.SelectedIndex=0;refreshWallpaper();notice.Text="已选回默认壁纸，点击保存设置后应用。";};
    Action wallpaperControls=()=>{
      autoStart.Enabled=background.Enabled=enabled.Checked;
      coverInput.Enabled=coverSidebar.Enabled=glass.Enabled=transparency.Enabled=enabled.Checked&&background.Checked;
      importWallpaper.Enabled=resetWallpaper.Enabled=wallpaper.Enabled=enabled.Checked&&background.Checked&&!importingImage;
    };
    enabled.CheckedChanged+=(s,e)=>wallpaperControls();background.CheckedChanged+=(s,e)=>wallpaperControls();wallpaperControls();
    enabled.CheckedChanged+=(s,e)=>{if(!enabled.Checked){autoStart.Checked=false;background.Checked=false;}};
    Action save=()=>{
      if(importingImage)throw new Exception("图片正在准备，请稍后保存。");
      if(wallpaper.SelectedIndex==imageWallpaper&&(customWallpaper==null||!File.Exists(ManagedImagePath(customWallpaper))))throw new Exception("请先选择一张有效图片，或恢复默认。");
      if(wallpaper.SelectedIndex==movieWallpaper&&background.Checked&&!ManagedVideoExists(videoWallpaper))throw new Exception("请先导入有效的视频，或恢复默认。");
      var choice=chosenOpening();
      var currentStorage=ReadSettings();
      Apply(new OpeningSettings{MediaDirectory=currentStorage.MediaDirectory,PreviousMediaDirectories=currentStorage.PreviousMediaDirectories,OpeningMode=keepBuiltInChoice?OpeningMedia.Video:choice.Mode,CustomOpening=choice.FileName,CustomPortrait=choice.CustomPortrait,VideoSkipAfterSeconds=choice.SkipAfterSeconds,
        SoundEnabled=saved.SoundEnabled,ReplayOnEnhanced=replayOpening.Checked,Enabled=enabled.Checked,StartWithWindows=enabled.Checked&&autoStart.Checked,
        BackgroundEnabled=enabled.Checked&&background.Checked,GlassEnabled=glass.Checked,CoverInput=coverInput.Checked,CoverSidebar=coverSidebar.Checked,
        ReadingBackdrop=saved.ReadingBackdrop,BackgroundTransparency=transparency.Value,Wallpaper=wallpaper.SelectedIndex==movieWallpaper?"video":wallpaper.SelectedIndex==imageWallpaper?"custom":"classic",
        CustomWallpaper=customWallpaper,VideoWallpaper=videoWallpaper});
    };
    apply.Click+=(s,e)=>{try{save();notice.Text="设置已保存。两种入口可同时使用。";RefreshStatus();}catch(Exception ex){MessageBox.Show(ex.Message,"无法应用设置",MessageBoxButtons.OK,MessageBoxIcon.Error);}};
    launch.Click+=(s,e)=>{try{save();LaunchEnhanced();notice.Text="增强启动已请求。";}catch(Exception ex){MessageBox.Show(ex.Message,"无法增强启动");}};
    shortcut.Click+=(s,e)=>{try{save();CreateShortcut();notice.Text="已创建桌面“Codex 增强启动”，官方快捷方式保持原样。";}catch(Exception ex){MessageBox.Show(ex.Message,"无法创建快捷方式");}};
    preview.Click+=(s,e)=>{try{var choice=chosenOpening();Process.Start(new ProcessStartInfo(Path.Combine(payloadRoot,"CodexOpeningObserver.exe"),"\""+payloadRoot+"\" --preview --opening="+choice.PreviewArgument()+" --skip-after="+choice.SkipAfterSeconds+" --portrait="+(choice.CustomPortrait??"default")){UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=payloadRoot});}catch(Exception ex){MessageBox.Show(ex.Message,"无法预览");}};
    logs.Click+=(s,e)=>{Directory.CreateDirectory(StateRoot);Process.Start("explorer.exe","\""+StateRoot+"\"");};
    BuildAboutPage(aboutView,updated,()=>importingVideo||importingImage||changingMedia);
    timer.Tick+=(s,e)=>RefreshStatus();timer.Start();FormClosed+=(s,e)=>{timer.Dispose();if(wallpaperPreview.Image!=null)wallpaperPreview.Image.Dispose();if(logo.Image!=null)logo.Image.Dispose();};RefreshStatus();
  }
  void RefreshStatus(){
    bool running=Running();status.Text=running?"监听运行中":"监听已停止";status.ForeColor=running?Color.FromArgb(29,112,72):Color.FromArgb(126,89,38);status.BackColor=running?Color.FromArgb(226,241,231):Color.FromArgb(246,237,219);
    string badge="未启用",detail="开启聊天区背景后，可从增强入口启动。",tone="idle";
    try{if(ReadSettings().BackgroundEnabled){
      badge="待应用";detail="请从增强入口启动。";tone="pending";
      var file=new[]{"background-status.json","enhanced-background-status.json"}.Select(n=>Path.Combine(StateRoot,n)).Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
      var enhanced=Path.Combine(StateRoot,"enhanced-background-status.json");
      if(File.Exists(enhanced)&&DateTime.UtcNow-File.GetLastWriteTimeUtc(enhanced)<TimeSpan.FromSeconds(15)&&Json.Deserialize<System.Collections.Generic.Dictionary<string,object>>(File.ReadAllText(enhanced))["state"].ToString()!="off")file=enhanced;
      if(file!=null&&DateTime.UtcNow-File.GetLastWriteTimeUtc(file)<TimeSpan.FromSeconds(15)){
        var data=Json.Deserialize<System.Collections.Generic.Dictionary<string,object>>(File.ReadAllText(file));var phase=(string)data["state"];
        switch(phase){
          case "applied":
            badge="已应用";tone="good";
            detail=data.ContainsKey("transparency")&&data["transparency"]!=null?"当前透明度 "+data["transparency"]+"%":"重新增强启动后可使用新设置。";
            break;
          case "waiting-layout": badge="已连接";detail="等待聊天区就绪。";break;
          case "waiting": badge="连接中";detail="背景尚未应用。";break;
          case "unavailable": badge="连接不可用";detail="请完全退出 Codex 后再增强启动。";tone="warning";break;
          case "image-error": badge="壁纸不可用";detail="请重新选择或恢复默认。";tone="warning";break;
          case "video-loading": badge="视频待播放";detail="视频就绪后会替换默认壁纸。";break;
          case "no-media": badge="无壁纸";detail="导入图片或视频后可应用。";break;
          case "video-error": badge="视频不可用";detail=File.Exists(OpeningMedia.BuiltInPortrait(payloadRoot))?"已显示默认壁纸。":"已恢复 Codex 原生背景。";tone="warning";break;
        }
      }
      var launchStatus=Path.Combine(StateRoot,"enhanced-status.json");
      if(File.Exists(launchStatus)&&DateTime.UtcNow-File.GetLastWriteTimeUtc(launchStatus)<TimeSpan.FromMinutes(5)){
        var data=Json.Deserialize<System.Collections.Generic.Dictionary<string,object>>(File.ReadAllText(launchStatus));var stamp=File.GetLastWriteTimeUtc(launchStatus);
        if((string)data["phase"]=="failed"&&stamp>reportedLaunchFailure){reportedLaunchFailure=stamp;badge="启动失败";detail="请查看窗口底部的提示。";tone="warning";notice.Text=data.ContainsKey("message")&&data["message"]!=null?(string)data["message"]:"增强启动未成功，请查看日志。";}
      }
    }}catch{}
    backgroundStatus.Text=badge;backgroundDetail.Text=detail;
    backgroundStatus.ForeColor=tone=="good"?Color.FromArgb(29,112,72):tone=="warning"?Color.FromArgb(126,89,38):tone=="pending"?UiShape.AccentDark:UiShape.Muted;
    backgroundStatus.BackColor=tone=="good"?Color.FromArgb(226,241,231):tone=="warning"?Color.FromArgb(246,237,219):tone=="pending"?UiShape.Tint:UiShape.Rail;
  }
  static void StartUpdateChild(string file,string mode,bool shell){
    using(var current=Process.GetCurrentProcess())
    using(var next=Process.Start(new ProcessStartInfo(file,mode+" "+current.Id.ToString(CultureInfo.InvariantCulture)){
      UseShellExecute=shell,WorkingDirectory=Path.GetDirectoryName(file)})){
      if(next==null)throw new InvalidOperationException("未能启动更新程序。");
    }
  }
  static void WaitForUpdateParent(string[] args,string expectedFile){
    int pid;
    if(args.Length!=2||!Int32.TryParse(args[1],NumberStyles.None,CultureInfo.InvariantCulture,out pid)||pid<=0||
      !String.Equals(Assembly.GetExecutingAssembly().Location,expectedFile,StringComparison.OrdinalIgnoreCase))
      throw new InvalidOperationException("更新启动参数无效，请重新检查更新。");
    Process previous;
    try{previous=Process.GetProcessById(pid);}catch(ArgumentException){return;}
    using(previous)if(!previous.WaitForExit(20000))throw new IOException("旧设置窗口尚未退出，请关闭后重试更新。");
  }
  [STAThread] static void Main(string[] args){
    string mode=args.FirstOrDefault();
    bool applying=mode=="--apply-update",updated=mode=="--updated";
    try{
      if(mode=="--verify"){Verify();return;}
      InstallRoot=InstallationLocation.Read(StateRoot);
      if(applying||updated){
        var exe=Assembly.GetExecutingAssembly().Location;
        var version=new Version(Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
        var stagedFull=applying&&!LiteEdition&&AppUpdate.IsPreparedFullInstaller(MediaStorage.Read(StateRoot).Current,exe,version);
        WaitForUpdateParent(args,stagedFull?exe:applying?AppUpdate.InstallerPath(StateRoot):InstalledExe);
      }
      bool background=mode=="--background",enhanced=mode=="--launch";
      if(!background&&!enhanced){bool fresh;settingsMutex=new Mutex(true,"Local\\CodexOpeningSettings",out fresh);if(!fresh){MessageBox.Show("设置窗口已经打开。请先关闭，再打开新版。");return;}}
      if(applying)Verify();
      if(!background){Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);}
      payloadRoot=PreparePackage(!background,mode==null||enhanced);
      if(applying){StartUpdateChild(InstalledExe,"--updated",false);return;}
      if(enhanced){EnsureObserverVersion();LaunchEnhanced();return;}
      if(background){var saved=ReadSettings();if(saved.Enabled)StartObserver(false);return;}
      if(mode=="--install"){Apply(ReadSettings());Console.WriteLine("Installed managed package.");return;}
      bool observerReady=true;
      if(updated)AppUpdate.DiscardInstaller(StateRoot);
      if(updated||(mode==null&&!String.Equals(Assembly.GetExecutingAssembly().Location,InstalledExe,StringComparison.OrdinalIgnoreCase))){
        try{EnsureObserverVersion();}catch{observerReady=false;}
      }
      var form=new ControlPanel(updated,observerReady);
      form.Shown+=(s,e)=>System.Threading.Tasks.Task.Run(()=>ReleaseMaintenance.Clean(InstallRoot,payloadRoot,MediaStorage.Read(StateRoot).Roots));
      Application.Run(form);GC.KeepAlive(settingsMutex);
    }catch(OperationCanceledException){
      // Closing the installation chooser leaves the managed installation untouched.
    }catch(Exception e){
      if(applying||updated)MessageBox.Show(e.Message,"未能完成 Codex 开屏更新",MessageBoxButtons.OK,MessageBoxIcon.Error);
      else if(args.Length>0){Console.Error.WriteLine(e.Message);Environment.ExitCode=1;}
      else MessageBox.Show(e.Message,"Codex 开屏",MessageBoxButtons.OK,MessageBoxIcon.Error);
    }
  }
}
