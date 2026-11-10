/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

// Shell presentation only. This does not grant an MSIX package identity.
internal sealed class TaskbarIdentity:IDisposable {
  internal const string AppId="CodexOpening.Enhanced";
  [StructLayout(LayoutKind.Sequential)] struct Key {public Guid fmt;public uint id;public Key(uint value){fmt=new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3");id=value;}}
  [StructLayout(LayoutKind.Explicit,Size=24)] struct Value {[FieldOffset(0)]public ushort type;[FieldOffset(8)]public IntPtr data;}
  [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] interface Store {
    [PreserveSig]int Count(out uint n);[PreserveSig]int At(uint n,out Key key);[PreserveSig]int Get(ref Key key,out Value value);[PreserveSig]int Set(ref Key key,ref Value value);[PreserveSig]int Commit();
  }
  [DllImport("shell32.dll")]static extern int SHGetPropertyStoreForWindow(IntPtr window,ref Guid iid,out Store store);
  [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern int SHGetPropertyStoreFromParsingName(string path,IntPtr bind,uint flags,ref Guid iid,out Store store);
  [DllImport("ole32.dll")]static extern int PropVariantClear(ref Value value);
  [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr LoadImage(IntPtr module,string file,uint type,int width,int height,uint flags);
  [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr icon);
  [DllImport("user32.dll")]static extern bool IsWindow(IntPtr window);
  [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
  [DllImport("user32.dll")]static extern IntPtr SendMessageTimeout(IntPtr window,uint message,IntPtr w,IntPtr l,uint flags,uint timeout,out IntPtr result);
  readonly IntPtr window;readonly int pid;IntPtr small,big,oldSmall,oldBig;bool disposed;
  readonly Dictionary<uint,string> before=new Dictionary<uint,string>(),written=new Dictionary<uint,string>();
  static void Check(int hr){Marshal.ThrowExceptionForHR(hr);}
  static Store WindowStore(IntPtr window){Store store;Guid iid=typeof(Store).GUID;Check(SHGetPropertyStoreForWindow(window,ref iid,out store));return store;}
  static string Read(Store store,uint id){var key=new Key(id);Value value;Check(store.Get(ref key,out value));try{if(value.type==0)return null;if(value.type!=31)throw new InvalidOperationException("Unexpected shell property type");return Marshal.PtrToStringUni(value.data);}finally{PropVariantClear(ref value);}}
  static void Write(Store store,uint id,string text){var key=new Key(id);var value=new Value();if(text!=null){value.type=31;value.data=Marshal.StringToCoTaskMemUni(text);}try{Check(store.Set(ref key,ref value));}finally{PropVariantClear(ref value);}}
  internal static string ReadWindowProperty(IntPtr window,uint id){var store=WindowStore(window);try{return Read(store,id);}finally{Marshal.ReleaseComObject(store);}}
  internal static void ConfigureShortcut(string path){Store store;Guid iid=typeof(Store).GUID;Check(SHGetPropertyStoreFromParsingName(path,IntPtr.Zero,2,ref iid,out store));try{Write(store,5,AppId);Check(store.Commit());}finally{Marshal.ReleaseComObject(store);}}
  bool OwnsWindow(){uint owner;return IsWindow(window)&&GetWindowThreadProcessId(window,out owner)!=0&&owner==pid;}
  static IntPtr IconMessage(IntPtr window,uint message,int kind,IntPtr value){IntPtr result;if(SendMessageTimeout(window,message,new IntPtr(kind),value,2,500,out result)==IntPtr.Zero)throw new InvalidOperationException("Window icon message timed out");return result;}
  internal TaskbarIdentity(IntPtr target,int expectedPid,string iconFile,string relaunchCommand){
    window=target;pid=expectedPid;if(!OwnsWindow())throw new InvalidOperationException("Window does not belong to the enhanced client");
    try{
      small=LoadImage(IntPtr.Zero,iconFile,1,16,16,0x10);big=LoadImage(IntPtr.Zero,iconFile,1,32,32,0x10);if(small==IntPtr.Zero||big==IntPtr.Zero)throw new InvalidOperationException("Cannot load taskbar icon");
      oldSmall=IconMessage(window,0x7f,0,IntPtr.Zero);oldBig=IconMessage(window,0x7f,1,IntPtr.Zero);
      var store=WindowStore(window);try{
        foreach(uint id in new uint[]{2,3,4,5})before[id]=Read(store,id);
        foreach(var pair in new[]{new KeyValuePair<uint,string>(2,relaunchCommand),new KeyValuePair<uint,string>(3,iconFile+",0"),new KeyValuePair<uint,string>(4,"Codex 增强启动"),new KeyValuePair<uint,string>(5,AppId)}){Write(store,pair.Key,pair.Value);written[pair.Key]=pair.Value;}
      }finally{Marshal.ReleaseComObject(store);}
      IconMessage(window,0x80,0,small);IconMessage(window,0x80,1,big);
    }catch{Dispose();throw;}
  }
  public void Dispose(){if(disposed)return;disposed=true;if(OwnsWindow()){
    try{if(IconMessage(window,0x7f,0,IntPtr.Zero)==small)IconMessage(window,0x80,0,oldSmall);if(IconMessage(window,0x7f,1,IntPtr.Zero)==big)IconMessage(window,0x80,1,oldBig);}catch{}
    try{var store=WindowStore(window);try{foreach(var pair in written)if(Read(store,pair.Key)==pair.Value)Write(store,pair.Key,before[pair.Key]);}finally{Marshal.ReleaseComObject(store);}}catch{}
  }if(small!=IntPtr.Zero)DestroyIcon(small);if(big!=IntPtr.Zero)DestroyIcon(big);}
  internal static string CacheOfficialIcon(string officialExe,string cacheDirectory){
    string package=Path.GetDirectoryName(Path.GetDirectoryName(officialExe)),png=Path.Combine(package,"assets","Square44x44Logo.png");
    if(!File.Exists(png))throw new FileNotFoundException("Official package icon missing",png);
    byte[] source=File.ReadAllBytes(png);string hash;using(var sha=SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(source)).Replace("-","").Substring(0,16);
    Directory.CreateDirectory(cacheDirectory);string target=Path.Combine(cacheDirectory,"codex-"+hash+".ico");if(File.Exists(target))return target;
    var images=new List<byte[]>();var sizes=new[]{16,32,48,256};using(var stream=new MemoryStream(source))using(var original=Image.FromStream(stream))foreach(int size in sizes)using(var bitmap=new Bitmap(size,size))using(var g=Graphics.FromImage(bitmap))using(var output=new MemoryStream()){g.InterpolationMode=System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;g.DrawImage(original,0,0,size,size);bitmap.Save(output,ImageFormat.Png);images.Add(output.ToArray());}
    using(var output=new MemoryStream())using(var writer=new BinaryWriter(output)){writer.Write((ushort)0);writer.Write((ushort)1);writer.Write((ushort)sizes.Length);int offset=6+16*sizes.Length;for(int i=0;i<sizes.Length;i++){writer.Write((byte)(sizes[i]==256?0:sizes[i]));writer.Write((byte)(sizes[i]==256?0:sizes[i]));writer.Write((ushort)0);writer.Write((ushort)1);writer.Write((ushort)32);writer.Write(images[i].Length);writer.Write(offset);offset+=images[i].Length;}foreach(var bytes in images)writer.Write(bytes);string temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";File.WriteAllBytes(temp,output.ToArray());try{File.Move(temp,target);}catch(IOException){File.Delete(temp);if(!File.Exists(target))throw;}}
    return target;
  }
}
