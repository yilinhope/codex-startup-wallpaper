/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class ControlPanel {
  void BuildAboutPage(Panel view,bool updated,Func<bool> importing){
    var current=Assembly.GetExecutingAssembly().GetName().Version;
    var version=new Version(current.Major,current.Minor,current.Build);
    var page=Page(view,"关于","Codex Opening · Windows 版 Codex 的开屏与聊天区壁纸工具。",477);
    Copy(page,"当前版本 · "+(LiteEdition?"轻量版":"内置素材版"),31,139,300,24,10,true);
    var number=Copy(page,"v"+version,390,135,184,31,13,true);
    number.Name="AboutVersion";number.TextAlign=System.Drawing.ContentAlignment.TopRight;
    Copy(page,"独立项目，与 OpenAI 无隶属关系。",31,174,545,26,9,false,true);
    var home=Command(page,"GitHub 项目",31,208,132);
    var releases=Command(page,"发布记录",175,208,132);
    var notices=Command(page,"许可说明",319,208,132);
    Rule(page,30,266,548);
    Copy(page,"软件更新",31,285,545,24,10,true);
    Copy(page,"从 GitHub 检查正式版，无需登录。",31,313,545,26,9,false,true);
    var status=Copy(page,updated?"已更新到 v"+version+"。":"点击检查，查看是否有新版。",31,350,543,48,9,false,true);
    status.Name="UpdateStatus";
    var check=Command(page,"检查更新",31,407,132);check.Name="CheckForUpdate";
    var install=Command(page,"下载更新",175,407,147,true);install.Name="InstallUpdate";
    AppUpdate.Release release=null;
    CancellationTokenSource work=null;
    bool downloaded=false,handoff=false,closeWhenDone=false;

    Action refresh=()=>{
      check.Enabled=work==null;
      install.Enabled=work==null&&release!=null;
      install.Text=downloaded?"安装并重新打开":release!=null&&release.Installer==null?"打开发布页":"下载更新";
    };
    Action<string> open=url=>{
      try{using(var browser=Process.Start(new ProcessStartInfo(url){UseShellExecute=true})){}}
      catch{status.Text="无法打开浏览器，请手动访问 "+url;}
    };
    home.Click+=(s,e)=>open(AppUpdate.Home);
    releases.Click+=(s,e)=>open(AppUpdate.Releases);
    notices.Click+=(s,e)=>{
      try{
        string text=File.ReadAllText(Path.Combine(payloadRoot,"THIRD_PARTY_NOTICES.md"));
        using(var dialog=new Form{Text="许可说明",ClientSize=new System.Drawing.Size(640,430),Font=Font,
          StartPosition=FormStartPosition.CenterParent,MinimizeBox=false,ShowInTaskbar=false}){
          dialog.Controls.Add(new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,
            Dock=DockStyle.Fill,Text=text,AccessibleName="许可说明正文"});
          dialog.ShowDialog(this);
        }
      }catch(IOException){status.Text="未能读取此版本的许可说明。";}
       catch(UnauthorizedAccessException){status.Text="未能读取此版本的许可说明。";}
    };
    Func<Func<CancellationToken,Task>,Task> run=async action=>{
      updating=true;work=new CancellationTokenSource();refresh();
      try{await action(work.Token);}
      catch(OperationCanceledException){}
      catch(Exception ex){if(!IsDisposed)status.Text=UpdateError(ex);}
      finally{
        work.Dispose();work=null;updating=false;
        if(!IsDisposed){if(closeWhenDone)Close();else refresh();}
      }
    };
    check.Click+=async(s,e)=>{if(changingMedia)return;await run(async token=>{
      if(downloaded)AppUpdate.DiscardInstaller(StateRoot);
      release=null;downloaded=false;status.Text="正在检查 GitHub 正式版…";
      var latest=await Task.Run(()=>AppUpdate.Check(version,token,LiteEdition),token);
      if(IsDisposed||token.IsCancellationRequested)return;
      if(latest==null){status.Text="仓库还没有正式发布版。可打开发布记录查看预览版。";return;}
      if(latest.Version<=version){status.Text="没有可用更新。GitHub 最新正式版：v"+latest.Version+"。";return;}
      release=latest;
      status.Text="发现正式版 v"+latest.Version+(latest.Installer==null?"，请打开发布页下载。":"，可以下载更新。");
    });};
    install.Click+=async(s,e)=>{
      if(release==null||work!=null||changingMedia)return;
      if(release.Installer==null){open(AppUpdate.ReleasePage(release.tag_name));return;}
      if(!downloaded){
        await run(async token=>{
          status.Text="正在下载并校验 v"+release.Version+"…";
          await Task.Run(()=>AppUpdate.Download(release,StateRoot,token),token);
          downloaded=true;
          if(!IsDisposed)status.Text="校验通过。安装会重新打开设置，请先保存尚未保存的更改。";
        });
        return;
      }
      if(importing()){status.Text="请先完成素材操作，再安装更新。";return;}
      if(AppUpdate.IsArchive(release)&&!MediaDirectoryConfirmed()){
        status.Text="请先在「启动与维护」选择素材目录，再安装素材版更新。";return;
      }
      await run(async token=>{
        status.Text="正在准备安装 v"+release.Version+"…";
        try{
          var file=AppUpdate.InstallerPath(StateRoot,release);
          var mediaRoot=MediaStorage.Read(StateRoot).Current;
          await Task.Run(()=>AppUpdate.PrepareInstaller(file,release,mediaRoot,token,entry=>StartUpdateChild(entry,"--apply-update",true)),token);
          handoff=true;closeWhenDone=true;
        }catch{downloaded=false;AppUpdate.DiscardInstaller(StateRoot);throw;}
      });
    };
    FormClosing+=(s,e)=>{
      if(work==null)return;
      work.Cancel();
      if(e.CloseReason==CloseReason.UserClosing){e.Cancel=true;closeWhenDone=true;}
    };
    FormClosed+=(s,e)=>{if(!handoff&&downloaded)AppUpdate.DiscardInstaller(StateRoot);};
    refresh();
  }
  static string UpdateError(Exception ex){
    if(ex is InvalidOperationException||ex is System.IO.InvalidDataException||ex is TimeoutException)return ex.Message;
    return "未能完成更新。可重试，或从 GitHub 发布页下载新版。";
  }
}
