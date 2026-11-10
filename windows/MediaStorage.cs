/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

internal sealed class MediaStorage {
  internal const string Images="wallpapers", Videos="opening-videos";
  internal const string DefaultFolder="CodexOpening-Media", Packages="CodexOpening-Packages";
  static readonly string[] Folders={Images,Videos};
  internal readonly string Current;
  internal readonly string[] Roots;

  sealed class Settings {
    public string MediaDirectory {get;set;}
    public string[] PreviousMediaDirectories {get;set;}
  }
  internal MediaStorage(string state,string directory,string[] previous){
    Current=Normalize(directory)??state;
    Roots=new[]{Current}.Concat(previous??new string[0]).Select(Normalize).Where(x=>x!=null).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
  }
  internal static MediaStorage Read(string state){
    try{
      var settings=new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(Path.Combine(state,"manager-settings.json")));
      if(settings!=null)return new MediaStorage(state,settings.MediaDirectory,settings.PreviousMediaDirectories);
    }catch{}
    return new MediaStorage(state,null,null);
  }
  internal static string DefaultFor(string executable){return Path.Combine(Path.GetDirectoryName(executable),DefaultFolder);}
  internal static string Normalize(string directory){
    if(String.IsNullOrWhiteSpace(directory)||directory.StartsWith(@"\\?\",StringComparison.Ordinal)||
       directory.StartsWith(@"\\.\",StringComparison.Ordinal)||!Path.IsPathRooted(directory))return null;
    try{
      var full=Path.GetFullPath(directory);var root=Path.GetPathRoot(full);
      if(root==null||root.Length<3||Path.GetPathRoot(directory).Length<3)return null;
      return full.Length==root.Length?root:full.TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar);
    }catch(ArgumentException){return null;}catch(NotSupportedException){return null;}catch(IOException){return null;}
  }
  internal static bool ValidImageName(string name){return ValidName(Images,name);}
  static bool ValidName(string folder,string name){
    return name!=null&&Regex.IsMatch(name,folder==Images?@"\A[0-9a-f]{64}\.png\z":@"\A[0-9a-f]{64}\.(mp4|webm)\z");
  }
  internal static bool Plain(string path){return (File.GetAttributes(path)&FileAttributes.ReparsePoint)==0;}
  internal static string Writable(string directory){
    var root=Normalize(directory);
    if(root==null)throw new ArgumentException("请选择有效的完整文件夹路径。");
    Directory.CreateDirectory(root);
    if(!Plain(root))throw new IOException("请选择实际文件夹，不能使用目录链接。");
    using(var probe=new FileStream(Path.Combine(root,".codex-opening-"+Guid.NewGuid().ToString("N")+".tmp"),
        FileMode.CreateNew,FileAccess.Write,FileShare.None,1,FileOptions.DeleteOnClose))probe.WriteByte(0);
    return root;
  }
  internal string FindRoot(string folder,string name){return FindExistingRoot(folder,name)??Current;}
  internal string FindExistingRoot(string folder,string name){
    if(ValidName(folder,name))foreach(var root in Roots){
      try{
        var dir=Path.Combine(root,folder);var file=Path.Combine(dir,name);
        if(File.Exists(file)&&Plain(root)&&Plain(dir)&&Plain(file))return root;
      }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    return null;
  }
  static IEnumerable<string> Files(string root,string folder){
    var dir=Path.Combine(root,folder);
    if(!Directory.Exists(dir))yield break;
    if(!Plain(root)||!Plain(dir))throw new IOException("素材目录包含目录链接，未迁移文件。");
    foreach(var file in Directory.EnumerateFiles(dir)){
      if(ValidName(folder,Path.GetFileName(file))&&Plain(file))yield return file;
    }
  }
  internal bool HasFiles(){
    try{return Roots.Any(root=>Folders.Any(folder=>Files(root,folder).Any()));}
    catch(IOException){return true;}catch(UnauthorizedAccessException){return true;}
  }
  static string CopyAndHash(string source,Stream output,CancellationToken token){
    using(var hash=SHA256.Create())using(var input=File.OpenRead(source)){
      var buffer=new byte[1024*1024];int count;
      while((count=input.Read(buffer,0,buffer.Length))>0){
        token.ThrowIfCancellationRequested();hash.TransformBlock(buffer,0,count,buffer,0);
        if(output!=null)output.Write(buffer,0,count);
      }
      hash.TransformFinalBlock(buffer,0,0);
      return BitConverter.ToString(hash.Hash).Replace("-","").ToLowerInvariant();
    }
  }
  static void TryDelete(string path){try{File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}}
  sealed class CopiedFile {
    internal string Source,Destination;
    internal long Size;
    internal DateTime Modified;
  }
  internal sealed class MoveResult {
    internal int Moved, Kept;
  }
  internal MoveResult Change(string directory,bool move,CancellationToken token,Action<string,string[]> save){
    var target=Writable(directory);
    var previous=Roots.Where(x=>!String.Equals(x,target,StringComparison.OrdinalIgnoreCase)).ToArray();
    var copied=new List<CopiedFile>();var result=new MoveResult();
    try{
      if(move)foreach(var root in previous)foreach(var folder in Folders)foreach(var source in Files(root,folder)){
        token.ThrowIfCancellationRequested();
        var name=Path.GetFileName(source);var digest=name.Substring(0,64);
        var targetFolder=Path.Combine(target,folder);Directory.CreateDirectory(targetFolder);
        if(!Plain(targetFolder))throw new IOException("新素材目录包含目录链接。");
        var destination=Path.Combine(targetFolder,name);
        if(File.Exists(destination)){
          if(!Plain(destination)||CopyAndHash(destination,null,token)!=digest)throw new IOException("新目录中有同名但内容不同的素材。");
          // An existing destination may be the same physical file through another drive mapping.
          result.Kept++;continue;
        }
        var before=new FileInfo(source);
        var item=new CopiedFile{Source=source,Destination=destination,Size=before.Length,Modified=before.LastWriteTimeUtc};
        var temp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
          using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            if(CopyAndHash(source,output,token)!=digest)throw new IOException("原素材内容已变化，未迁移文件。");
          if(CopyAndHash(temp,null,token)!=digest)throw new IOException("新素材校验失败，未迁移文件。");
          File.Move(temp,destination);copied.Add(item);
        }finally{TryDelete(temp);}
      }
      token.ThrowIfCancellationRequested();
      save(target,previous);
    }catch{
      foreach(var item in copied)TryDelete(item.Destination);
      throw;
    }
    foreach(var item in copied){
      try{
        var original=new FileInfo(item.Source);
        if(token.IsCancellationRequested||!original.Exists||original.Length!=item.Size||original.LastWriteTimeUtc!=item.Modified||
           !Plain(Path.GetDirectoryName(item.Source))||!Plain(item.Source)||!File.Exists(item.Destination)||!Plain(item.Destination)){result.Kept++;continue;}
        File.Delete(item.Source);result.Moved++;
      }catch(IOException){result.Kept++;}catch(UnauthorizedAccessException){result.Kept++;}
    }
    return result;
  }
}
