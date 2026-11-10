/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

sealed class AppUpdate {
  internal const string Repository="z-linn/codex-opening";
  internal const string Home="https://github.com/"+Repository;
  internal const string Releases=Home+"/releases";
  internal const string InstallerName="CodexOpening.exe";
  internal const string LiteInstallerName="CodexOpening-Lite.exe";
  const string LatestApi="https://api.github.com/repos/"+Repository+"/releases/latest";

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
  internal static Release ParseRelease(string json,Version current,bool lite=false){
    var release=new JavaScriptSerializer().Deserialize<Release>(json);
    if(release==null||release.draft!=false||release.prerelease!=false)return null;
    var tag=release.tag_name??"";
    release.Version=ReadVersion(tag.StartsWith("v",StringComparison.Ordinal)?tag.Substring(1):tag);
    if(release.Version==null)throw new InvalidDataException("GitHub 正式版的版本号无法识别，请查看发布页。");
    if(release.Version<=current)return release;
    string assetName=lite?LiteInstallerName:InstallerName;
    var files=(release.assets??new Asset[0]).Where(a=>a!=null&&a.name==assetName&&a.state=="uploaded").ToArray();
    if(files.Length!=1||files[0].size<=0||!Regex.IsMatch(files[0].digest??"",@"\Asha256:[a-fA-F0-9]{64}\z"))
      throw new InvalidDataException("新版缺少本版本的安装文件或 SHA-256 校验信息，请查看 GitHub 发布页。");
    release.Installer=files[0];return release;
  }

  static T Fetch<T>(string address,bool asset,TimeSpan timeout,CancellationToken token,Func<HttpWebResponse,T> read){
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
          if(!asset)request.Accept="application/vnd.github+json";
          using(deadline.Token.Register(request.Abort))
          using(var response=(HttpWebResponse)request.GetResponse()){
            if(response.StatusCode==HttpStatusCode.OK){
              var result=read(response);
              deadline.Token.ThrowIfCancellationRequested();
              return result;
            }
            Uri next;
            int status=(int)response.StatusCode;
            if(!asset||status<300||status>=400||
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
          if(!asset&&response!=null&&response.StatusCode==HttpStatusCode.NotFound)return default(T);
          if(!asset&&response!=null&&response.Headers["X-RateLimit-Remaining"]=="0")
            throw new InvalidOperationException("GitHub 暂时限制了检查次数，请稍后重试或打开发布页。",ex);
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

  internal static Release Check(Version current,CancellationToken token,bool lite=false){
    return Fetch(LatestApi,false,TimeSpan.FromSeconds(20),token,response=>{
      using(var reader=new StreamReader(response.GetResponseStream()))
        return ParseRelease(reader.ReadToEnd(),current,lite);
    });
  }

  internal static string InstallerPath(string state){return Path.Combine(state,"updates",InstallerName);}
  internal static void DiscardInstaller(string state){
    try{File.Delete(InstallerPath(state));}catch(IOException){}catch(UnauthorizedAccessException){}
  }
  internal static void Download(Release release,string state,CancellationToken token){
    var file=InstallerPath(state);
    Directory.CreateDirectory(Path.GetDirectoryName(file));
    File.Delete(file);
    bool complete=false;
    try{
      string url=Releases+"/download/"+Uri.EscapeDataString(release.tag_name)+"/"+release.Installer.name;
      Fetch(url,true,TimeSpan.FromMinutes(4),token,response=>{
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
      var info=FileVersionInfo.GetVersionInfo(file);
      if(info.ProductName!="Codex Opening"||BuildId(info.ProductVersion)<=0||ReadVersion(info.ProductVersion.Split('+')[0])!=release.Version)
        throw new InvalidDataException("更新文件与发布版本不匹配，请查看 GitHub 发布页。");
      if(IsLite(info)!=(release.Installer.name==LiteInstallerName))
        throw new InvalidDataException("更新文件与当前版本类型不匹配，请查看 GitHub 发布页。");
      if(ready!=null)ready();
    }
  }
}
