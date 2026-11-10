/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

internal sealed class OpeningMedia {
  internal const string Dossier="dossier", Video="video", Custom="custom", Host="opening-media.local";
  internal const string AssetHost="opening-assets.local", PortraitHost="opening-portrait.local", BuiltInMarker="built-in-assets.txt";
  internal const string PortraitName="codex-dragon-dossier-silver.png", VideoName="codex-dragon-opening.mp4";
  [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
  [return:MarshalAs(UnmanagedType.Bool)]
  static extern bool GetDiskFreeSpaceEx(string directory,out ulong available,out ulong total,out ulong free);
  internal sealed class InsufficientStorageException : IOException {
    internal InsufficientStorageException():base("Codex 开屏的存储盘空间不足，无法复制这个视频。"){}
  }
  internal readonly string Mode, FileName, CustomPortrait;
  internal readonly int SkipAfterSeconds;
  internal string Page {get{return Mode==Dossier?"dossier-preview.html":"opening.html";}}
  internal OpeningMedia(string mode,string file,int skipAfterSeconds=0,string portrait=null){
    Mode=Normalize(mode);FileName=ValidName(file)?file:null;SkipAfterSeconds=Math.Max(0,skipAfterSeconds);
    CustomPortrait=MediaStorage.ValidImageName(portrait)?portrait:null;
  }
  internal OpeningMedia AsDossier(){return new OpeningMedia(Dossier,null,0,CustomPortrait);}
  internal static int ParseSkipAfter(object value){
    int seconds;
    return Int32.TryParse(Convert.ToString(value,CultureInfo.InvariantCulture),NumberStyles.None,CultureInfo.InvariantCulture,out seconds)?seconds:0;
  }
  internal static string Normalize(string mode){return mode==Video||mode==Custom?mode:Dossier;}
  internal static bool ValidName(string file){return file!=null&&Regex.IsMatch(file,@"\A[0-9a-f]{64}\.(mp4|webm)\z");}
  internal static bool SupportsExtension(string ext){return String.Equals(ext,".mp4",StringComparison.OrdinalIgnoreCase)||String.Equals(ext,".webm",StringComparison.OrdinalIgnoreCase);}
  internal static string Demuxer(string ext){
    switch((ext??"").ToLowerInvariant()){
      case ".mkv":return "matroska";
      case ".mov":return "mov";
      case ".avi":return "avi";
      default:return null;
    }
  }
  internal static bool SupportsSource(string ext){return SupportsExtension(ext)||Demuxer(ext)!=null;}
  internal static bool MatchesSource(Stream stream,string ext){
    switch(Demuxer(ext)){
      case "matroska":return IsEbmlVideo(stream,"matroska");
      case "mov":return IsIsoVideo(stream,false);
      case "avi":
        stream.Position=0;var header=new byte[12];
        return stream.Read(header,0,12)==12&&System.Text.Encoding.ASCII.GetString(header,0,4)=="RIFF"&&
          System.Text.Encoding.ASCII.GetString(header,8,4)=="AVI "&&BitConverter.ToUInt32(header,4)>=4&&
          BitConverter.ToUInt32(header,4)<=stream.Length-8;
      default:return MatchesFormat(stream,ext);
    }
  }
  internal static bool MatchesFormat(Stream stream,string ext){
    return String.Equals(ext,".webm",StringComparison.OrdinalIgnoreCase)?IsEbmlVideo(stream,"webm"):String.Equals(ext,".mp4",StringComparison.OrdinalIgnoreCase)&&IsMp4(stream);
  }
  internal static string DirectoryFor(string state){return Path.Combine(state,MediaStorage.Videos);}
  internal static string PathFor(string state,string file){return ValidName(file)?Path.Combine(DirectoryFor(state),file):null;}
  internal static string BuiltInDirectory(string root){
    try{
      var marker=new FileInfo(Path.Combine(root,BuiltInMarker));
      if(marker.Exists&&marker.Length<=4096&&MediaStorage.Plain(marker.FullName)){
        var path=MediaStorage.Normalize(File.ReadAllText(marker.FullName).Trim());
        if(path!=null)return path;
      }
    }catch(IOException){}catch(UnauthorizedAccessException){}
    return Path.Combine(root,"assets");
  }
  internal static string BuiltInPortrait(string root){return Path.Combine(BuiltInDirectory(root),PortraitName);}
  internal static bool HasBuiltInVideo(string root){return File.Exists(Path.Combine(BuiltInDirectory(root),VideoName));}
  internal static string ValidatePackageAssets(string executable){
    var folder=Path.Combine(Path.GetDirectoryName(executable),"assets");
    var portrait=Path.Combine(folder,PortraitName);var video=Path.Combine(folder,VideoName);
    if(!File.Exists(portrait)||!File.Exists(video)||!MediaStorage.Plain(folder)||!MediaStorage.Plain(portrait)||!MediaStorage.Plain(video))
      throw new InvalidDataException("素材版缺少随包文件。请完整解压 ZIP，再打开里面的 CodexOpening.exe。");
    using(var picture=File.OpenRead(portrait)){
      var signature=new byte[]{137,80,78,71,13,10,26,10};
      foreach(byte value in signature)if(picture.ReadByte()!=value)throw new InvalidDataException("内置图片损坏，请重新下载素材版。");
    }
    using(var stream=File.OpenRead(video))if(!MatchesFormat(stream,".mp4"))throw new InvalidDataException("内置视频损坏，请重新下载素材版。");
    return folder;
  }
  internal OpeningMedia ForPackage(string root){return Mode==Video&&!HasBuiltInVideo(root)?AsDossier():this;}
  internal string PreviewArgument(){return Mode+(Mode==Custom&&FileName!=null?":"+FileName:"");}
  internal static OpeningMedia Read(string state,string preview=null,int previewSkipAfter=0,string previewPortrait=null){
    if(preview!=null){var parts=preview.Split(new[]{':'},2);return new OpeningMedia(parts[0],parts.Length==2?parts[1]:null,previewSkipAfter,previewPortrait);}
    try{
      var config=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(Path.Combine(state,"manager-settings.json")));
      object mode,file,skipAfter,portrait;config.TryGetValue("OpeningMode",out mode);config.TryGetValue("CustomOpening",out file);
      config.TryGetValue("VideoSkipAfterSeconds",out skipAfter);config.TryGetValue("CustomPortrait",out portrait);
      return new OpeningMedia(mode as string,file as string,ParseSkipAfter(skipAfter),portrait as string);
    }catch{return new OpeningMedia(Dossier,null);}
  }
  internal OpeningMedia Available(string state){return Mode!=Custom||Exists(state,FileName)?this:AsDossier();}
  internal static bool Exists(string state,string file){
    string path=PathFor(state,file);if(path==null)return false;
    try{
      if((File.GetAttributes(DirectoryFor(state))&FileAttributes.ReparsePoint)!=0||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
      using(var stream=File.OpenRead(path))return MatchesFormat(stream,Path.GetExtension(file));
    }catch{return false;}
  }
  static ulong BigEndian(byte[] buffer,int offset,int count){ulong value=0;for(int i=0;i<count;i++)value=(value<<8)|buffer[offset+i];return value;}
  internal static bool IsMp4(Stream stream){return IsIsoVideo(stream,true);}
  static bool IsIsoVideo(Stream stream,bool requireType){
    long length=stream.Length;if(length<32)return false;
    bool type=false,movie=false,data=false;var header=new byte[8];
    stream.Position=0;
    for(int boxes=0;boxes<4096&&stream.Position<length;boxes++){
      long start=stream.Position;if(stream.Read(header,0,8)!=8)return false;
      ulong size=BigEndian(header,0,4);string name=System.Text.Encoding.ASCII.GetString(header,4,4);int prefix=8;
      if(size==1){if(stream.Read(header,0,8)!=8)return false;size=BigEndian(header,0,8);prefix=16;}
      if(size==0)size=(ulong)(length-start);
      if(size<(ulong)prefix||size>(ulong)(length-start))return false;
      if(name=="ftyp"&&size>=(ulong)(prefix+8))type=true;
      if(name=="moov"&&size>(ulong)prefix)movie=true;
      if(name=="mdat"&&size>(ulong)prefix)data=true;
      stream.Position=start+(long)size;
    }
    return stream.Position==length&&(!requireType||type)&&movie&&data;
  }
  static bool EbmlValue(Stream stream,long end,int maxWidth,bool isSize,out ulong value,out bool unknown){
    value=0;unknown=false;
    if(stream.Position>=end)return false;
    int first=stream.ReadByte();if(first<=0)return false;
    int width=1,marker=0x80;
    while((first&marker)==0){width++;marker>>=1;}
    if(width>maxWidth||width-1>end-stream.Position)return false;
    value=(ulong)(isSize?first&(marker-1):first);
    for(int i=1;i<width;i++){int b=stream.ReadByte();if(b<0)return false;value=(value<<8)|(uint)b;}
    unknown=isSize&&value==(1UL<<(7*width))-1;
    return true;
  }
  static bool EbmlElement(Stream stream,long end,out ulong id,out long next,out bool unknown){
    next=0;unknown=false;ulong size;bool ignored;
    if(!EbmlValue(stream,end,4,false,out id,out ignored)||!EbmlValue(stream,end,8,true,out size,out unknown))return false;
    if(!unknown&&size>(ulong)(end-stream.Position))return false;
    next=unknown?end:stream.Position+(long)size;
    return true;
  }
  static bool IsEbmlVideo(Stream stream,string docType){
    stream.Position=0;
    long length=stream.Length,headerEnd,next;ulong id;bool unknown,matched=false;
    if(!EbmlElement(stream,length,out id,out headerEnd,out unknown)||unknown||id!=0x1A45DFA3)return false;
    for(int n=0;stream.Position<headerEnd&&n<256;n++){
      if(!EbmlElement(stream,headerEnd,out id,out next,out unknown)||unknown)return false;
      if(id==0x4282&&next-stream.Position==docType.Length){
        matched=true;foreach(char c in docType)if(stream.ReadByte()!=c)matched=false;
      }
      stream.Position=next;
    }
    if(!matched||stream.Position!=headerEnd)return false;
    long segmentEnd;
    if(!EbmlElement(stream,length,out id,out segmentEnd,out unknown)||id!=0x18538067)return false;
    bool tracks=false,cluster=false;
    // Only inspect the prefix and declared bounds; the player validates the encoded frames.
    for(int n=0;stream.Position<segmentEnd&&n<4096;n++){
      if(!EbmlElement(stream,segmentEnd,out id,out next,out unknown))return false;
      if(id==0x1654AE6B&&!unknown&&next>stream.Position)tracks=true;
      if(id==0x1F43B675&&next>stream.Position)cluster=true;
      if(tracks&&cluster)return true;
      if(unknown)return false;
      stream.Position=next;
    }
    return false;
  }
  static string Hash(Stream stream,CancellationToken token){
    using(var sha=SHA256.Create()){
      byte[] digest;
      if(!token.CanBeCanceled)digest=sha.ComputeHash(stream);
      else{
        var buffer=new byte[1024*1024];int read;
        while((read=stream.Read(buffer,0,buffer.Length))>0){token.ThrowIfCancellationRequested();sha.TransformBlock(buffer,0,read,buffer,0);}
        sha.TransformFinalBlock(buffer,0,0);digest=sha.Hash;
      }
      return BitConverter.ToString(digest).Replace("-","").ToLowerInvariant();
    }
  }
  internal static string Import(string source,string state){return Store(source,state,false,CancellationToken.None);}
  internal static string AdoptConversion(string source,string state,CancellationToken token){return Store(source,state,true,token);}
  internal static string EnsureDirectory(string state){
    string dir=Path.GetFullPath(DirectoryFor(state));Directory.CreateDirectory(dir);
    if(!MediaStorage.Plain(state)||!MediaStorage.Plain(dir))throw new IOException("视频存储目录不可用。");
    return dir;
  }
  static string Store(string source,string state,bool adopt,CancellationToken token){
    string ext=Path.GetExtension(source);
    if(!SupportsExtension(ext))throw new ArgumentException("请选择 MP4 或 WebM 视频。");
    ext=ext.ToLowerInvariant();
    string dir=EnsureDirectory(state);
    if(adopt&&(!String.Equals(Path.GetDirectoryName(Path.GetFullPath(source)),dir,StringComparison.OrdinalIgnoreCase)||
      !Regex.IsMatch(Path.GetFileName(source),@"\Aconversion-[a-f0-9]{32}\.(mp4|webm)\z")||(File.GetAttributes(source)&FileAttributes.ReparsePoint)!=0))
      throw new IOException("转换文件路径无效。");
    string temp=adopt?source:Path.Combine(dir,Guid.NewGuid().ToString("N")+".tmp");
    try{
      string name,destination;bool replace;
      using(var input=File.OpenRead(source)){
        if(!MatchesFormat(input,ext))throw new ArgumentException("视频内容与格式不符，或文件不完整。请选择有效的 MP4 或 WebM。");
        input.Position=0;
        name=Hash(input,token)+ext;destination=PathFor(state,name);replace=File.Exists(destination);
        if(replace){
          if((File.GetAttributes(destination)&FileAttributes.ReparsePoint)!=0)throw new IOException("视频存储目标不可用。");
          using(var existing=File.OpenRead(destination))if(existing.Length==input.Length&&Hash(existing,token)+ext==name){token.ThrowIfCancellationRequested();return name;}
        }
        if(!adopt){
          ulong available,total,free;
          if(GetDiskFreeSpaceEx(dir,out available,out total,out free)&&(ulong)input.Length>available)throw new InsufficientStorageException();
          input.Position=0;
          using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))input.CopyTo(output);
        }
      }
      token.ThrowIfCancellationRequested();
      if(replace)File.Replace(temp,destination,null);else File.Move(temp,destination);
      return name;
    }catch(IOException ex){
      if((ex.HResult&0xffff)==0x70||(ex.HResult&0xffff)==0x27)throw new InsufficientStorageException();
      throw;
    }finally{if(File.Exists(temp))File.Delete(temp);}
  }
}
