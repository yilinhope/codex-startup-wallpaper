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
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

internal sealed class ShortcutBinding {
  internal sealed class Official {public string Exe;public string AppId;}
  internal sealed class ScanRoot {public string Directory,Location;public ScanRoot(string directory,string location){Directory=directory;Location=location;}}
  internal sealed class Candidate {public string Path,Name,Location;public bool AlreadyBound;}
  internal sealed class Discovery {public readonly List<Candidate> Candidates=new List<Candidate>();public int Skipped;}
  public sealed class Record {public string OriginalPath{get;set;}public string OriginalHash{get;set;}public string BoundHash{get;set;}public string State{get;set;}public string CreatedUtc{get;set;}}
  sealed class LinkData {public string Target,Arguments,Icon,Description,Hotkey;public int WindowStyle;}
  [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct ShellInfo {public IntPtr Icon;public int Index;public uint Attributes;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]public string Display;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)]public string Type;}
  [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SHGetFileInfo(string path,uint attributes,ref ShellInfo info,uint size,uint flags);
  [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr icon);
  [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern void SHChangeNotify(uint change,uint flags,string item,IntPtr other);
  readonly string root,launcher;readonly JavaScriptSerializer json=new JavaScriptSerializer();
  internal ShortcutBinding(string stateRoot,string launcherPath){root=Path.GetFullPath(Path.Combine(stateRoot,"shortcut-backups"));launcher=Path.GetFullPath(launcherPath);}
  static string Hash(string file){using(var stream=File.OpenRead(file))using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");}
  static void RegularPath(string path,bool exists){
    string full=Path.GetFullPath(path);if(full.StartsWith(@"\\"))throw new InvalidOperationException("暂不支持网络路径中的快捷方式。");
    for(string p=full;!String.IsNullOrEmpty(p);p=Path.GetDirectoryName(p)){if(File.Exists(p)||Directory.Exists(p)){if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("路径包含目录链接，未修改快捷方式。");}}
    if(exists&&!File.Exists(full))throw new FileNotFoundException("快捷方式或备份不存在。",full);
  }
  static object Get(object value,string property){return value.GetType().InvokeMember(property,BindingFlags.GetProperty,null,value,null);}
  static void Set(object value,string property,object data){value.GetType().InvokeMember(property,BindingFlags.SetProperty,null,value,new[]{data});}
  static LinkData ReadLink(string file){object shell=null,link=null;try{shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{file});return new LinkData{Target=(string)Get(link,"TargetPath"),Arguments=(string)Get(link,"Arguments"),Icon=(string)Get(link,"IconLocation"),Description=(string)Get(link,"Description"),Hotkey=(string)Get(link,"Hotkey"),WindowStyle=Convert.ToInt32(Get(link,"WindowStyle"))};}finally{if(link!=null)Marshal.ReleaseComObject(link);if(shell!=null)Marshal.ReleaseComObject(shell);}}
  static void WriteLink(string file,string target,string args,string working,LinkData original,string icon){object shell=null,link=null;try{shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{file});Set(link,"TargetPath",target);Set(link,"Arguments",args);Set(link,"WorkingDirectory",working);Set(link,"IconLocation",icon);Set(link,"Description",original.Description);Set(link,"Hotkey",original.Hotkey);Set(link,"WindowStyle",original.WindowStyle);link.GetType().InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);}finally{if(link!=null)Marshal.ReleaseComObject(link);if(shell!=null)Marshal.ReleaseComObject(shell);}}
  static string AppId(string file){object shell=null,folder=null,item=null;try{shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));folder=shell.GetType().InvokeMember("NameSpace",BindingFlags.InvokeMethod,null,shell,new object[]{Path.GetDirectoryName(file)});if(folder==null)return null;item=folder.GetType().InvokeMember("ParseName",BindingFlags.InvokeMethod,null,folder,new object[]{Path.GetFileName(file)});return item==null?null:item.GetType().InvokeMember("ExtendedProperty",BindingFlags.InvokeMethod,null,item,new object[]{"System.AppUserModel.ID"}) as string;}finally{if(item!=null)Marshal.ReleaseComObject(item);if(folder!=null)Marshal.ReleaseComObject(folder);if(shell!=null)Marshal.ReleaseComObject(shell);}}
  static bool Same(string a,string b){return String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
  static bool IsOfficial(LinkData link,string file,Official official){
    if(Same(link.Target,official.Exe)&&String.IsNullOrWhiteSpace(link.Arguments))return true;
    string appId=AppId(file);if(Same(appId,official.AppId)&&String.IsNullOrWhiteSpace(link.Arguments)&&(String.IsNullOrEmpty(link.Target)||Same(link.Target,official.Exe)||Same(link.Target,official.AppId)||Same(link.Target,"shell:AppsFolder\\"+official.AppId)))return true;
    return Same(link.Target,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"))&&Same(link.Arguments.Trim().Trim('"'),"shell:AppsFolder\\"+official.AppId);
  }
  static string PreserveIcon(string source,LinkData original,string directory){
    if(!String.IsNullOrWhiteSpace(original.Icon)&&original.Icon!=",0")return original.Icon;
    var info=new ShellInfo();if(SHGetFileInfo(source,0,ref info,(uint)Marshal.SizeOf(typeof(ShellInfo)),0x100)==IntPtr.Zero||info.Icon==IntPtr.Zero)throw new InvalidOperationException("无法读取原图标，快捷方式未修改。");
    try{string file=Path.Combine(directory,"original.ico");using(var icon=(Icon)Icon.FromHandle(info.Icon).Clone())using(var stream=File.Create(file))icon.Save(stream);return file+",0";}finally{DestroyIcon(info.Icon);}
  }
  void Save(string directory,Record record){string file=Path.Combine(directory,"record.json"),temp=file+".tmp";File.WriteAllText(temp,json.Serialize(record));if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);}
  IEnumerable<string> Entries(){if(!Directory.Exists(root))yield break;RegularPath(root,false);foreach(string directory in Directory.GetDirectories(root)){Guid id;if(!Guid.TryParseExact(Path.GetFileName(directory),"N",out id))continue;RegularPath(directory,false);if(File.Exists(Path.Combine(directory,"record.json")))yield return directory;}}
  Record ReadRecord(string directory){string file=Path.Combine(directory,"record.json");RegularPath(file,true);var r=json.Deserialize<Record>(File.ReadAllText(file));if(r==null||String.IsNullOrEmpty(r.OriginalPath)||!Same(Path.GetExtension(r.OriginalPath),".lnk")||String.IsNullOrEmpty(r.OriginalHash))throw new InvalidDataException("快捷方式备份记录无效。");return r;}
  internal int ActiveCount(){int count=0;foreach(string entry in Entries())if(ReadRecord(entry).State!="restored")count++;return count;}
  internal Discovery Discover(Official official,IEnumerable<ScanRoot> locations=null){
    var result=new Discovery();var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var active=new Dictionary<string,Record>(StringComparer.OrdinalIgnoreCase);
    try{foreach(string entry in Entries()){try{var r=ReadRecord(entry);if(r.State!="restored")active[Path.GetFullPath(r.OriginalPath)]=r;}catch{result.Skipped++;}}}catch{result.Skipped++;}
    if(locations==null)locations=new[]{
      new ScanRoot(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"桌面"),
      new ScanRoot(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),"公共桌面"),
      new ScanRoot(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"Microsoft","Internet Explorer","Quick Launch","User Pinned","TaskBar"),"任务栏固定")};
    foreach(var location in locations){
      if(String.IsNullOrWhiteSpace(location.Directory)||!Directory.Exists(location.Directory))continue;
      string[] files;try{RegularPath(location.Directory,false);files=Directory.GetFiles(location.Directory,"*.lnk",SearchOption.TopDirectoryOnly);}catch{result.Skipped++;continue;}
      Array.Sort(files,StringComparer.OrdinalIgnoreCase);
      foreach(string candidate in files){
        try{
          string file=Path.GetFullPath(candidate);if(!seen.Add(file))continue;RegularPath(file,true);var link=ReadLink(file);
          bool bound=false;Record record;
          if(Same(link.Target,launcher)){if(link.Arguments!="--launch"||!active.TryGetValue(file,out record)||String.IsNullOrEmpty(record.BoundHash)||Hash(file)!=record.BoundHash)continue;bound=true;}
          else if(!IsOfficial(link,file,official))continue;
          result.Candidates.Add(new Candidate{Path=file,Name=Path.GetFileNameWithoutExtension(file),Location=location.Location,AlreadyBound=bound});
        }catch{result.Skipped++;}
      }
    }
    return result;
  }
  internal void CreateMatchingShortcut(string destination,Official official){
    string file=Path.GetFullPath(destination),folder=Path.GetDirectoryName(file);
    if(!Same(Path.GetExtension(file),".lnk"))throw new InvalidOperationException("请选择 .lnk 快捷方式。");
    RegularPath(file,false);RegularPath(launcher,true);
    if(File.Exists(file))throw new IOException("该位置已有同名快捷方式，请改用其他名称。");
    string cache=Path.Combine(Path.GetDirectoryName(launcher),"icons");
    RegularPath(cache,false);
    string icon=TaskbarIdentity.CacheOfficialIcon(official.Exe,cache)+",0";
    string temp=Path.Combine(folder,".codex-new-"+Guid.NewGuid().ToString("N")+".lnk");
    try{
      WriteLink(temp,launcher,"--launch",Path.GetDirectoryName(launcher),new LinkData{Description="Codex 增强启动",Hotkey="",WindowStyle=1},icon);
      TaskbarIdentity.ConfigureShortcut(temp);
      var link=ReadLink(temp);
      if(!Same(link.Target,launcher)||link.Arguments!="--launch"||!Same(link.Icon,icon))throw new IOException("新快捷方式验证失败，未创建入口。");
      File.Move(temp,file);
    }finally{if(File.Exists(temp))File.Delete(temp);}
  }
  internal string Bind(string selected,Official official){
    string file=Path.GetFullPath(selected);RegularPath(file,true);RegularPath(root,false);RegularPath(launcher,true);
    if(!Same(Path.GetExtension(file),".lnk"))throw new InvalidOperationException("请选择 .lnk 快捷方式。");
    foreach(string entry in Entries()){
      var existing=ReadRecord(entry);if(existing.State=="restored"||!Same(existing.OriginalPath,file))continue;
      string current=Hash(file);if(current==existing.BoundHash){string existingBackup=Path.Combine(entry,"original.lnk");RegularPath(existingBackup,true);if(Hash(existingBackup)!=existing.OriginalHash)throw new IOException("原始备份校验失败，未进行重复绑定。");return "该图标已绑定，原始备份保持不变。";}
      if(current!=existing.OriginalHash)throw new InvalidOperationException("该图标在上次操作后已被修改，请先核对备份记录，未覆盖当前文件。");
      existing.State="restored";Save(entry,existing);
    }
    string originalHash=Hash(file);var original=ReadLink(file);if(Same(original.Target,launcher))throw new InvalidOperationException("这是本程序的新入口，请选择原来的官方 Codex 快捷方式。");
    if(!IsOfficial(original,file,official))throw new InvalidOperationException("未确认这是当前官方 Codex 的普通快捷方式，未修改。自定义启动参数暂不支持绑定。");
    if(Hash(file)!=originalHash)throw new IOException("校验期间快捷方式发生变化，未绑定。");
    var record=new Record{OriginalPath=file,OriginalHash=originalHash,State="prepared",CreatedUtc=DateTime.UtcNow.ToString("o")};
    string directory=Path.Combine(root,Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory);string backup=Path.Combine(directory,"original.lnk");File.Copy(file,backup,false);if(Hash(backup)!=record.OriginalHash||Hash(file)!=record.OriginalHash)throw new IOException("备份期间快捷方式发生变化，未绑定。");
    Save(directory,record);string icon=PreserveIcon(file,original,directory),temp=Path.Combine(Path.GetDirectoryName(file),".codex-binding-"+Guid.NewGuid().ToString("N")+".lnk");
    try{
      Save(directory,record);WriteLink(temp,launcher,"--launch",Path.GetDirectoryName(launcher),original,icon);TaskbarIdentity.ConfigureShortcut(temp);
      var bound=ReadLink(temp);if(!Same(bound.Target,launcher)||bound.Arguments!="--launch"||bound.Icon!=icon)throw new IOException("新快捷方式验证失败，未替换原图标。");
      record.BoundHash=Hash(temp);Save(directory,record);
      RegularPath(file,true);if(Hash(file)!=record.OriginalHash)throw new IOException("原快捷方式已变化，未覆盖。");
      File.Replace(temp,file,null);record.State="bound";Save(directory,record);SHChangeNotify(0x2000,5,file,IntPtr.Zero);
      return "已绑定“"+Path.GetFileNameWithoutExtension(file)+"”；名称和图标保留，原件已备份。";
    }finally{if(File.Exists(temp))File.Delete(temp);}
  }
  internal string RestoreAll(){
    int restored=0;var conflicts=new List<string>();
    foreach(string directory in Entries()){
      Record record=null;string temp=null;
      try{
        record=ReadRecord(directory);if(record.State=="restored")continue;
        string backup=Path.Combine(directory,"original.lnk");RegularPath(backup,true);if(Hash(backup)!=record.OriginalHash)throw new IOException("备份校验失败");
        string file=Path.GetFullPath(record.OriginalPath);RegularPath(file,false);if(!Directory.Exists(Path.GetDirectoryName(file)))throw new IOException("原目录已不存在");
        if(File.Exists(file)&&Hash(file)==record.OriginalHash){record.State="restored";Save(directory,record);restored++;continue;}
        if(File.Exists(file)){var link=ReadLink(file);if(String.IsNullOrEmpty(record.BoundHash)||Hash(file)!=record.BoundHash||!Same(link.Target,launcher)||link.Arguments!="--launch")throw new IOException("绑定后已被其他程序修改");}
        temp=Path.Combine(Path.GetDirectoryName(file),".codex-restore-"+Guid.NewGuid().ToString("N")+".lnk");File.Copy(backup,temp,false);
        if(File.Exists(file)){if(Hash(file)!=record.BoundHash)throw new IOException("还原前文件发生变化");File.Replace(temp,file,null);}else File.Move(temp,file);
        if(Hash(file)!=record.OriginalHash)throw new IOException("还原后校验失败");record.State="restored";Save(directory,record);SHChangeNotify(0x2000,5,file,IntPtr.Zero);restored++;
      }catch(Exception e){conflicts.Add((record==null?Path.GetFileName(directory):Path.GetFileName(record.OriginalPath))+"："+e.Message);}
      finally{if(temp!=null&&File.Exists(temp))File.Delete(temp);}
    }
    return "已还原 "+restored+" 个快捷方式。"+(conflicts.Count==0?"备份仍保留。":" 未覆盖 "+conflicts.Count+" 项："+String.Join("；",conflicts));
  }
  internal static Official DiscoverOfficial(){
    const string script="$p=Get-AppxPackage -Name OpenAI.Codex|Select-Object -First 1;if(!$p -or $p.SignatureKind -ne 'Store'){exit 2};$exe=Join-Path $p.InstallLocation 'app\\ChatGPT.exe';[xml]$m=Get-Content -LiteralPath (Join-Path $p.InstallLocation 'AppxManifest.xml');$a=@($m.Package.Applications.Application|Where-Object {($_.Executable -replace '/','\\') -ieq 'app\\ChatGPT.exe'});if($a.Count -ne 1){exit 3};[pscustomobject]@{exe=$exe;appId=($p.PackageFamilyName+'!'+$a[0].Id)}|ConvertTo-Json -Compress";
    using(var p=Process.Start(new ProcessStartInfo("powershell.exe","-NoProfile -NonInteractive -Command \""+script+"\""){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,RedirectStandardOutput=true,RedirectStandardError=true})){
      var output=p.StandardOutput.ReadToEndAsync();var error=p.StandardError.ReadToEndAsync();if(!p.WaitForExit(10000)){p.Kill();throw new Exception("读取官方安装信息超时。");}System.Threading.Tasks.Task.WaitAll(output,error);if(p.ExitCode!=0)throw new Exception("无法确认当前官方 Codex 安装。");var info=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(output.Result);return new Official{Exe=Path.GetFullPath((string)info["exe"]),AppId=(string)info["appId"]};
    }
  }
}
