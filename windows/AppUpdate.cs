/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

sealed class AppUpdate {
  internal const string Repository="yilinhope/codex-startup-wallpaper";
  internal const string Home="https://github.com/"+Repository;
  internal const string Releases=Home+"/releases";
  internal const string InstallerName="CodexOpening.exe";
  internal const string LiteInstallerName="CodexOpening-Lite.exe";
  internal const string FullArchiveName="CodexOpening-Full.zip";
  internal const string ManifestName="CodexOpening-update.json";
  const string LatestPage=Releases+"/latest";
  const string TagApi="https://api.github.com/repos/"+Repository+"/releases/tags/";
  enum RequestKind { Latest, Api, Manifest, Installer }

  static AppUpdate(){
    // The standalone Framework compiler defaults to legacy TLS.
    ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
  }

  internal static bool IsLite(FileVersionInfo file){return file.FileDescription=="Codex Opening Lite";}

  internal static Version ReadVersion(string value){
    Version version;
    return value!=null&&Regex.IsMatch(value,@"\A(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\z")&&
      Version.TryParse(value,out version)?version:null;
  }
  internal static long BuildId(string productVersion){
    int suffix=(productVersion??"").LastIndexOf("+build.",StringComparison.Ordinal);
    long id;return suffix>=0&&Int64.TryParse(productVersion.Substring(suffix+7),NumberStyles.None,CultureInfo.InvariantCulture,out id)?id:0;
  }
  internal static int CompareBuilds(string incoming,string installed){
    long next=BuildId(incoming),previous=BuildId(installed);
    if(next>0&&previous>0){
      var a=ReadVersion(incoming.Split('+')[0]);var b=ReadVersion(installed.Split('+')[0]);
      if(a!=null&&b!=null&&a!=b)return a.CompareTo(b);
    }
    return next.CompareTo(previous);
  }

  internal sealed class Asset {
    public string name {get;set;}
    public string state {get;set;}
    public string digest {get;set;}
    public long size {get;set;}
  }
  internal sealed class Release {
    public string tag_name {get;set;}
    public bool? draft {get;set;}
    public bool? prerelease {get;set;}
    public Asset[] assets {get;set;}
    internal Version Version {get;set;}
    internal Asset Installer {get;set;}
  }
  sealed class Manifest {
    public string tag_name {get;set;}
    public Asset[] assets {get;set;}
  }
  static Version TagVersion(string tag){
    var version=ReadVersion(tag!=null&&tag.StartsWith("v",StringComparison.Ordinal)?tag.Substring(1):tag);
    if(version==null)throw new InvalidDataException("GitHub 正式版的版本号无法识别，请查看发布页。");
    return version;
  }
  internal static string ReleasePage(string tag){return Releases+"/tag/"+Uri.EscapeDataString(tag);}
  static string AssetUrl(string tag,string name){return Releases+"/download/"+Uri.EscapeDataString(tag)+"/"+name;}

  internal static Release ReadLatestRelease(string location){
    Uri page;
    const string path="/"+Repository+"/releases";
    const string prefix=path+"/tag/";
    if(!Uri.TryCreate(new Uri(LatestPage),location,out page)||page.Scheme!=Uri.UriSchemeHttps||
        page.Host!="github.com"||!page.IsDefaultPort||page.UserInfo.Length!=0||page.Query.Length!=0||page.Fragment.Length!=0)
      throw new InvalidDataException("GitHub 正式版地址无法识别，请查看发布页。");
    if(page.AbsolutePath==path||page.AbsolutePath==path+"/")return null;
    if(!page.AbsolutePath.StartsWith(prefix,StringComparison.Ordinal))
      throw new InvalidDataException("GitHub 正式版地址无法识别，请查看发布页。");
    var tag=page.AbsolutePath.Substring(prefix.Length);
    return new Release{tag_name=tag,Version=TagVersion(tag)};
  }

