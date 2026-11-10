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
using System.Text;
using System.Web.Script.Serialization;

sealed class StartupTrace {
  readonly string file,run=Guid.NewGuid().ToString("N");readonly Stopwatch clock=Stopwatch.StartNew();readonly JavaScriptSerializer json=new JavaScriptSerializer();
  public StartupTrace(string state,string name){file=Path.Combine(state,name+".jsonl");}
  public void Write(string stage,object details=null){try{Directory.CreateDirectory(Path.GetDirectoryName(file));if(File.Exists(file)&&new FileInfo(file).Length>1024*1024){File.Copy(file,file+".1",true);File.WriteAllText(file,"");}File.AppendAllText(file,json.Serialize(new{time=DateTime.UtcNow.ToString("o"),run=run,elapsedMs=clock.ElapsedMilliseconds,stage=stage,details=details})+Environment.NewLine,new UTF8Encoding(false));}catch{}}
  public static Dictionary<string,double> FrameMetrics(Dictionary<string,object> message){
    var result=new Dictionary<string,double>();object value;if(!message.TryGetValue("metrics",out value))return result;var metrics=value as Dictionary<string,object>;if(metrics==null)return result;
    foreach(var name in new[]{"frames","medianFrameMs","p95FrameMs","p95RenderMs","slowFrames","videoFrames","droppedVideoFrames"}){object item;double number;if(metrics.TryGetValue(name,out item)&&item!=null&&Double.TryParse(Convert.ToString(item,System.Globalization.CultureInfo.InvariantCulture),System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out number)&&!Double.IsNaN(number)&&!Double.IsInfinity(number)&&number>=0&&number<=1000000000)result[name]=number;}
    return result;
  }
}

sealed class WorkspaceStartupLog {
  readonly string[] folders;
  readonly string pattern;
  readonly DateTime startedUtc;
  internal static WorkspaceStartupLog ForProcess(Process app){
    return new WorkspaceStartupLog(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Codex","Logs"),app.Id,app.StartTime.ToUniversalTime());
  }
  internal WorkspaceStartupLog(string root,int pid,DateTime startedUtc){
    this.startedUtc=startedUtc;
    pattern="*-"+pid+"-t0-*.log";
    var end=startedUtc.AddMinutes(3);
    folders=new[]{startedUtc,startedUtc.ToLocalTime(),end,end.ToLocalTime()}
      .Select(day=>Path.Combine(root,day.ToString("yyyy",CultureInfo.InvariantCulture),day.ToString("MM",CultureInfo.InvariantCulture),day.ToString("dd",CultureInfo.InvariantCulture))).Distinct().ToArray();
  }
  internal bool Ready(){
    foreach(var folder in folders){
      if(!Directory.Exists(folder))continue;
      foreach(var file in Directory.EnumerateFiles(folder,pattern)){
        if(File.GetLastWriteTimeUtc(file)<startedUtc)continue;
        try{
          using(var stream=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){
            // Keep each startup poll bounded even if the official log grows quickly.
            stream.Position=Math.Max(0,stream.Length-256*1024);
            using(var reader=new StreamReader(stream)){
              if(stream.Position>0)reader.ReadLine();
              for(string line;(line=reader.ReadLine())!=null;)if(ReadyLine(line,startedUtc))return true;
            }
          }
        }catch(IOException){}catch(UnauthorizedAccessException){}
      }
    }
    return false;
  }
  internal static bool ReadyLine(string line,DateTime startedUtc){
    if(!line.Contains(" [electron-message-handler] client.performance.span ")||
       !line.Contains(" name=app_start ")||!line.Contains(" outcome=success ")||
       !line.Contains(" rendererWindowAppearance=primary ")||!line.Contains(" rendererWindowVisible=true"))return false;
    int stampEnd=line.IndexOf(' '),marksStart=line.IndexOf(" marksMs={",StringComparison.Ordinal);
    if(stampEnd<0||marksStart<0)return false;
    int marksEnd=line.IndexOf('}',marksStart);
    if(marksEnd<0)return false;
    var marks=line.Substring(marksStart,marksEnd-marksStart);
    if(!marks.Contains("\"shell_visible\":")||
       !(marks.Contains("\"home_visible\":")||marks.Contains("\"thread_visible\":")||marks.Contains("\"remote_thread_visible\":")))return false;
    DateTime stamp;
    return DateTime.TryParse(line.Substring(0,stampEnd),CultureInfo.InvariantCulture,DateTimeStyles.AssumeUniversal|DateTimeStyles.AdjustToUniversal,out stamp)&&stamp>=startedUtc;
  }
  internal static void Verify(){
    var started=new DateTime(2026,11,10,1,13,25,DateTimeKind.Utc);
    const string ready="2026-11-10T01:13:39.708Z info [electron-message-handler] client.performance.span marksMs={\"shell_visible\":4227.1,\"home_visible\":4227.1,\"sidebar_ready\":4734.7} name=app_start outcome=success rendererWindowAppearance=primary rendererWindowFocused=false rendererWindowVisible=true";
    if(!ReadyLine(ready,started)||!ReadyLine(ready.Replace("home_visible","thread_visible"),started)||
       !ReadyLine(ready.Replace("home_visible","remote_thread_visible"),started)||
       ReadyLine(ready,started.AddMinutes(1))||ReadyLine(ready.Replace("=primary ","=avatarOverlay "),started)||
       ReadyLine(ready.Replace("Visible=true","Visible=false"),started)||
       ReadyLine(ready.Replace("outcome=success","outcome=error"),started)||
       ReadyLine(ready.Replace("\"home_visible\"","\"app_routes_mounted\""),started)||
       ReadyLine(ready.Replace("name=app_start","name=thread_navigation"),started))throw new Exception("Official startup readiness regression");
    Console.WriteLine("PASS: official home/thread readiness, rejecting stale, failed and auxiliary windows");
  }
}
