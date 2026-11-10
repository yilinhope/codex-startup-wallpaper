/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

static class AppUpdateTests {
  static void Check(bool ok,string description){if(!ok)throw new Exception(description);}
  static void Reject(Action action,string description){
    try{action();}catch(InvalidDataException){return;}
    throw new Exception(description);
  }
  static int Main(string[] args){
    string file=args[0];
    var info=FileVersionInfo.GetVersionInfo(file);
    bool lite=AppUpdate.IsLite(info);
    var assetName=lite?AppUpdate.LiteInstallerName:AppUpdate.InstallerName;
    var otherName=lite?AppUpdate.InstallerName:AppUpdate.LiteInstallerName;
    var product=info.ProductVersion;
    var version=AppUpdate.ReadVersion(product.Split('+')[0]);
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
    AppUpdate.VerifyInstaller(file,release,()=>started=true);
    Check(started,"Verified package was not accepted");
    started=false;
    release.Installer.name=otherName;
    Reject(()=>AppUpdate.VerifyInstaller(file,release,()=>started=true),"Wrong package edition accepted");
    release.Installer.name=assetName;
    release.Installer.size++;
    Reject(()=>AppUpdate.VerifyInstaller(file,release,()=>started=true),"Incorrect size accepted");
    release.Installer.size--;
    release.Installer.digest="sha256:"+new string('0',64);
    Reject(()=>AppUpdate.VerifyInstaller(file,release,()=>started=true),"Incorrect SHA-256 accepted");
    release.Installer.digest=digest;
    release.Version=new Version(version.Major+1,0,0);
    Reject(()=>AppUpdate.VerifyInstaller(file,release,()=>started=true),"Package version mismatch accepted");
    Check(!started,"An invalid package reached the installer");
    Console.WriteLine("PASS: matching edition, stable release selection, downgrade protection, size, hash and version: "+assetName);
    return 0;
  }
}