  static Asset SelectInstaller(Asset[] assets,bool lite,bool api){
    string assetName=lite?LiteInstallerName:FullArchiveName;
    var files=(assets??new Asset[0]).Where(a=>a!=null&&a.name==assetName&&(!api||a.state=="uploaded")).ToArray();
    if(files.Length!=1||files[0].size<=0||!Regex.IsMatch(files[0].digest??"",@"\Asha256:[a-fA-F0-9]{64}\z"))
      throw new InvalidDataException("新版缺少本版本的安装文件或 SHA-256 校验信息，请查看 GitHub 发布页。");
    return files[0];
  }
  internal static Release ParseRelease(string json,Version current,bool lite=false){
    var release=new JavaScriptSerializer().Deserialize<Release>(json);
    if(release==null||release.draft!=false||release.prerelease!=false)return null;
    release.Version=TagVersion(release.tag_name);
    if(release.Version>current)release.Installer=SelectInstaller(release.assets,lite,true);
    return release;
  }

  internal static Release ResolveUpdate(Release latest,Version current,bool lite,
      Func<string,string> readManifest,Func<string,Release> readLegacyRelease){
    if(latest==null||latest.Version<=current)return latest;
    var json=readManifest(latest.tag_name);
    if(json==null){
      var legacy=readLegacyRelease(latest.tag_name);
      return legacy!=null&&legacy.tag_name==latest.tag_name?legacy:latest;
    }
    Manifest manifest;
    try{manifest=new JavaScriptSerializer().Deserialize<Manifest>(json);}
    catch(ArgumentException ex){throw new InvalidDataException("新版的校验文件格式有误，请查看发布页。",ex);}
    catch(InvalidOperationException ex){throw new InvalidDataException("新版的校验文件格式有误，请查看发布页。",ex);}
    if(manifest==null||manifest.tag_name!=latest.tag_name)
      throw new InvalidDataException("新版的校验文件与发布版本不匹配，请查看发布页。");
    latest.Installer=SelectInstaller(manifest.assets,lite,false);
    return latest;
  }

