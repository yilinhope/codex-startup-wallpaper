/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

class WallpaperEngineVideoTests {
  static readonly JavaScriptSerializer Json=new JavaScriptSerializer();
  static void Need(bool value,string message){if(!value)throw new Exception(message);}
  static string Video(string dir,string name){
    Directory.CreateDirectory(dir);string path=Path.Combine(dir,name);
    File.WriteAllBytes(path,new byte[]{0,0,0,16,102,116,121,112,105,115,111,109,0,0,0,0,0,0,0,9,109,111,111,118,1,0,0,0,9,109,100,97,116,1});
    return path;
  }
  static string Project(string dir,string title,string type,string file){
    Directory.CreateDirectory(dir);File.WriteAllText(Path.Combine(dir,"project.json"),Json.Serialize(new{title,type,file}));return dir;
  }
  static int Main(string[] args){
    foreach(var input in new[]{"12345"," 00012345 ","https://steamcommunity.com/sharedfiles/filedetails/?id=12345&l=schinese","steam://url/CommunityFilePage/12345"})
      Need(WallpaperEngineVideo.WorkshopId(input)=="12345","Workshop ID parsing: "+input);
    foreach(var input in new[]{"0","18446744073709551616","../12345","https://steamcommunity.com.evil.invalid/sharedfiles/filedetails/?id=12345","https://steamcommunity.com@evil.invalid/sharedfiles/filedetails/?id=12345","https://steamcommunity.com/sharedfiles/filedetails/?id=12345&id=67890","https://steamcommunity.com:8443/sharedfiles/filedetails/?id=12345","steam://run/12345"})
      Need(WallpaperEngineVideo.WorkshopId(input)==null,"Rejected Workshop ID: "+input);
    Need(WallpaperEngineVideo.WorkshopPage("12345",true).AbsoluteUri=="steam://url/CommunityFilePage/12345","Steam page link");
    Need(WallpaperEngineVideo.WorkshopPage("12345",false).AbsoluteUri=="https://steamcommunity.com/sharedfiles/filedetails/?id=12345","Steam fallback page");
    string root=args[0],steam=Path.Combine(root,"Steam Library"),other=Path.Combine(root,"Second Library"),engine=Path.Combine(steam,"steamapps","common","wallpaper_engine");
    var paths=WallpaperEngineVideo.LibraryPaths("\"libraryfolders\"\r\n{\r\n\t\"path\"\t\""+steam.Replace("\\","\\\\")+"\"\r\n\t\"path\"\t\""+other.Replace("\\","\\\\")+"\"\r\n\t\"path\"\t\"\\\\\\\\server\\\\Steam\"\r\n}").ToArray();
    Need(paths.SequenceEqual(new[]{steam,other}),"Steam library discovery");
    string workshop=Path.Combine(steam,"steamapps","workshop","content","431960");
    string clip=Video(Project(Path.Combine(workshop,"12345"),"工坊视频","video","素材.mp4"),"素材.mp4");
    Video(Project(Path.Combine(other,"steamapps","workshop","content","431960","67890"),"另一库","video","clip.MP4"),"clip.MP4");
    Video(Project(Path.Combine(workshop,"10000"),"场景带预览","scene","preview.mp4"),"preview.mp4");
    Project(Path.Combine(workshop,"10001"),"越界路径","video",@"..\12345\素材.mp4");
    string broken=Project(Path.Combine(workshop,"10002"),"坏文件","video","broken.mp4");
    File.WriteAllBytes(Path.Combine(broken,"broken.mp4"),new byte[64]);
    string local=Project(Path.Combine(engine,"projects","myprojects","本地作品"),"本地作品","video","media/片段.mp4");
    Video(Path.Combine(local,"media"),"片段.mp4");
    string external=Video(root,"手动添加.mp4");
    var properties=new Dictionary<string,object>{{clip,new object()},{external,new object()}};
    File.WriteAllText(Path.Combine(engine,"config.json"),Json.Serialize(new Dictionary<string,object>{{Environment.UserName,new{wproperties=properties}}}));
    var entries=WallpaperEngineVideo.Scan(paths,new[]{engine});
    Need(entries.Length==4,"Only supported videos; duplicates and scene previews excluded");
    Need(entries.Any(x=>x.Path==clip&&x.Title=="工坊视频"&&x.Source=="创意工坊"&&x.WorkshopId=="12345"),"Workshop title, ID and Unicode file name");
    Need(entries.Any(x=>x.Title=="另一库")&&entries.Any(x=>x.Title=="本地作品")&&entries.Any(x=>x.Path==external),"All local sources included");
    var catalog=new WallpaperEngineVideo.Catalog(paths,new[]{engine});string problem;
    Need(catalog.Find("12345",out problem).Path==clip&&problem==null,"Exact local Workshop ID");
    Need(catalog.Find("10000",out problem)==null&&problem!=null,"Already installed scene is unsupported");
    Need(catalog.Find("10001",out problem)==null&&problem!=null,"Project cannot escape its directory");
    Need(catalog.Find("33333",out problem)==null&&problem==null,"Missing Workshop item is pending");
    string pending=Project(Path.Combine(workshop,"33333"),"下载中","video","wait.mp4");
    File.WriteAllBytes(Path.Combine(pending,"wait.mp4"),new byte[12]);
    Need(catalog.Find("33333",out problem)==null&&problem==null,"Incomplete content is pending");
    string downloaded=Video(pending,"wait.mp4");
    Need(catalog.Find("33333",out problem).Path==downloaded&&problem==null,"Open catalog detects completed content");
    string large=Video(Project(Path.Combine(workshop,"44444"),"大视频","video","large.mp4"),"large.mp4");
    try{
      const long largeSize=257L*1024*1024;
      using(var file=File.OpenWrite(large)){
        file.Position=25;file.Write(new byte[4],0,4); // The final mdat extends to EOF.
        file.SetLength(largeSize);
      }
      var entry=catalog.Find("44444",out problem);
      Need(entry!=null&&entry.Bytes==largeSize&&problem==null,"Large Workshop video remains eligible");
      Need(WallpaperEngineVideo.Scan(paths,new[]{engine}).Any(x=>x.Path==large),"Large video appears in the catalog");
    }finally{File.Delete(large);}
    string state=Path.Combine(root,"import-state"),selected=OpeningMedia.Import(clip,state);
    Need(OpeningMedia.Exists(state,selected),"A scanned path can be imported normally");
    // Minimal EBML document structure; codec checks run separately in the browser.
    var webmBytes=new byte[]{0x1a,0x45,0xdf,0xa3,0x87,0x42,0x82,0x84,119,101,98,109,0x18,0x53,0x80,0x67,0x8c,0x16,0x54,0xae,0x6b,0x81,1,0x1f,0x43,0xb6,0x75,0x81,1};
    var webm=Path.Combine(Project(Path.Combine(workshop,"55555"),"WebM 工坊作品","video","sample.WEBM"),"sample.WEBM");
    File.WriteAllBytes(webm,webmBytes.Take(webmBytes.Length-1).ToArray());
    Need(catalog.Find("55555",out problem)==null&&problem==null,"Truncated WebM is not offered");
    File.WriteAllBytes(webm,webmBytes);
    Need(catalog.Find("55555",out problem).Path==webm&&problem==null,"Workshop WebM completes pending lookup");
    string webmName=OpeningMedia.Import(webm,state);
    Need(webmName.EndsWith(".webm")&&OpeningMedia.Exists(state,webmName)&&OpeningMedia.Import(webm,state)==webmName,"WebM retains format, survives validation and deduplicates");
    string renamed=Path.Combine(root,"fake.webm");File.Copy(clip,renamed);
    try{OpeningMedia.Import(renamed,state);throw new Exception("Renamed MP4 passed as WebM");}catch(ArgumentException){}
    var mkv=Path.Combine(Project(Path.Combine(workshop,"66666"),"Matroska","video","sample.mkv"),"sample.mkv");
    var ebmlHeader=new byte[]{0x1a,0x45,0xdf,0xa3,0x8b,0x42,0x82,0x88,109,97,116,114,111,115,107,97};
    File.WriteAllBytes(mkv,ebmlHeader.Concat(webmBytes.Skip(12)).ToArray());
    Need(catalog.Find("66666",out problem).Path==mkv&&problem==null,"Workshop recognizes Matroska for conversion");
    var padding=new byte[]{0,0,0,16,102,114,101,101,0,0,0,0,0,0,0,0};
    using(var mov=new MemoryStream(padding.Concat(File.ReadAllBytes(clip).Skip(16)).ToArray()))
      Need(OpeningMedia.MatchesSource(mov,".mov")&&!OpeningMedia.MatchesFormat(mov,".mp4"),"Classic QuickTime without ftyp");
    using(var avi=new MemoryStream(new byte[]{82,73,70,70,5,0,0,0,65,86,73,32,0})){
      Need(OpeningMedia.MatchesSource(avi,".avi"),"AVI signature");
      avi.SetLength(12);Need(!OpeningMedia.MatchesSource(avi,".avi"),"Truncated AVI rejected");
    }
    Console.WriteLine("PASS: Steam libraries, exact IDs, pending downloads, MP4 and WebM import, truncation/format mismatch rejection and large video discovery");
    return 0;
  }
}
