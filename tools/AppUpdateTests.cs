/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Web.Script.Serialization;

static class AppUpdateTests {
  static void Check(bool ok,string description){if(!ok)throw new Exception(description);}
  static void Reject(Action action,string description){
    try{action();}catch(InvalidDataException){return;}
    throw new Exception(description);
  }
  static void CheckDiscovery(string file,string tag,Version current,bool lite,long size,string digest,string legacyJson,string manifestFile){
    var page=AppUpdate.ReleasePage(tag);
    Func<string,AppUpdate.Release> noLegacy=_=>{throw new Exception("Unexpected REST request");};
    Func<string,string> noManifest=_=>{throw new Exception("Unexpected manifest request");};
    var baseline=new Version(0,0,0);
    Check(AppUpdate.ReadLatestRelease(page).Version==current,"Public latest redirect did not identify the release");
    Check(AppUpdate.ReadLatestRelease(new Uri(page).AbsolutePath).tag_name==tag,"Relative GitHub redirect was rejected");
    Check(AppUpdate.ReadLatestRelease(AppUpdate.Releases)==null,"Missing stable release was reported as an update");
    Reject(()=>AppUpdate.ReadLatestRelease("https://example.invalid/"+tag),"Foreign latest release redirect accepted");
    Reject(()=>AppUpdate.ReadLatestRelease(page.Replace("https:","http:")),"Unencrypted latest release redirect accepted");
    Reject(()=>AppUpdate.ReadLatestRelease(page.Replace(AppUpdate.Repository,"another/project")),"Different repository accepted");
    Reject(()=>AppUpdate.ReadLatestRelease(page+"-preview.1"),"Preview tag accepted on stable check");
    Check(AppUpdate.ResolveUpdate(AppUpdate.ReadLatestRelease(page),current,lite,noManifest,noLegacy).Installer==null,
      "Up-to-date check used release metadata or offered an installer");
    Check(AppUpdate.ResolveUpdate(AppUpdate.ReadLatestRelease(page),new Version(current.Major+1,0,0),lite,noManifest,noLegacy).Installer==null,
      "An older release attempted to fetch metadata or downgrade");

    var name=lite?AppUpdate.LiteInstallerName:AppUpdate.FullArchiveName;
    Func<string,string,string> manifest=(manifestTag,hash)=>new JavaScriptSerializer().Serialize(new {
      tag_name=manifestTag,assets=new[]{new { name,digest=hash,size }}
    });
    var update=AppUpdate.ResolveUpdate(AppUpdate.ReadLatestRelease(page),baseline,lite,
      actualTag=>{
        Check(actualTag==tag,"Manifest was requested for a different tag");
        return manifestFile==null?manifest(tag,digest):File.ReadAllText(manifestFile);
      },noLegacy);
    Check(update.Installer.name==name&&update.Installer.size==size&&update.Installer.digest==digest,
      "Verified metadata did not match the expected installer");
    AppUpdate.VerifyInstaller(file,update);
    Reject(()=>AppUpdate.ResolveUpdate(AppUpdate.ReadLatestRelease(page),baseline,lite,_=>manifest(tag+"0",digest),noLegacy),
      "Manifest for a different release was accepted");
    Reject(()=>AppUpdate.ResolveUpdate(AppUpdate.ReadLatestRelease(page),baseline,lite,_=>manifest(tag,"bad digest"),noLegacy),
      "Manifest without a usable digest was accepted");
    Reject(()=>AppUpdate.ResolveUpdate(AppUpdate.ReadLatestRelease(page),baseline,lite,_=>"{",noLegacy),
      "Malformed manifest was accepted");

    var fallback=AppUpdate.ResolveUpdate(AppUpdate.ReadLatestRelease(page),baseline,lite,_=>null,
      oldTag=>{
        Check(oldTag==tag,"Legacy metadata was requested for a different release");
        return AppUpdate.ParseRelease(legacyJson,baseline,lite);
      });
    Check(fallback.Installer.name==name,"Older release with GitHub metadata could not be updated");
    var limited=AppUpdate.ResolveUpdate(AppUpdate.ReadLatestRelease(page),baseline,lite,_=>null,_=>null);
    Check(limited.Version==current&&limited.Installer==null&&AppUpdate.ReleasePage(limited.tag_name)==page,
      "A legacy REST limit hid the known version or allowed an unverified download");
  }

