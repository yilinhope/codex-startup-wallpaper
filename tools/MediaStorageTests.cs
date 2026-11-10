/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

static class MediaStorageTests {
  static void Check(bool pass,string why){if(!pass)throw new Exception(why);}
  static string Create(string root,string folder,string ext,string body){
    var bytes=Encoding.UTF8.GetBytes(body);
    string name;
    using(var sha=SHA256.Create())name=BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant()+ext;
    var path=Path.Combine(root,folder,name);
    Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllBytes(path,bytes);return path;
  }
  static void Reject(Action action){
    try{action();}catch(IOException){return;}
    throw new Exception("Expected an I/O failure");
  }
  static int Main(string[] args){
    var workspace=args[0];var state=Path.Combine(workspace,"legacy");
    var first=Path.Combine(workspace,"选择的素材盘");
    var target=Path.Combine(workspace,"another");
    var oldImage=Create(state,MediaStorage.Images,".png","first imported image");
    var unrelated=Path.Combine(state,MediaStorage.Images,"notes.txt");File.WriteAllText(unrelated,"keep");
    string settings=Path.Combine(state,"manager-settings.json");
    Action<string,string[]> save=(dir,previous)=>File.WriteAllText(settings,new JavaScriptSerializer().Serialize(new {
      MediaDirectory=dir,PreviousMediaDirectories=previous
    }));
    var initial=MediaStorage.Read(state);
    Check(initial.Current==state&&initial.HasFiles(),"Legacy imports were not discoverable");
    Check(MediaStorage.DefaultFor(Path.Combine(workspace,"app","CodexOpening.exe"))==
      Path.Combine(workspace,"app",MediaStorage.DefaultFolder),"Default was not relative to the executable");
    initial.Change(first,false,CancellationToken.None,save);
    var selected=MediaStorage.Read(state);
    Check(selected.Current==first&&selected.FindRoot(MediaStorage.Images,Path.GetFileName(oldImage))==state&&File.Exists(oldImage),
      "Switching without migration lost access to the earlier image");
    var oldVideo=Create(first,MediaStorage.Videos,".webm","second imported video");

    Reject(()=>selected.Change(target,true,CancellationToken.None,(dir,previous)=>{throw new IOException("Simulated settings write failure");}));
    Check(MediaStorage.Read(state).Current==first&&File.Exists(oldImage)&&File.Exists(oldVideo),"Commit failure removed an original");
    Check(!File.Exists(Path.Combine(target,MediaStorage.Videos,Path.GetFileName(oldVideo))),"Failed change left a staged video");
    var conflicting=Path.Combine(target,MediaStorage.Videos,Path.GetFileName(oldVideo));
    Directory.CreateDirectory(Path.GetDirectoryName(conflicting));File.WriteAllText(conflicting,"unrelated content");
    Reject(()=>selected.Change(target,true,CancellationToken.None,save));
    Check(File.ReadAllText(conflicting)=="unrelated content"&&File.Exists(oldVideo),"Migration overwrote a conflicting file");
    File.Delete(conflicting);

    var moved=selected.Change(target,true,CancellationToken.None,save);
    var updated=MediaStorage.Read(state);
    Check(moved.Moved==2&&moved.Kept==0&&updated.Current==target,"Both remembered locations should migrate");
    Check(!File.Exists(oldImage)&&!File.Exists(oldVideo)&&File.Exists(unrelated),"Migration touched unrelated files or kept originals");
    Check(File.ReadAllText(Path.Combine(target,MediaStorage.Images,Path.GetFileName(oldImage)))=="first imported image"&&
      File.ReadAllText(Path.Combine(target,MediaStorage.Videos,Path.GetFileName(oldVideo)))=="second imported video","Moved contents changed");
    Console.WriteLine("PASS: executable-relative default, legacy lookup, switch without moving, conflict and rollback, verified migration");
    return 0;
  }
}
