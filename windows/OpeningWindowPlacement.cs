/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal static class OpeningWindowPlacement {
  const int ExtendedStyle=-20;
  const long ToolWindow=0x80,NoActivate=0x08000000;
  [StructLayout(LayoutKind.Sequential)] struct Rect {public int Left,Top,Right,Bottom;}
  [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h,uint command);
  [DllImport("user32.dll",EntryPoint="GetWindowLongPtrW")] static extern IntPtr GetWindowLongPtr(IntPtr h,int index);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder name,int capacity);
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h,out Rect rect);
  [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
  [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attribute,out Rect rect,int size);
  [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int attribute,out int value,int size);

  internal static bool IsPrimaryClientWindow(IntPtr window){
    if(window==IntPtr.Zero||GetWindow(window,4)!=IntPtr.Zero)return false;
    // Codex's auxiliary overlays can share the main window's PID and Electron class.
    if((GetWindowLongPtr(window,ExtendedStyle).ToInt64()&(ToolWindow|NoActivate))!=0)return false;
    var name=new StringBuilder(48);
    return GetClassName(window,name,name.Capacity)>0&&name.ToString()=="Chrome_WidgetWin_1";
  }
  internal static bool IsCloaked(IntPtr h){
    int value;return DwmGetWindowAttribute(h,14,out value,sizeof(int))==0&&value!=0;
  }
  internal static bool TryFrame(IntPtr window,out Rectangle frame){
    frame=Rectangle.Empty;
    if(window==IntPtr.Zero||!IsWindowVisible(window)||IsIconic(window)||IsCloaked(window))return false;
    Rect rect;
    if(DwmGetWindowAttribute(window,9,out rect,Marshal.SizeOf(typeof(Rect)))!=0&&!GetWindowRect(window,out rect))return false;
    frame=Rectangle.FromLTRB(rect.Left,rect.Top,rect.Right,rect.Bottom);
    return frame.Width>0&&frame.Height>0;
  }
  internal static Rectangle Recall(Form splash){
    var fallback=Screen.FromPoint(Cursor.Position);
    Rectangle saved;bool maximized;
    try{
      string home=Environment.GetEnvironmentVariable("CODEX_HOME");
      if(String.IsNullOrWhiteSpace(home))home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
      if(!Path.IsPathRooted(home)||!TryRead(File.ReadAllText(Path.Combine(home,".codex-global-state.json")),out saved,out maximized))return fallback.WorkingArea;
    }catch(IOException){return fallback.WorkingArea;}
    catch(UnauthorizedAccessException){return fallback.WorkingArea;}
    catch(ArgumentException){return fallback.WorkingArea;}
    catch(InvalidOperationException){return fallback.WorkingArea;}
    var screen=Screen.AllScreens.FirstOrDefault(s=>s.Bounds.Contains(saved.Location));
    var work=(screen??fallback).WorkingArea;
    if(maximized)return work;
    // The saved size uses logical pixels. Once the app shows, follow its actual frame.
    splash.Location=work.Location;
    var dpi=GetDpiForWindow(splash.Handle);
    return Fit(saved,(screen??fallback).Bounds,work,dpi==0?1:dpi/96.0,screen!=null);
  }
  static bool TryRead(string text,out Rectangle saved,out bool maximized){
    saved=Rectangle.Empty;maximized=false;
    var root=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(text);
    object value;
    if(root==null||!root.TryGetValue("electron-main-window-bounds",out value))return false;
    var bounds=value as Dictionary<string,object>;
    int x,y,w,h;
    if(bounds==null||!ReadInt(bounds,"x",-1000000,1000000,out x)||!ReadInt(bounds,"y",-1000000,1000000,out y)||
      !ReadInt(bounds,"width",100,32768,out w)||!ReadInt(bounds,"height",100,32768,out h))return false;
    saved=new Rectangle(x,y,w,h);maximized=bounds.TryGetValue("isMaximized",out value)&&true.Equals(value);
    return true;
  }
  static bool ReadInt(Dictionary<string,object> bounds,string key,int min,int max,out int number){
    object value;number=0;
    if(!bounds.TryGetValue(key,out value)||!(value is int))return false;
    number=(int)value;return number>=min&&number<=max;
  }
  static Rectangle Fit(Rectangle saved,Rectangle monitor,Rectangle work,double scale,bool onMonitor){
    int width=Math.Min(work.Width,(int)Math.Round(saved.Width*scale)),height=Math.Min(work.Height,(int)Math.Round(saved.Height*scale));
    int left=onMonitor?monitor.Left+(int)Math.Round((saved.Left-monitor.Left)*scale):work.Left+(work.Width-width)/2;
    int top=onMonitor?monitor.Top+(int)Math.Round((saved.Top-monitor.Top)*scale):work.Top+(work.Height-height)/2;
    return new Rectangle(Math.Max(work.Left,Math.Min(left,work.Right-width)),Math.Max(work.Top,Math.Min(top,work.Bottom-height)),width,height);
  }
  internal static void Verify(){
    const string sample="{\"electron-main-window-bounds\":{\"x\":200,\"y\":100,\"width\":800,\"height\":600,\"isMaximized\":true}}";
    Rectangle saved;bool maximized;
    var screen=new Rectangle(0,0,1920,1080);var work=new Rectangle(0,0,1920,1040);
    if(!TryRead(sample,out saved,out maximized)||!maximized||saved!=new Rectangle(200,100,800,600)||
      Fit(saved,screen,work,1,true)!=saved||
      Fit(saved,screen,work,1.5,true)!=new Rectangle(300,140,1200,900)||
      Fit(saved,screen,work,1,false)!=new Rectangle(560,220,800,600)||
      TryRead(sample.Replace("800","0"),out saved,out maximized))throw new Exception("Opening window placement regression");
    Console.WriteLine("PASS: saved window bounds, scaling, work area and disconnected display");
  }
}