  static int Main(string[] args){
    string file=args[0];
    var lite=Path.GetExtension(file).Equals(".exe",StringComparison.OrdinalIgnoreCase);
    var assetName=lite?AppUpdate.LiteInstallerName:AppUpdate.FullArchiveName;
    var otherName=lite?AppUpdate.FullArchiveName:AppUpdate.LiteInstallerName;
    var version=AppUpdate.ReadVersion(args[2]);
    Check(version!=null,"Expected build version is invalid");
    var scratch=Path.Combine(args[3],"edition-"+Guid.NewGuid().ToString("N"));
    string digest;
    using(var data=File.OpenRead(file))
    using(var sha=SHA256.Create())digest="sha256:"+BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant();
    var size=new FileInfo(file).Length;
    Func<string,bool,bool,string,string> releaseJson=(tag,draft,preview,hash)=>new JavaScriptSerializer().Serialize(new {
      tag_name=tag,draft,prerelease=preview,
      assets=new[]{new { name=assetName,state="uploaded",digest=hash,size }}
    });
    var baseline=new Version(0,0,0);
    var tagName="v"+version;
    var json=releaseJson(tagName,false,false,digest);
    CheckDiscovery(file,tagName,version,lite,size,digest,json,args.Length>1?args[1]:null);
    var release=AppUpdate.ParseRelease(json,baseline,lite);
    Check(release.Version==version&&release.Installer.name==assetName,"Matching edition not offered");
    Reject(()=>AppUpdate.ParseRelease(json,baseline,!lite),"Wrong edition offered instead of the missing one");
    Check(AppUpdate.ParseRelease(json,version).Installer==null,"Current version was offered");
    Check(AppUpdate.ParseRelease(json,new Version(version.Major+1,0,0)).Installer==null,"Older version was offered");
    Check(AppUpdate.ParseRelease(releaseJson(tagName+"-preview.1",false,true,digest),baseline)==null,"Preview was offered");
    Check(AppUpdate.ParseRelease(releaseJson(tagName,true,false,digest),baseline)==null,"Draft was offered");
    Reject(()=>AppUpdate.ParseRelease(releaseJson(tagName+" --flag",false,false,digest),baseline),"Invalid tag accepted");
    Reject(()=>AppUpdate.ParseRelease(releaseJson(tagName,false,false,null),baseline,lite),"Missing SHA-256 accepted");
    Check(AppUpdate.CompareBuilds("1.1.0+build.2","1.0.0+build.3")>0,"New version blocked by build time");
    Check(AppUpdate.CompareBuilds("1.0.0+build.3","1.1.0+build.2")<0,"Older version allowed by build time");
    Check(AppUpdate.CompareBuilds("1.0.0+build.3","1.0.0+build.2")>0,"New build of same version blocked");
    Check(AppUpdate.CompareBuilds("1.5.0","1.0.0+build.2")<0,"Unstamped old installer could downgrade");
    bool started=false;
    AppUpdate.PrepareInstaller(file,release,scratch,CancellationToken.None,entry=>{
      Check(lite?entry==file:AppUpdate.IsPreparedFullInstaller(scratch,entry,version),"Incorrect staged installer location");
      if(!lite)Check(File.Exists(Path.Combine(OpeningMedia.ValidatePackageAssets(entry),OpeningMedia.VideoName)),"Full ZIP lost loose assets");
      started=true;
    });
    Check(started,"Verified package was not accepted");
    started=false;
    release.Installer.name=otherName;
    Reject(()=>AppUpdate.PrepareInstaller(file,release,scratch,CancellationToken.None,_=>started=true),"Wrong package edition accepted");
    release.Installer.name=assetName;
    release.Installer.size++;
    Reject(()=>AppUpdate.VerifyInstaller(file,release,()=>started=true),"Incorrect size accepted");
    release.Installer.size--;
    release.Installer.digest="sha256:"+new string('0',64);
    Reject(()=>AppUpdate.VerifyInstaller(file,release,()=>started=true),"Incorrect SHA-256 accepted");
    release.Installer.digest=digest;
    release.Version=new Version(version.Major+1,0,0);
    Reject(()=>AppUpdate.PrepareInstaller(file,release,scratch,CancellationToken.None,_=>started=true),"Package version mismatch accepted");
    Check(!started,"An invalid package reached the installer");
    Console.WriteLine("PASS: REST-independent discovery, legacy rate-limit fallback, manifest, edition, size, SHA and version: "+assetName);
    return 0;
  }
}
