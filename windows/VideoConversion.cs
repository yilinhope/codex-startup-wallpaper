/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

internal static class VideoConversion {
  static bool IsExecutable(string path){
    return !String.IsNullOrWhiteSpace(path)&&Regex.IsMatch(path,@"\A[A-Za-z]:[\\/]")&&
      Regex.IsMatch(Path.GetFileName(path),@"\Affmpeg(?:[-_].*)?\.exe\z",RegexOptions.IgnoreCase)&&File.Exists(path);
  }
  internal static string FindInstalled(){
    var configured=Environment.GetEnvironmentVariable("CODEX_OPENING_FFMPEG");
    if(IsExecutable(configured))return Path.GetFullPath(configured);
    foreach(var raw in (Environment.GetEnvironmentVariable("PATH")??"").Split(';')){
      var folder=raw.Trim().Trim('"');if(!Regex.IsMatch(folder,@"\A[A-Za-z]:[\\/]"))continue;
      try{var path=Path.Combine(folder,"ffmpeg.exe");if(IsExecutable(path))return Path.GetFullPath(path);}catch(ArgumentException){}
    }
    // Common portable ComfyUI layout; no recursive drive search or installation.
    foreach(var drive in DriveInfo.GetDrives()){
      try{
        if(drive.DriveType!=DriveType.Fixed||!drive.IsReady)continue;
        foreach(var root in Directory.EnumerateDirectories(drive.RootDirectory.FullName,"ComfyUI*")){
          if(!File.Exists(Path.Combine(root,"ComfyUI","main.py")))continue;
          foreach(var python in new[]{"python","python_embeded","python_embedded"}){
            var bin=Path.Combine(root,python,"Lib","site-packages","imageio_ffmpeg","binaries");
            if(!Directory.Exists(bin))continue;
            var found=Directory.EnumerateFiles(bin,"ffmpeg*.exe").OrderByDescending(x=>x,StringComparer.OrdinalIgnoreCase).FirstOrDefault(IsExecutable);
            if(found!=null)return found;
          }
        }
      }catch(IOException){}catch(UnauthorizedAccessException){}
    }
    return null;
  }
  static string Quoted(string path){
    if(path.IndexOf('"')>=0)throw new ArgumentException("视频路径无效。");
    return "\""+path+"\"";
  }
  static int Run(string executable,string arguments,string workingDirectory,CancellationToken token,out string log){
    token.ThrowIfCancellationRequested();
    var lines=new StringBuilder();
    var info=new ProcessStartInfo(executable,arguments){
      WorkingDirectory=workingDirectory,UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true
    };
    using(var process=new Process{StartInfo=info}){
      process.ErrorDataReceived+=(s,e)=>{if(e.Data!=null&&lines.Length<65536)lines.AppendLine(e.Data);};
      try{process.Start();}catch(Win32Exception){throw new ArgumentException("无法启动现有的 FFmpeg，请检查所选程序。");}
      process.BeginErrorReadLine();
      while(!process.WaitForExit(200)){
        if(!token.IsCancellationRequested)continue;
        try{process.Kill();}catch(InvalidOperationException){}
        process.WaitForExit();token.ThrowIfCancellationRequested();
      }
      process.WaitForExit();token.ThrowIfCancellationRequested();
      log=lines.ToString();
      if(log.IndexOf("No space left on device",StringComparison.OrdinalIgnoreCase)>=0||log.IndexOf("Disk full",StringComparison.OrdinalIgnoreCase)>=0)
        throw new OpeningMedia.InsufficientStorageException();
      return process.ExitCode;
    }
  }
  static string StreamLine(string report,string type){
    return report.Split('\n').FirstOrDefault(line=>Regex.IsMatch(line,@"^\s*Stream #0:\d+\b.*: "+type+@": ")&&line.IndexOf("(attached pic)",StringComparison.OrdinalIgnoreCase)<0)??"";
  }
  static string Codec(string line,string type){return Regex.Match(line,type+@": ([a-z0-9_]+)",RegexOptions.IgnoreCase).Groups[1].Value.ToLowerInvariant();}
  internal static string Import(string source,string state,string executable,CancellationToken token,IProgress<string> progress){
    source=Path.GetFullPath(source);
    string ext=Path.GetExtension(source),demuxer=OpeningMedia.Demuxer(ext);
    if(demuxer==null)return OpeningMedia.Import(source,state);
    if(!IsExecutable(executable))throw new ArgumentException("此格式需要本机已有的 FFmpeg。请选一个 ffmpeg.exe，或先手动转换为 MP4。");
    var dir=OpeningMedia.EnsureDirectory(state);
    string prefix=Path.Combine(dir,"conversion-"+Guid.NewGuid().ToString("N"));
    string mp4=prefix+".mp4",webm=prefix+".webm",log;
    string input="-hide_banner -nostdin -protocol_whitelist file -f "+demuxer+" -i "+Quoted(source);
    const string map=" -map 0:V:0 -map 0:a:0? -map_metadata -1 -map_chapters -1 ";
    try{
      using(var original=File.OpenRead(source)){
        if(!OpeningMedia.MatchesSource(original,ext))throw new ArgumentException("视频内容与格式不符，或文件不完整。");
        if(progress!=null)progress.Report("正在检查视频编码…");
        Run(executable,input,dir,token,out log); // FFmpeg reports input streams even when no output was requested.
        string video=StreamLine(log,"Video"),codec=Codec(video,"Video"),audio=Codec(StreamLine(log,"Audio"),"Audio");
        if(codec.Length==0)throw new ArgumentException("FFmpeg 无法读取此文件中的视频轨。");
        bool mp4Copy=codec=="h264"&&Regex.IsMatch(video,@"\byuvj?420p\b");
        bool webmCopy=codec=="vp8"||codec=="vp9"||codec=="av1";
        if(mp4Copy||webmCopy){
          bool copyAudio=audio.Length==0||(mp4Copy?audio=="aac":audio=="opus"||audio=="vorbis");
          if(progress!=null)progress.Report(copyAudio?"正在无损换容器…":"正在保留画面并转换音轨…");
          string target=mp4Copy?mp4:webm;
          string audioArgs=copyAudio?"-c:a copy":mp4Copy?"-c:a aac -ac 2 -b:a 160k":"-c:a libopus -ac 2 -b:a 128k";
          if(Run(executable,input+map+"-c:v copy "+audioArgs+(mp4Copy?" -movflags +faststart":"")+" -loglevel error -xerror -y "+Quoted(target),dir,token,out log)==0){
            if(progress!=null)progress.Report("正在保存视频…");
            return OpeningMedia.AdoptConversion(target,state,token);
          }
          if(File.Exists(target))File.Delete(target);
        }
        if(progress!=null)progress.Report("正在转为 MP4…");
        string args=input+map+"-vf pad=ceil(iw/2)*2:ceil(ih/2)*2 -c:v libx264 -preset fast -crf 20 -pix_fmt yuv420p "+(audio=="aac"?"-c:a copy":"-c:a aac -ac 2 -b:a 160k")+" -movflags +faststart -loglevel error -xerror -y "+Quoted(mp4);
        if(Run(executable,args,dir,token,out log)!=0)
          throw new ArgumentException("无法转换此视频。请检查文件是否完整，以及现有 FFmpeg 是否包含 libx264 编码器。");
        if(progress!=null)progress.Report("正在保存视频…");
        return OpeningMedia.AdoptConversion(mp4,state,token);
      }
    }finally{
      if(File.Exists(mp4))File.Delete(mp4);
      if(File.Exists(webm))File.Delete(webm);
    }
  }
}
