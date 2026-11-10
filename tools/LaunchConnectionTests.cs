/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
class LaunchConnectionTests {
  static void Check(bool value,string message){if(!value)throw new Exception(message);}
  static void Main(){
    using(var current=Process.GetCurrentProcess()){
      using(var found=LaunchConnection.OfficialProcess(current.Id,current.MainModule.FileName,current.SessionId))Check(found!=null,"live owner accepted");
      Check(LaunchConnection.OfficialProcess(current.Id,"C:\\not-official.exe",current.SessionId)==null,"wrong executable rejected");
      Check(LaunchConnection.OfficialProcess(current.Id,current.MainModule.FileName,current.SessionId+1)==null,"other session rejected");
      Check(LaunchConnection.OfficialProcess(Int32.MaxValue,current.MainModule.FileName,current.SessionId)==null,"missing owner safely skipped");
      Check(LaunchConnection.ManagedStoreProcess(current.Id,current.StartTime.ToUniversalTime().Ticks,current.SessionId)==null,"replay cannot target an unrelated executable");
      string store=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps");
      string codex=Path.Combine(store,@"OpenAI.Codex_26.1103.4239.0_x64__2p2nqsd0c76g0\app\ChatGPT.exe");
      Check(LaunchConnection.IsStoreExecutable(codex),"replay recognizes the Store installation");
      Check(!LaunchConnection.IsStoreExecutable(codex.Replace("app\\ChatGPT.exe","extra\\app\\ChatGPT.exe"))&&!LaunchConnection.IsStoreExecutable(codex.Replace("2p2nqsd0c76g0","other")),"replay rejects alternate package and nested paths");
      var info=new ProcessStartInfo("cmd.exe","/c exit 0"){UseShellExecute=false,CreateNoWindow=true};
      using(var exited=Process.Start(info)){int pid=exited.Id;Check(exited.WaitForExit(5000),"fixture child exits");Check(LaunchConnection.OfficialProcess(pid,current.MainModule.FileName,current.SessionId)==null,"exited owner safely skipped");}
    }
    var occupied=new TcpListener(IPAddress.Loopback,0);occupied.ExclusiveAddressUse=true;occupied.Start();
    try{
      int busy=((IPEndPoint)occupied.LocalEndpoint).Port;
      int free=LaunchConnection.AvailablePort(new[]{busy}.Concat(Enumerable.Range(19400,50)));
      Check(free!=busy,"busy port skipped");
      var probe=new TcpListener(IPAddress.Loopback,free);probe.ExclusiveAddressUse=true;try{probe.Start();}finally{probe.Stop();}
      bool refused=false;try{LaunchConnection.AvailablePort(new[]{busy});}catch(InvalidOperationException){refused=true;}Check(refused,"occupied-only range rejected");
      Check(occupied.Server.IsBound,"existing listener untouched");
    }finally{occupied.Stop();}
    Console.WriteLine("PASS: exited/missing owner, executable/session validation, busy-port fallback, released probe, occupied-only range, existing listener untouched");
  }
}
