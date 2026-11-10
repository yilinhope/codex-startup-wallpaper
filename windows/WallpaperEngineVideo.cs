/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Microsoft.Win32;

internal static class WallpaperEngineVideo {
  internal sealed class Entry {
    internal readonly string Title, Path, Source, WorkshopId;
    internal readonly long Bytes;
    internal Entry(string title,string path,string source,long bytes,string id){Title=title;Path=path;Source=source;Bytes=bytes;WorkshopId=id;}
  }
  internal sealed class Catalog {
    internal readonly Entry[] Videos;
    readonly string[] libraries;
    internal Catalog(IEnumerable<string> libraries,IEnumerable<string> engines){this.libraries=libraries.ToArray();Videos=Scan(this.libraries,engines);}
    internal Entry Find(string id,out string problem){return FindWorkshop(libraries,id,out problem);}
  }
  static string NumericId(string value){
    ulong id;
    return value!=null&&value.Length<=20&&Regex.IsMatch(value,@"\A[0-9]+\z")&&UInt64.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out id)&&id!=0?id.ToString(CultureInfo.InvariantCulture):null;
  }
  internal static string WorkshopId(string input){
    string value=(input??"").Trim();if(value.Length>2048)return null;
    var id=NumericId(value);if(id!=null)return id;
    Uri uri;
    if(!Uri.TryCreate(value,UriKind.Absolute,out uri)||uri.UserInfo.Length!=0||!uri.IsDefaultPort)return null;
    if(uri.Scheme=="steam"&&uri.Host=="url"){
      const string prefix="/CommunityFilePage/";
      return uri.AbsolutePath.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)?NumericId(uri.AbsolutePath.Substring(prefix.Length).TrimEnd('/')):null;
    }
    if((uri.Scheme!="https"&&uri.Scheme!="http")||(uri.Host!="steamcommunity.com"&&uri.Host!="www.steamcommunity.com"))return null;
    var path=uri.AbsolutePath.TrimEnd('/');
    if(!path.Equals("/sharedfiles/filedetails",StringComparison.OrdinalIgnoreCase)&&!path.Equals("/workshop/filedetails",StringComparison.OrdinalIgnoreCase))return null;
    var ids=uri.Query.TrimStart('?').Split('&').Where(p=>p.StartsWith("id=",StringComparison.OrdinalIgnoreCase)).ToArray();
    return ids.Length==1?NumericId(ids[0].Substring(3)):null;
  }
  internal static Uri WorkshopPage(string id,bool steam){
    if(NumericId(id)!=id||id==null)throw new ArgumentException("无效的创意工坊 ID。");
    return new Uri((steam?"steam://url/CommunityFilePage/":"https://steamcommunity.com/sharedfiles/filedetails/?id=")+id);
  }
  static Dictionary<string,object> ObjectAt(Dictionary<string,object> value,string key){object item;return value!=null&&value.TryGetValue(key,out item)?item as Dictionary<string,object>:null;}
  static string TextAt(Dictionary<string,object> value,string key){object item;return value!=null&&value.TryGetValue(key,out item)?item as string:null;}
  static Dictionary<string,object> ReadObject(string path){
    if(new FileInfo(path).Length>16*1024*1024)throw new IOException();
    return new JavaScriptSerializer{MaxJsonLength=16*1024*1024}.Deserialize<Dictionary<string,object>>(File.ReadAllText(path));
  }
  static string DrivePath(string path){
    if(String.IsNullOrWhiteSpace(path)||!Regex.IsMatch(path,@"\A[A-Za-z]:[\\/]")||path.IndexOf(':',2)>=0)return null;
    try{var full=Path.GetFullPath(path);return full.Length>3?full.TrimEnd(Path.DirectorySeparatorChar):full;}catch(ArgumentException){return null;}catch(IOException){return null;}catch(NotSupportedException){return null;}
  }
  static string RegistryPath(string key,string value){
    try{return Registry.GetValue(key,value,null) as string;}catch{return null;}
  }
  internal static IEnumerable<string> LibraryPaths(string vdf){
    foreach(Match match in Regex.Matches(vdf,"(?m)^[ \\t]*\"path\"[ \\t]+\"((?:\\\\[\"\\\\]|[^\"\\r\\n])*)\"")){
      var path=DrivePath(match.Groups[1].Value.Replace("\\\\","\\").Replace("\\\"","\""));
      if(path!=null)yield return path;
    }
  }
  static bool Plain(string path){
    try{return (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;}catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
  }
  static IEnumerable<string> Directories(string root){
    if(!Directory.Exists(root)||!Plain(root))return Enumerable.Empty<string>();
    try{return Directory.GetDirectories(root).Where(Plain);}catch(IOException){return Enumerable.Empty<string>();}catch(UnauthorizedAccessException){return Enumerable.Empty<string>();}
  }
  static Entry ReadVideo(string path,string title,string source,string id){
    path=DrivePath(path);
    if(path==null||!OpeningMedia.SupportsSource(Path.GetExtension(path))||!Plain(path))return null;
    try{
      using(var file=File.OpenRead(path)){
        if(!OpeningMedia.MatchesSource(file,Path.GetExtension(path)))return null;
        return new Entry(String.IsNullOrWhiteSpace(title)?Path.GetFileNameWithoutExtension(path):title.Trim(),path,source,file.Length,id);
      }
    }catch(IOException){}catch(UnauthorizedAccessException){}
    return null;
  }
  static void AddEntry(Dictionary<string,Entry> found,Entry video){
    if(video!=null&&!found.ContainsKey(video.Path))found.Add(video.Path,video);
  }
  static void AddVideo(Dictionary<string,Entry> found,string path,string title,string source){
    AddEntry(found,ReadVideo(path,title,source,null));
  }
  static Entry ReadProject(string folder,string source,string id,out string problem){
    problem=null;
    var manifest=Path.Combine(folder,"project.json");
    if(!Plain(manifest))return null;
    try{
      var project=ReadObject(manifest);
      var name=TextAt(project,"file");
      if(!String.Equals(TextAt(project,"type"),"video",StringComparison.OrdinalIgnoreCase)||!OpeningMedia.SupportsSource(Path.GetExtension(name))){
        problem="这个作品没有支持的视频文件。";return null;
      }
      if(Path.IsPathRooted(name)||name.IndexOf(':')>=0){problem="这个作品的视频路径不可用。";return null;}
      var path=Path.GetFullPath(Path.Combine(folder,name));
      if(!path.StartsWith(folder+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)){problem="这个作品的视频路径不可用。";return null;}
      for(var parent=Path.GetDirectoryName(path);!String.Equals(parent,folder,StringComparison.OrdinalIgnoreCase);parent=Path.GetDirectoryName(parent))
        if(parent==null||!Plain(parent))return null;
      object declared;
      if(id==null&&project.TryGetValue("workshopid",out declared))id=NumericId(Convert.ToString(declared,CultureInfo.InvariantCulture));
      return ReadVideo(path,TextAt(project,"title"),source,id);
    }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(InvalidOperationException){}
    return null;
  }
  static void AddProject(Dictionary<string,Entry> found,string folder,string source,string id=null){
    string problem;AddEntry(found,ReadProject(folder,source,id,out problem));
  }
  static string WorkshopRoot(string library){return Path.Combine(library,"steamapps","workshop","content","431960");}
  internal static Entry FindWorkshop(IEnumerable<string> libraries,string id,out string problem){
    problem=null;if(id==null||NumericId(id)!=id)return null;
    foreach(var library in libraries){
      var root=WorkshopRoot(library);var folder=Path.Combine(root,id);
      if(!Plain(root)||!Plain(folder))continue;
      string detail;
      var entry=ReadProject(folder,"创意工坊",id,out detail);
      if(entry!=null){problem=null;return entry;}
      if(detail!=null)problem=detail;
    }
    return null;
  }
  static void AddRemembered(Dictionary<string,Entry> found,string config){
    try{
      var user=ObjectAt(ReadObject(config),Environment.UserName);
      var properties=ObjectAt(user,"wproperties");
      if(properties!=null)foreach(var file in properties.Keys)AddVideo(found,file,null,"已添加文件");
      var general=ObjectAt(user,"general");if(general==null)return;
      var selections=new List<Dictionary<string,object>>{ObjectAt(general,"wallpaperconfig")};
      object recent;
      if(general.TryGetValue("wallpaperconfigrecent",out recent)&&recent is System.Collections.IList)
        foreach(var item in (System.Collections.IList)recent)selections.Add(ObjectAt(item as Dictionary<string,object>,"config"));
      foreach(var selection in selections){
        var screens=ObjectAt(selection,"selectedwallpapers");
        if(screens!=null)foreach(var screen in screens.Values)AddVideo(found,TextAt(screen as Dictionary<string,object>,"file"),null,"已添加文件");
      }
    }catch(IOException){}catch(UnauthorizedAccessException){}catch(ArgumentException){}catch(InvalidOperationException){}
  }
  internal static Entry[] Scan(IEnumerable<string> libraries,IEnumerable<string> engines){
    var found=new Dictionary<string,Entry>(StringComparer.OrdinalIgnoreCase);
    foreach(var library in libraries){
      foreach(var folder in Directories(WorkshopRoot(library))){
        var id=NumericId(Path.GetFileName(folder));
        if(id!=null)AddProject(found,folder,"创意工坊",id);
      }
    }
    foreach(var engine in engines){
      foreach(var group in Directories(Path.Combine(engine,"projects"))){
        var name=Path.GetFileName(group);
        if(String.Equals(name,"templates",StringComparison.OrdinalIgnoreCase))continue;
        string source=String.Equals(name,"defaultprojects",StringComparison.OrdinalIgnoreCase)?"内置壁纸":"本地项目";
        AddProject(found,group,source);
        foreach(var folder in Directories(group))AddProject(found,folder,source);
      }
      AddRemembered(found,Path.Combine(engine,"config.json"));
    }
    return found.Values.OrderBy(x=>x.Title,StringComparer.CurrentCultureIgnoreCase).ThenBy(x=>x.Path,StringComparer.OrdinalIgnoreCase).ToArray();
  }
  internal static Catalog OpenCatalog(){
    var libraries=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    var engines=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    foreach(var candidate in new[]{RegistryPath(@"HKEY_CURRENT_USER\Software\Valve\Steam","SteamPath"),
      RegistryPath(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam","InstallPath"),
      RegistryPath(@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam","InstallPath"),
      Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),"Steam")}){
      var steam=DrivePath(candidate);if(steam==null||!Directory.Exists(steam))continue;
      libraries.Add(steam);
      try{
        var file=new FileInfo(Path.Combine(steam,"steamapps","libraryfolders.vdf"));
        if(file.Exists&&file.Length<=4*1024*1024)libraries.UnionWith(LibraryPaths(File.ReadAllText(file.FullName)));
      }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    foreach(var name in new[]{"wallpaper64","wallpaper32"})foreach(var process in Process.GetProcessesByName(name))using(process){
      try{
        var engine=Path.GetDirectoryName(process.MainModule.FileName);
        if(!String.Equals(Path.GetFileName(engine),"wallpaper_engine",StringComparison.OrdinalIgnoreCase))continue;
        engines.Add(engine);
        var common=Directory.GetParent(engine);var steamapps=common==null?null:common.Parent;
        if(steamapps!=null&&steamapps.Parent!=null&&String.Equals(steamapps.Name,"steamapps",StringComparison.OrdinalIgnoreCase))libraries.Add(steamapps.Parent.FullName);
      }catch{}
    }
    foreach(var library in libraries){
      var engine=Path.Combine(library,"steamapps","common","wallpaper_engine");
      if(Directory.Exists(engine))engines.Add(engine);
    }
    return new Catalog(libraries,engines);
  }
}
