/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;

static class LaunchConnection {
  public static Process OfficialProcess(int pid,string exe,int session){
    Process process=null;
    try{process=Process.GetProcessById(pid);if(!process.HasExited&&process.SessionId==session&&String.Equals(process.MainModule.FileName,exe,StringComparison.OrdinalIgnoreCase))return process;}
    catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
    if(process!=null)process.Dispose();return null;
  }
  internal static Process ManagedStoreProcess(int pid,long ticks,int session){
    Process process=null;
    try{
      process=Process.GetProcessById(pid);
      if(!process.HasExited&&process.SessionId==session&&process.StartTime.ToUniversalTime().Ticks==ticks&&IsStoreExecutable(process.MainModule.FileName))return process;
    }catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
    if(process!=null)process.Dispose();return null;
  }
  internal static bool IsStoreExecutable(string path){
    string prefix=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps")+Path.DirectorySeparatorChar;
    return !String.IsNullOrEmpty(path)&&path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)&&
      Regex.IsMatch(path.Substring(prefix.Length),@"\AOpenAI\.Codex_[0-9.]+_x64__2p2nqsd0c76g0\\app\\ChatGPT\.exe\z",RegexOptions.IgnoreCase);
  }
  public static int AvailablePort(IEnumerable<int> candidates){
    foreach(int port in candidates){var listener=new TcpListener(IPAddress.Loopback,port);try{listener.ExclusiveAddressUse=true;listener.Start();return port;}catch(SocketException){}finally{listener.Stop();}}
    throw new InvalidOperationException("增强启动的本地连接端口均不可用，请稍后重试。未修改其他进程或网络设置。");
  }
}
