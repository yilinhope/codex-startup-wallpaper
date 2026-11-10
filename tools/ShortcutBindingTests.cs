/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;using System.IO;using System.Linq;using System.Reflection;using System.Runtime.InteropServices;using System.Security.Cryptography;using System.Web.Script.Serialization;
class ShortcutBindingTests {
  static string Hash(string file){using(var s=File.OpenRead(file))using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(s));}
  static void Check(bool value,string message){if(!value)throw new Exception(message);}
  static object Property(object value,string name){return value.GetType().InvokeMember(name,BindingFlags.GetProperty,null,value,null);}
  static void Link(string file,string target,string args,string icon,string description){object shell=null,link=null;try{shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{file});foreach(var pair in new[]{new[]{"TargetPath",target},new[]{"Arguments",args},new[]{"IconLocation",icon},new[]{"Description",description}}){if(pair[0]=="IconLocation"&&String.IsNullOrEmpty(pair[1]))continue;link.GetType().InvokeMember(pair[0],BindingFlags.SetProperty,null,link,new object[]{pair[1]});}link.GetType().InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);}finally{if(link!=null)Marshal.ReleaseComObject(link);if(shell!=null)Marshal.ReleaseComObject(shell);}}
  static string Read(string file,string name){object shell=null,link=null;try{shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{file});return (string)Property(link,name);}finally{if(link!=null)Marshal.ReleaseComObject(link);if(shell!=null)Marshal.ReleaseComObject(shell);}}
  static string RecordFile(string root,string original){var json=new JavaScriptSerializer();return Directory.GetFiles(Path.Combine(root,"shortcut-backups"),"record.json",SearchOption.AllDirectories).Last(f=>json.Deserialize<ShortcutBinding.Record>(File.ReadAllText(f)).OriginalPath==original);}
  [STAThread]static int Main(string[] args){try{Run(args);return 0;}catch(Exception error){Console.WriteLine("FAIL "+error.GetType().Name+" HRESULT="+error.HResult+" "+error.Message);if(error.InnerException!=null)Console.WriteLine("INNER "+error.InnerException.GetType().Name+" "+error.InnerException.Message);return 1;}}
  static void Run(string[] args){
    string root=Path.GetFullPath(args[0]);Directory.CreateDirectory(root);string launcher=Path.Combine(root,"manager.exe");File.WriteAllText(launcher,"test placeholder; never executed");
    var official=ShortcutBinding.DiscoverOfficial();Check(File.Exists(official.Exe)&&official.AppId.StartsWith("OpenAI.Codex_"),"Official identity discovery");Console.WriteLine("CHECK discovery");
    var binder=new ShortcutBinding(root,launcher);string icon=Path.GetFullPath(args[1])+",0";
    string separate=Path.Combine(root,"ChatGPT 增强启动.lnk");
    var fallbackRoots=new[]{new ShortcutBinding.ScanRoot(root,"测试桌面")};
    Check(binder.Discover(official,fallbackRoots).Candidates.Count==0,"Store app installed but no shortcut file");
    binder.CreateMatchingShortcut(separate,official);
    string separateIcon=Read(separate,"IconLocation"),separateHash=Hash(separate);
    Check(Read(separate,"TargetPath")==launcher&&Read(separate,"Arguments")=="--launch","Separate shortcut launches enhanced entry");
    Check(separateIcon.EndsWith(",0")&&File.Exists(separateIcon.Substring(0,separateIcon.Length-2)),"Separate shortcut uses a cached official icon");
    bool collision=false;try{binder.CreateMatchingShortcut(separate,official);}catch(IOException){collision=true;}
    Check(collision&&Hash(separate)==separateHash&&binder.ActiveCount()==0,"Do not overwrite or register the independent shortcut as a binding");
    Check(binder.Discover(official,fallbackRoots).Candidates.Count==0,"Independent shortcut must not be offered as an official original");
    Console.WriteLine("PASS: Store app without a .lnk, separate enhanced shortcut with official icon, no overwrite");
    string original=Path.Combine(root,"我的 Codex 原图标.lnk");Link(original,official.Exe,"",icon,"Keep description");string baseline=Hash(original),oldIcon=Read(original,"IconLocation");
    binder.Bind(original,official);Check(Read(original,"TargetPath")==launcher&&Read(original,"Arguments")=="--launch","Bound command");Check(Read(original,"IconLocation")==oldIcon&&Read(original,"Description")=="Keep description","Preserve icon and description");Check(binder.ActiveCount()==1,"Active binding");
    int directories=Directory.GetDirectories(Path.Combine(root,"shortcut-backups")).Length;string bound=Hash(original);binder.Bind(original,official);Check(Hash(original)==bound&&Directory.GetDirectories(Path.Combine(root,"shortcut-backups")).Length==directories,"Repeated binding must preserve first backup");
    binder.RestoreAll();Check(Hash(original)==baseline&&binder.ActiveCount()==0,"Byte-exact restoration");Console.WriteLine("CHECK roundtrip");
    string unrelated=Path.Combine(root,"Not official.lnk");Link(unrelated,launcher,"","","");string unrelatedHash=Hash(unrelated);bool refused=false;try{binder.Bind(unrelated,official);}catch(InvalidOperationException){refused=true;}Check(refused&&Hash(unrelated)==unrelatedHash,"Do not bind unrelated link");
    string custom=Path.Combine(root,"Custom arguments.lnk");Link(custom,official.Exe,"--custom",icon,"");refused=false;try{binder.Bind(custom,official);}catch(InvalidOperationException){refused=true;}Check(refused,"Custom command rejection");
    binder.Bind(original,official);Link(original,launcher,"--launch",icon,"Edited elsewhere");string edited=Hash(original);binder.RestoreAll();Check(Hash(original)==edited&&binder.ActiveCount()==1,"External changes must survive restore");
    string missing=Path.Combine(root,"Missing bound link.lnk");Link(missing,official.Exe,"",icon,"");string missingHash=Hash(missing);binder.Bind(missing,official);File.Delete(missing);binder.RestoreAll();Check(Hash(missing)==missingHash,"Restore deleted bound link");
    string interrupted=Path.Combine(root,"Prepared transaction.lnk");Link(interrupted,official.Exe,"",icon,"");string interruptedHash=Hash(interrupted);binder.Bind(interrupted,official);var json=new JavaScriptSerializer();string journal=RecordFile(root,interrupted);var record=json.Deserialize<ShortcutBinding.Record>(File.ReadAllText(journal));record.State="prepared";File.WriteAllText(journal,json.Serialize(record));binder.RestoreAll();Check(Hash(interrupted)==interruptedHash,"Recovery after publish-before-commit interruption");
    string damaged=Path.Combine(root,"Damaged backup.lnk");Link(damaged,official.Exe,"",icon,"");binder.Bind(damaged,official);string damagedBound=Hash(damaged);journal=RecordFile(root,damaged);File.AppendAllText(Path.Combine(Path.GetDirectoryName(journal),"original.lnk"),"damage");binder.RestoreAll();Check(Hash(damaged)==damagedBound,"Do not restore corrupt backup");
    string implicitIcon=Path.Combine(root,"AppsFolder original.lnk");Link(implicitIcon,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"shell:AppsFolder\\"+official.AppId,"","");string implicitHash=Hash(implicitIcon);binder.Bind(implicitIcon,official);Check(Read(implicitIcon,"IconLocation").Contains("original.ico"),"Implicit icon snapshot");binder.RestoreAll();Check(Hash(implicitIcon)==implicitHash,"Restore AppsFolder link");
    string discoveryRoot=Path.Combine(root,"discovery"),desktop=Path.Combine(discoveryRoot,"desktop"),taskbar=Path.Combine(discoveryRoot,"taskbar"),shared=Path.Combine(discoveryRoot,"shared");Directory.CreateDirectory(desktop);Directory.CreateDirectory(taskbar);Directory.CreateDirectory(shared);
    var discoveryBinder=new ShortcutBinding(discoveryRoot,launcher);
    string desktopLink=Path.Combine(desktop,"我的工作台.lnk"),taskbarLink=Path.Combine(taskbar,"Codex.lnk"),sharedLink=Path.Combine(shared,"ChatGPT.lnk");
    Link(desktopLink,official.Exe,"",icon,"");Link(taskbarLink,official.Exe,"",icon,"");Link(sharedLink,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),"shell:AppsFolder\\"+official.AppId,"","");
    Link(Path.Combine(desktop,"Codex unrelated.lnk"),launcher,"",icon,"");Link(Path.Combine(desktop,"Codex custom.lnk"),official.Exe,"--custom",icon,"");Link(Path.Combine(desktop,"Codex enhanced.lnk"),launcher,"--launch",icon,"");
    var scanRoots=new[]{new ShortcutBinding.ScanRoot(desktop,"桌面"),new ShortcutBinding.ScanRoot(taskbar,"任务栏固定"),new ShortcutBinding.ScanRoot(shared,"公共桌面"),new ShortcutBinding.ScanRoot(desktop,"重复目录"),new ShortcutBinding.ScanRoot(Path.Combine(root,"absent"),"缺失目录")};
    string desktopOriginal=Hash(desktopLink),taskbarOriginal=Hash(taskbarLink);var candidates=discoveryBinder.Discover(official,scanRoots);
    Check(candidates.Candidates.Count==3,"Identity-based discovery and path deduplication");Check(candidates.Candidates.Any(c=>c.Name=="我的工作台"&&c.Location=="桌面"),"Custom filename must still be recognized");Check(candidates.Candidates.Any(c=>c.Path==taskbarLink&&c.Location=="任务栏固定"),"Taskbar location");
    Check(Hash(desktopLink)==desktopOriginal&&Hash(taskbarLink)==taskbarOriginal&&!Directory.Exists(Path.Combine(discoveryRoot,"shortcut-backups")),"Discovery must be read-only");
    discoveryBinder.Bind(taskbarLink,official);candidates=discoveryBinder.Discover(official,scanRoots);Check(candidates.Candidates.Single(c=>c.Path==taskbarLink).AlreadyBound,"Bound item status");Check(Hash(desktopLink)==desktopOriginal,"Only selected candidate may change");discoveryBinder.RestoreAll();Check(Hash(taskbarLink)==taskbarOriginal,"Discovered target restore");
    Check(discoveryBinder.Discover(official,new[]{new ShortcutBinding.ScanRoot(Path.Combine(root,"absent"),"空目录")}).Candidates.Count==0,"Empty discovery result");
    Console.WriteLine("PASS: official discovery, preserved name/icon/description, idempotence, exact restore, wrong target/custom args rejection, external edit conflict, missing link, interrupted transaction, corrupt backup, AppsFolder icon snapshot");
    Console.WriteLine("PASS: desktop/taskbar/public discovery, custom filenames, false-positive exclusions, path deduplication, read-only scan, selected-only binding, already-bound status and restoration");
  }
}
