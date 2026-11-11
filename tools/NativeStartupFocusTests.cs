/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Threading;
using System.Windows.Forms;

internal static class NativeStartupFocusTests {
  [DllImport("user32.dll", CharSet=CharSet.Unicode)]
  static extern IntPtr CreateDesktop(string name,IntPtr a,IntPtr b,int c,uint access,IntPtr e);
  [DllImport("user32.dll",SetLastError=true)] static extern bool SetThreadDesktop(IntPtr desktop);
  [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr desktop);
  [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr window,uint command);
  [DllImport("user32.dll")] static extern IntPtr GetActiveWindow();
  [DllImport("user32.dll",EntryPoint="GetWindowThreadProcessId")]
  static extern uint RealWindowProcess(IntPtr window,out uint pid);
  internal static IntPtr Foreground,ForeignWindow;
  internal static uint WindowProcess(IntPtr window,out uint pid){
    if(window==ForeignWindow){pid=UInt32.MaxValue;return 1;}
    return RealWindowProcess(window,out pid);
  }
  const BindingFlags Fields=BindingFlags.Instance|BindingFlags.NonPublic;
  static void Set(object obj,string field,object value){
    obj.GetType().GetField(field,Fields).SetValue(obj,value);
  }
  static bool Before(IntPtr first,IntPtr later){
    for(var window=first;window!=IntPtr.Zero;window=GetWindow(window,2))
      if(window==later)return true;
    return false;
  }
  static void Check(bool value,string message){if(!value)throw new Exception(message);}
  static void Run(string state){
    Directory.CreateDirectory(state);
    var observer=(NativeStartupObserver)FormatterServices.GetUninitializedObject(typeof(NativeStartupObserver));
    using(var target=new Form())
    using(var other=new Form())
    using(var splash=new OpeningSplash()){
      target.Bounds=new Rectangle(100,100,800,480);
      other.Bounds=new Rectangle(200,200,300,180);
      splash.Bounds=target.Bounds;
      target.Show();other.Show();
      splash.Prewarming=false;splash.TopMost=true;splash.Show(target);
      Application.DoEvents();
      var clock=Stopwatch.StartNew();
      Set(observer,"overlay",splash);
      Set(observer,"target",target.Handle);
      Set(observer,"playing",true);
      Set(observer,"firstFrame",true);
      Set(observer,"playClock",clock);
      Set(observer,"began",DateTime.UtcNow);
      Set(observer,"filmDuration",66.666);
      Set(observer,"log",Path.Combine(state,"observer.log"));
      Set(observer,"trace",new StartupTrace(state,"native-focus"));
      var follow=typeof(NativeStartupObserver).GetMethod("Follow",Fields);
      var playing=typeof(NativeStartupObserver).GetField("playing",Fields);
      Thread.Sleep(650);
      ForeignWindow=other.Handle;Foreground=other.Handle;
      var active=GetActiveWindow();
      follow.Invoke(observer,null);
      Check((bool)playing.GetValue(observer)&&splash.Visible,"Native foreground change ended playback");
      Check(GetActiveWindow()==active,"Native focus handling activated a window");
      Check(Before(other.Handle,splash.Handle)&&Before(splash.Handle,target.Handle),
        "Owned splash must stay above Codex and below the unrelated foreground");
      Console.WriteLine("PASS: native focus change keeps the film alive without blocking the foreground window");

      Foreground=target.Handle;follow.Invoke(observer,null);
      Check(splash.TopMost&&(bool)playing.GetValue(observer),"Returning to Codex did not restore the splash");
      Console.WriteLine("PASS: native playback restores above Codex on return");

      splash.ResetFocus();splash.Hide();splash.TopMost=true;splash.Show(target);
      Foreground=other.Handle;follow.Invoke(observer,null);
      Check(!splash.TopMost&&(bool)playing.GetValue(observer),"Reused native renderer ignored the same foreground window");
      Console.WriteLine("PASS: a reused renderer handles the same foreground window on the next playback");

      target.Hide();follow.Invoke(observer,null);
      Check(!(bool)playing.GetValue(observer)&&!splash.Visible,"A hidden Codex window left a blocking overlay");
      Check(File.ReadAllText(Path.Combine(state,"native-focus.jsonl")).Contains("target-hidden"),"Missing hidden-target cleanup");
      Console.WriteLine("PASS: hiding Codex still clears its splash");
    }
  }
  static int Main(string[] args){
    var desktop=CreateDesktop("CodexNativeFocus_"+Guid.NewGuid().ToString("N"),IntPtr.Zero,IntPtr.Zero,0,0x1ff,IntPtr.Zero);
    if(desktop==IntPtr.Zero)return 2;
    Exception error=null;
    var thread=new Thread(()=>{
      try{
        if(!SetThreadDesktop(desktop))throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        Run(args[0]);
      }catch(Exception e){error=e.GetBaseException();}
    });
    thread.Start();thread.Join();CloseDesktop(desktop);
    if(error==null)return 0;
    Console.Error.WriteLine(error.Message);
    return 1;
  }
}
