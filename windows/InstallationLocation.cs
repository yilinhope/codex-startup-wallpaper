/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Diagnostics;
using System.IO;
using System.Web.Script.Serialization;

internal static class InstallationLocation {
  internal const string Executable="CodexOpening.exe";
  internal static readonly string Default=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","CodexOpening");
  sealed class Settings {public string Directory {get;set;}}
  static string SettingsFile(string state){return Path.Combine(state,"installation.json");}

  internal static string Read(string state){
    var file=SettingsFile(state);
    if(!File.Exists(file))return Default;
    try{
      var settings=new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(file));
      var path=settings==null?null:MediaStorage.Normalize(settings.Directory);
      if(path==null||path==Path.GetPathRoot(path))throw new IOException();
      return path;
    }catch(Exception ex){throw new IOException("安装目录记录无法读取，请检查 "+file+"。",ex);}
  }
  internal static bool Known(string state,string directory){
    return File.Exists(SettingsFile(state))||OwnedExecutable(Path.Combine(directory,Executable));
  }
  static bool OwnedExecutable(string file){
    return File.Exists(file)&&FileVersionInfo.GetVersionInfo(file).ProductName=="Codex Opening";
  }
  internal static bool Contains(string parent,string child){
    return String.Equals(parent,child,StringComparison.OrdinalIgnoreCase)||
      child.StartsWith(parent.TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
  }
  internal static void CheckPlainPath(string path){
    for(var part=new DirectoryInfo(path);part!=null;part=part.Parent)
      if((part.Exists||File.Exists(part.FullName))&&!MediaStorage.Plain(part.FullName))
        throw new IOException("安装目录不能经过目录链接，请选择实际文件夹。");
  }
  internal static string Validate(string directory,string state){
    var path=MediaStorage.Normalize(directory);
    if(path==null||path==Path.GetPathRoot(path))throw new IOException("请选择完整的程序文件夹路径。");
    if(Contains(path,state)||Contains(state,path))throw new IOException("请选择独立的程序目录，设置与备份目录需要单独保留。");
    CheckPlainPath(path);
    var executable=Path.Combine(path,Executable);
    if(File.Exists(executable)&&!OwnedExecutable(executable))throw new IOException("这个目录中有同名的其他程序，请另选文件夹。");
    if(File.Exists(executable)&&!MediaStorage.Plain(executable))throw new IOException("程序文件是链接，请另选文件夹。");
    CheckPlainPath(Path.Combine(path,"releases"));
    return MediaStorage.Writable(path);
  }
  internal static void Save(string state,string directory){
    Directory.CreateDirectory(state);
    var file=SettingsFile(state);
    if(File.Exists(file)&&String.Equals(Read(state),directory,StringComparison.OrdinalIgnoreCase))return;
    var temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
    try{
      File.WriteAllText(temp,new JavaScriptSerializer().Serialize(new Settings{Directory=directory}));
      if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);
    }finally{if(File.Exists(temp))File.Delete(temp);}
  }
}
