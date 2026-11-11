/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal static class InstallationTests {
  const BindingFlags Static=BindingFlags.NonPublic|BindingFlags.Static;
  [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
  static extern IntPtr CreateDesktop(string name,IntPtr a,IntPtr b,int flags,uint access,IntPtr e);
  [DllImport("user32.dll",SetLastError=true)] static extern bool SetThreadDesktop(IntPtr desktop);
  [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
  static void Check(bool condition,string message){if(!condition)throw new Exception(message);Console.WriteLine("PASS "+message);}
  static System.Collections.Generic.IEnumerable<Control> Descendants(Control parent){
    foreach(Control child in parent.Controls){yield return child;foreach(var nested in Descendants(child))yield return nested;}
  }
  static void Capture(Form form,string file){
    form.Show();Application.DoEvents();
    using(var bitmap=new Bitmap(form.Width,form.Height)){form.DrawToBitmap(bitmap,new Rectangle(0,0,form.Width,form.Height));bitmap.Save(file);}
  }
  static void Reject(Action action,string message){
    bool rejected=false;try{action();}catch(IOException){rejected=true;}
    Check(rejected,message);
  }
  static object Call(string name,params object[] args){
    try{return typeof(ControlPanel).GetMethod(name,Static).Invoke(null,args);}
    catch(TargetInvocationException ex){throw ex.InnerException;}
  }
  static string Release(string root,char digit,string suffix="-lite"){
    string hash=new String(digit,64),directory=Path.Combine(root,"releases",hash.Substring(0,16)+suffix);
    Directory.CreateDirectory(directory);File.WriteAllText(Path.Combine(directory,".complete"),hash);
    File.WriteAllText(Path.Combine(directory,"runtime.exe"),"fixture");
    File.SetLastWriteTimeUtc(Path.Combine(directory,".complete"),DateTime.UtcNow.AddDays(-2));
    return directory;
  }
  static void Core(string folder){
    string state=Path.Combine(folder,"location-state"),chosen=Path.Combine(folder,"自选程序 目录");
    Check(InstallationLocation.Read(state)==InstallationLocation.Default,"fresh default location");
    Check(!InstallationLocation.Known(state,chosen),"first installation needs directory choice");
    Check(InstallationLocation.Validate(chosen,state)==chosen,"Unicode and space-containing directory");
    InstallationLocation.Save(state,chosen);
    Check(InstallationLocation.Read(state)==chosen&&InstallationLocation.Known(state,chosen),"persisted location is shared by later launches");
    Reject(()=>InstallationLocation.Validate(Path.GetPathRoot(folder),state),"drive root rejected");
    Reject(()=>InstallationLocation.Validate(state,state),"state directory protected");
    Reject(()=>InstallationLocation.Validate(folder,state),"state ancestor protected");
    string other=Path.Combine(folder,"other-program");Directory.CreateDirectory(other);
    File.WriteAllText(Path.Combine(other,"CodexOpening.exe"),"unrelated");
    Reject(()=>InstallationLocation.Validate(other,state),"unrelated executable protected");
    File.WriteAllText(Path.Combine(state,"installation.json"),"broken");
    Reject(()=>InstallationLocation.Read(state),"invalid configuration cannot silently create another installation");
    string existing=Path.Combine(folder,"existing");Directory.CreateDirectory(existing);
    File.Copy(Assembly.GetExecutingAssembly().Location,Path.Combine(existing,"CodexOpening.exe"));
    Check(InstallationLocation.Known(Path.Combine(folder,"old-state"),existing),"existing managed installation adopted");
    var linked=Path.Combine(folder,"linked");
    if(Directory.Exists(linked))Reject(()=>InstallationLocation.Validate(Path.Combine(linked,"app"),state),"linked ancestor rejected");

    string root=Path.Combine(folder,"cleanup"),current=Release(root,'a'),old=Release(root,'b'),worker=Release(root,'c'),node=Release(root,'d');
    string fresh=Release(root,'e'),media=Release(root,'f'),invalid=Release(root,'1'),locked=Release(root,'2'),readOnly=Release(root,'4');
    File.SetAttributes(Path.Combine(readOnly,"runtime.exe"),FileAttributes.ReadOnly);
    File.SetLastWriteTimeUtc(Path.Combine(fresh,".complete"),DateTime.UtcNow);
    File.WriteAllText(Path.Combine(invalid,".complete"),new String('9',64));
    string unknown=Path.Combine(root,"releases","personal-files");Directory.CreateDirectory(unknown);
    var incomplete=Release(root,'3');File.Delete(Path.Combine(incomplete,".complete"));
    var running=new[]{Path.Combine(worker,"runtime.exe"),"node.exe --script \""+Path.Combine(node,"extension","background-only.mjs")+"\""};
    Check(ReleaseMaintenance.CleanInactive(root,current,new[]{Path.Combine(media,"wallpapers")},null,DateTime.UtcNow)==0,"unavailable process inventory skips cleanup");
    using(var hold=File.Open(Path.Combine(locked,"runtime.exe"),FileMode.Open,FileAccess.Read,FileShare.Read)){
      Check(ReleaseMaintenance.CleanInactive(root,current,new[]{Path.Combine(media,"wallpapers")},running,DateTime.UtcNow)==1,"inactive valid release removed while locked files are retained");
    }
    Check(!Directory.Exists(old)&&Directory.Exists(current)&&Directory.Exists(worker)&&Directory.Exists(node),"current and running helper releases retained");
    Check(Directory.Exists(fresh)&&Directory.Exists(media)&&Directory.Exists(invalid)&&Directory.Exists(unknown)&&Directory.Exists(incomplete),"recent packages, media and unrecognized directories retained");
    var retiredReadOnly=Path.Combine(root,"releases","retired-"+Path.GetFileName(readOnly));
    Check(File.Exists(Path.Combine(root,"releases","."+Path.GetFileName(retiredReadOnly)+".cleanup")),"partial cleanup retains its ownership record for retry");
    File.SetAttributes(Path.Combine(retiredReadOnly,"runtime.exe"),FileAttributes.Normal);
    ReleaseMaintenance.CleanInactive(root,current,new[]{Path.Combine(media,"wallpapers")},running,DateTime.UtcNow);
    Check(!Directory.Exists(locked)&&!Directory.Exists(Path.Combine(root,"releases","retired-"+Path.GetFileName(locked))),"failed deletion retried");
    Check(!Directory.Exists(retiredReadOnly),"partial deletion retried after file permission recovery");
    ReleaseMaintenance.Clean(Path.Combine(folder,"empty-cleanup"),current,new string[0]);
  }
  static void Integration(string folder){
    string state=(string)typeof(ControlPanel).GetField("StateRoot",Static).GetValue(null);
    string chosen=Path.Combine(folder,"installed app");
    InstallationLocation.Save(state,InstallationLocation.Validate(chosen,state));
    string payload=(string)Call("PreparePackage",true,false);
    typeof(ControlPanel).GetField("payloadRoot",Static).SetValue(null,payload);
    string installed=(string)typeof(ControlPanel).GetProperty("InstalledExe",Static).GetValue(null,null);
    Check(installed==Path.Combine(chosen,"CodexOpening.exe")&&File.Exists(installed),"normal package preparation installs into selected directory");
    Check(payload.StartsWith(Path.Combine(chosen,"releases")+Path.DirectorySeparatorChar)&&File.Exists(Path.Combine(payload,".complete")),"payload extracted under selected installation");
    Check(FileVersionInfo.GetVersionInfo(installed).ProductVersion==FileVersionInfo.GetVersionInfo(Assembly.GetExecutingAssembly().Location).ProductVersion,"self update replaces executable at same custom location");
    Check((File.GetAttributes(installed)&FileAttributes.ReadOnly)!=0,"installed executable retains update protection");
    Check((string)Call("PreparePackage",true,false)==payload,"repeated launches reuse complete package");
    Call("WriteSettings",new OpeningSettings{MediaDirectory=Path.Combine(folder,"media")});
    using(var form=(Form)typeof(ControlPanel).GetConstructor(BindingFlags.NonPublic|BindingFlags.Instance,null,Type.EmptyTypes,null).Invoke(null)){
      Check(form.Controls.Find("InstallationPath",true).Length==0,"installation chooser stays separate from existing settings");
      Descendants(form).OfType<SettingsTab>().Single(tab=>tab.Text=="启动与维护").Checked=true;
      var page=(Panel)form.Controls.Find("MaintenancePage",true)[0];
      form.Show();Application.DoEvents();
      page.AutoScrollPosition=new Point(0,650);Application.DoEvents();
      Check(Descendants(page).OfType<TextBox>().Any(box=>box.Text==chosen),"settings displays the actual installed directory");
      Capture(form,Path.Combine(folder,"installation-settings.png"));form.Close();
    }
  }
  static void Render(string folder){
    var desktop=CreateDesktop("CodexInstall_"+Guid.NewGuid().ToString("N"),IntPtr.Zero,IntPtr.Zero,0,0x1ff,IntPtr.Zero);
    if(desktop==IntPtr.Zero)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
    Exception failure=null;
    var thread=new Thread(()=>{
      try{
        if(!SetThreadDesktop(desktop))throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
        using(var dialog=(Form)Call("InstallationDialog",Path.Combine(folder,"自选程序 目录"),Path.Combine(folder,"ui-state"))){
          Capture(dialog,Path.Combine(folder,"installation-dialog.png"));dialog.Close();
          dialog.DialogResult=DialogResult.Cancel;
          Check(!File.Exists(Path.Combine(folder,"ui-state","installation.json")),"cancelled choice leaves installation state untouched");
        }
        Integration(folder);
      }catch(Exception ex){failure=ex;}
    });
    thread.SetApartmentState(ApartmentState.MTA);thread.Start();thread.Join();CloseDesktop(desktop);
    if(failure!=null)throw failure;
  }
  static int Main(string[] args){
    try{Directory.CreateDirectory(args[0]);if(args[1]=="1")Core(args[0]);Render(args[0]);return 0;}
    catch(Exception ex){Console.Error.WriteLine(ex);return 1;}
  }
}
