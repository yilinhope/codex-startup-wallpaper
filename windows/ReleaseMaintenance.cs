/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Text.RegularExpressions;
using System.Threading;

internal static class ReleaseMaintenance {
  static string[] RunningPaths(){
    var options=new EnumerationOptions{ReturnImmediately=false,Timeout=TimeSpan.FromSeconds(3)};
    using(var search=new ManagementObjectSearcher("root\\CIMV2",
        "SELECT ExecutablePath,CommandLine FROM Win32_Process",options))
    using(var processes=search.Get()){
      var paths=new List<string>();
      foreach(ManagementObject process in processes)using(process){
        paths.Add(Convert.ToString(process["ExecutablePath"]));
        paths.Add(Convert.ToString(process["CommandLine"]));
      }
      return paths.ToArray();
    }
  }
  internal static void Clean(string installation,string current,string[] media){
    // This runs off the startup path. An incomplete process inventory keeps all releases.
    try{
      using(var gate=new Mutex(false,"Local\\CodexOpeningInstall")){
        bool entered=false;
        try{
          try{entered=gate.WaitOne(0);}catch(AbandonedMutexException){entered=true;}
          if(entered)CleanInactive(installation,current,media,RunningPaths(),DateTime.UtcNow);
        }finally{if(entered)gate.ReleaseMutex();}
      }
    }catch(IOException){}catch(UnauthorizedAccessException){}catch(ManagementException){}catch(System.Runtime.InteropServices.COMException){}
  }
  static bool PlainTree(string directory){
    if(!MediaStorage.Plain(directory))return false;
    foreach(var file in Directory.EnumerateFiles(directory))if(!MediaStorage.Plain(file))return false;
    return Directory.EnumerateDirectories(directory).All(PlainTree);
  }
  internal static int CleanInactive(string installation,string current,string[] media,string[] running,DateTime now){
    var releases=Path.GetFullPath(Path.Combine(installation,"releases"));
    if(!Directory.Exists(releases)||running==null)return 0;
    InstallationLocation.CheckPlainPath(releases);
    int removed=0;
    foreach(var directory in Directory.EnumerateDirectories(releases)){
      try{
        var name=Path.GetFileName(directory);
        var identity=Regex.Match(name,@"\A(retired-)?([0-9a-f]{16})(-(lite|full))?\z");
        if(!identity.Success)continue;
        if(InstallationLocation.Contains(directory,current)||
          (media??new string[0]).Any(path=>InstallationLocation.Contains(directory,path))||
          running.Any(path=>path!=null&&path.IndexOf(directory,StringComparison.OrdinalIgnoreCase)>=0))continue;
        var retired=identity.Groups[1].Success?directory:Path.Combine(releases,"retired-"+name);
        var record=Path.Combine(releases,"."+Path.GetFileName(retired)+".cleanup");
        var marker=Path.Combine(directory,".complete");
        var ownership=identity.Groups[1].Success&&File.Exists(record)?record:marker;
        if(!File.Exists(ownership)||!MediaStorage.Plain(ownership)||new FileInfo(ownership).Length!=64||!PlainTree(directory))continue;
        var hash=File.ReadAllText(ownership);
        if(!Regex.IsMatch(hash,@"\A[0-9a-f]{64}\z")||!hash.StartsWith(identity.Groups[2].Value,StringComparison.Ordinal))continue;
        if(File.Exists(record)&&(!MediaStorage.Plain(record)||new FileInfo(record).Length!=64||File.ReadAllText(record)!=hash))continue;
        // Give a just-prepared launcher time to start its helper processes.
        var completed=File.GetLastWriteTimeUtc(ownership);
        if(now-completed<TimeSpan.FromDays(1))continue;
        // Retire before deleting so a partial failure can be retried without
        // leaving an apparently complete package at its extraction location.
        if(retired!=directory)Directory.Move(directory,retired);
        File.WriteAllText(record,hash);File.SetLastWriteTimeUtc(record,completed);
        Directory.Delete(retired,true);
        File.Delete(record);
        removed++;
      }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    return removed;
  }
}