  static bool IsRedirect(int status){return status==301||status==302||status==303||status==307||status==308;}
  static T Fetch<T>(string address,RequestKind kind,TimeSpan timeout,CancellationToken token,Func<HttpWebResponse,T> read){
    using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(token)){
      deadline.CancelAfter(timeout);
      var target=new Uri(address);
      try{
        for(int redirects=0;redirects<=3;redirects++){
          deadline.Token.ThrowIfCancellationRequested();
          var request=(HttpWebRequest)WebRequest.Create(target);
          request.AllowAutoRedirect=false;
          if(request.Proxy!=null&&request.Proxy.IsBypassed(target))request.Proxy=null;
          request.UserAgent="Codex-Opening";
          if(kind==RequestKind.Api)request.Accept="application/vnd.github+json";
          using(deadline.Token.Register(request.Abort))
          using(var response=(HttpWebResponse)request.GetResponse()){
            int status=(int)response.StatusCode;
            if(status==200||(kind==RequestKind.Latest&&IsRedirect(status))){
              var result=read(response);
              deadline.Token.ThrowIfCancellationRequested();
              return result;
            }
            Uri next;
            if((kind!=RequestKind.Installer&&kind!=RequestKind.Manifest)||!IsRedirect(status)||
                !Uri.TryCreate(target,response.Headers[HttpResponseHeader.Location],out next)||
                next.Scheme!=Uri.UriSchemeHttps||!next.IsDefaultPort||next.UserInfo.Length!=0||
                (next.Host!="release-assets.githubusercontent.com"&&next.Host!="objects.githubusercontent.com"))
              break;
            target=next;
          }
        }
      }catch(WebException ex){
        token.ThrowIfCancellationRequested();
        if(deadline.IsCancellationRequested||ex.Status==WebExceptionStatus.Timeout)
          throw new TimeoutException("连接 GitHub 超时，请稍后重试。",ex);
        using(var response=ex.Response as HttpWebResponse){
          if(response!=null){
            int status=(int)response.StatusCode;
            if(kind!=RequestKind.Installer&&status==404)return default(T);
            // For older releases without a manifest, keep the known version and offer its release page.
            if(kind==RequestKind.Api&&(status==403||status==429))return default(T);
          }
        }
        throw;
      }catch(IOException ex){
        token.ThrowIfCancellationRequested();
        if(deadline.IsCancellationRequested)throw new TimeoutException("连接 GitHub 超时，请稍后重试。",ex);
        throw;
      }catch(OperationCanceledException){
        token.ThrowIfCancellationRequested();
        throw new TimeoutException("连接 GitHub 超时，请稍后重试。");
      }
    }
    throw new InvalidOperationException("GitHub 下载地址异常，请打开发布页。");
  }

  static string ReadMetadata(HttpWebResponse response){
    using(var reader=new StreamReader(response.GetResponseStream())){
      var text=new char[65537];
      int count=reader.ReadBlock(text,0,text.Length);
      if(count==text.Length)throw new InvalidDataException("GitHub 更新信息过大，请查看发布页。");
      return new string(text,0,count);
    }
  }

  internal static Release Check(Version current,CancellationToken token,bool lite=false){
    var timeout=TimeSpan.FromSeconds(20);
    var latest=Fetch(LatestPage,RequestKind.Latest,timeout,token,response=>
      ReadLatestRelease(response.Headers[HttpResponseHeader.Location]));
    return ResolveUpdate(latest,current,lite,
      tag=>Fetch(AssetUrl(tag,ManifestName),RequestKind.Manifest,timeout,token,ReadMetadata),
      tag=>Fetch(TagApi+Uri.EscapeDataString(tag),RequestKind.Api,timeout,token,
        response=>ParseRelease(ReadMetadata(response),current,lite)));
  }

  internal static string InstallerPath(string state){return Path.Combine(state,"updates",InstallerName);}
  internal static bool IsArchive(Release release){return release.Installer.name==FullArchiveName;}
  internal static string InstallerPath(string state,Release release){
    return IsArchive(release)?Path.Combine(state,"updates",FullArchiveName):InstallerPath(state);
  }
  internal static void DiscardInstaller(string state){
    foreach(var path in new[]{InstallerPath(state),Path.Combine(state,"updates",FullArchiveName)})
      try{File.Delete(path);}catch(IOException){}catch(UnauthorizedAccessException){}
  }
  internal static void Download(Release release,string state,CancellationToken token){
    var file=InstallerPath(state,release);
    Directory.CreateDirectory(Path.GetDirectoryName(file));
    File.Delete(file);
    bool complete=false;
    try{
      string url=AssetUrl(release.tag_name,release.Installer.name);
      Fetch(url,RequestKind.Installer,TimeSpan.FromMinutes(4),token,response=>{
        if(response.ContentLength>=0&&response.ContentLength!=release.Installer.size)
          throw new InvalidDataException("更新文件大小不符，请重新下载。");
        using(var source=response.GetResponseStream())
        using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
          var buffer=new byte[65536];
          int count;
          while((count=source.Read(buffer,0,buffer.Length))>0){
            token.ThrowIfCancellationRequested();
            if(output.Length+count>release.Installer.size)
              throw new InvalidDataException("更新文件大小不符，请重新下载。");
            output.Write(buffer,0,count);
          }
        }
        return true;
      });
      VerifyInstaller(file,release);
      token.ThrowIfCancellationRequested();
      complete=true;
    }finally{if(!complete)DiscardInstaller(state);}
  }
  internal static void VerifyInstaller(string file,Release release,Action ready=null){
    using(var input=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.Read)){
      if(input.Length!=release.Installer.size)throw new InvalidDataException("更新文件大小不符，请重新下载。");
      using(var sha=SHA256.Create()){
        string actual=BitConverter.ToString(sha.ComputeHash(input)).Replace("-","");
        if(!String.Equals("sha256:"+actual,release.Installer.digest,StringComparison.OrdinalIgnoreCase))
          throw new InvalidDataException("更新文件的 SHA-256 校验未通过，请重新下载。");
      }
      if(!IsArchive(release))VerifyExecutable(file,release.Version,release.Installer.name==LiteInstallerName);
      if(ready!=null)ready();
    }
  }
  static void VerifyExecutable(string file,Version version,bool lite){
    var info=FileVersionInfo.GetVersionInfo(file);
    if(info.ProductName!="Codex Opening"||BuildId(info.ProductVersion)<=0||ReadVersion(info.ProductVersion.Split('+')[0])!=version)
      throw new InvalidDataException("更新文件与发布版本不匹配，请查看 GitHub 发布页。");
    if(IsLite(info)!=lite)throw new InvalidDataException("更新文件与当前版本类型不匹配，请查看 GitHub 发布页。");
  }

  internal static bool IsPreparedFullInstaller(string mediaRoot,string executable,Version version){
    var folder=Path.GetDirectoryName(executable);
    var parent=Path.Combine(mediaRoot,MediaStorage.Packages);
    try{
      return String.Equals(Path.GetDirectoryName(folder),parent,StringComparison.OrdinalIgnoreCase)&&
        String.Equals(Path.GetFileName(executable),InstallerName,StringComparison.OrdinalIgnoreCase)&&
        Regex.IsMatch(Path.GetFileName(folder),@"\Av"+Regex.Escape(version.ToString())+@"-[0-9a-f]{32}\z")&&
        MediaStorage.Plain(mediaRoot)&&MediaStorage.Plain(parent)&&MediaStorage.Plain(folder)&&MediaStorage.Plain(executable);
    }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
  }

  internal static void PrepareInstaller(string file,Release release,string mediaDirectory,CancellationToken token,Action<string> ready){
    VerifyInstaller(file,release,()=>{
      token.ThrowIfCancellationRequested();
      if(!IsArchive(release)){ready(file);return;}
      var parent=Path.Combine(MediaStorage.Writable(mediaDirectory),MediaStorage.Packages);
      Directory.CreateDirectory(parent);
      if(!MediaStorage.Plain(parent))throw new IOException("素材版更新目录包含目录链接。");
      var destination=Path.Combine(parent,"v"+release.Version+"-"+Guid.NewGuid().ToString("N"));
      var files=new System.Collections.Generic.HashSet<string>(new[]{InstallerName,"assets/"+OpeningMedia.PortraitName,
        "assets/"+OpeningMedia.VideoName},StringComparer.Ordinal);
      Directory.CreateDirectory(destination);
      bool complete=false;
      try{
        using(var archive=ZipFile.OpenRead(file)){
          foreach(var entry in archive.Entries){
            token.ThrowIfCancellationRequested();
            string name=entry.FullName.Replace('\\','/');
            if(!files.Remove(name)||entry.Length<=0)throw new InvalidDataException("素材版更新压缩包的文件清单无效。");
            var output=Path.Combine(destination,name.Replace('/',Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            using(var input=entry.Open())using(var target=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None))input.CopyTo(target);
          }
        }
        if(files.Count!=0)throw new InvalidDataException("素材版更新压缩包缺少文件。");
        var executable=Path.Combine(destination,InstallerName);
        VerifyExecutable(executable,release.Version,false);
        OpeningMedia.ValidatePackageAssets(executable);
        token.ThrowIfCancellationRequested();
        ready(executable);
        complete=true;
      }finally{
        if(!complete)try{Directory.Delete(destination,true);}catch(IOException){}catch(UnauthorizedAccessException){}
      }
    });
  }
}
