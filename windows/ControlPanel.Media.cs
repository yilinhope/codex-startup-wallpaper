/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

partial class ControlPanel {
  bool changingMedia,updating;
  static bool MediaDirectoryConfirmed(){return MediaStorage.Normalize(ReadSettings().MediaDirectory)!=null;}
  static bool ManagedVideoExists(string file){
    return OpeningMedia.Exists(MediaStorage.Read(StateRoot).FindRoot(MediaStorage.Videos,file),file);
  }
  static string ManagedImagePath(string file){
    return WallpaperLibrary.PathFor(MediaStorage.Read(StateRoot).FindRoot(MediaStorage.Images,file),file);
  }

  async Task<bool> ChooseMediaDirectory(bool first){
    if(changingMedia||updating)return false;
    var old=MediaStorage.Read(StateRoot);
    string destination;bool move;
    using(var dialog=new Form{Text=first?"选择素材存储位置":"更改素材存储位置",ClientSize=new Size(580,228),
      Font=Font,FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterParent,
      MaximizeBox=false,MinimizeBox=false,ShowInTaskbar=false,BackColor=Color.White}){
      Copy(dialog,first?"选择素材存储位置":"更改素材存储位置",22,20,535,24,12,true);
      Copy(dialog,first?"导入的图片和视频会存到这里。默认在本次打开的 EXE 旁边。":
        "新导入的素材会存到这里。已有素材也可以一起迁移。",22,51,535,30,9,false,true);
      var path=new TextBox{ReadOnly=true,AccessibleName="素材目录",
        Text=first?MediaStorage.DefaultFor(Assembly.GetExecutingAssembly().Location):old.Current};
      Place(dialog,path,22,85,418,30);
      var browse=Command(dialog,"浏览…",450,78,107);
      browse.Click+=(s,e)=>{
        using(var picker=new FolderBrowserDialog{Description="选择保存图片和视频的文件夹",ShowNewFolderButton=true,
          SelectedPath=Directory.Exists(path.Text)?path.Text:Path.GetDirectoryName(path.Text)}){
          if(picker.ShowDialog(dialog)==DialogResult.OK)path.Text=picker.SelectedPath;
        }
      };
      var migrate=new CheckBox{Text="迁移已有素材到新位置",AutoSize=true,Enabled=old.HasFiles()};
      Place(dialog,migrate,22,124,420,24);
      Copy(dialog,"不勾选时，已有素材继续从原目录读取。",23,151,535,23,9,false,true);
      var later=Command(dialog,first?"稍后":"取消",319,181,105);
      var confirm=Command(dialog,first?"使用此位置":"确认更改",436,181,121,true);
      later.DialogResult=DialogResult.Cancel;confirm.DialogResult=DialogResult.OK;
      dialog.CancelButton=later;dialog.AcceptButton=confirm;
      if(dialog.ShowDialog(this)!=DialogResult.OK)return false;
      destination=path.Text;move=migrate.Checked;
    }
    changingMedia=true;notice.Text=move?"正在复制并校验素材，请稍候…":"正在检查新目录…";
    FormClosingEventHandler wait=(s,e)=>{if(e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
    FormClosing+=wait;
    try{
      var result=await Task.Run(()=>old.Change(destination,move,CancellationToken.None,(dir,previous)=>{
        var settings=ReadSettings();settings.MediaDirectory=dir;settings.PreviousMediaDirectories=previous;WriteSettings(settings);
      }));
      if(IsDisposed)return false;
      notice.Text=move?"已切换目录，迁移 "+result.Moved+" 个文件。"+(result.Kept>0?" "+result.Kept+" 个原副本已保留。":""):"素材目录已保存。";
      if(move&&ReadSettings().Enabled){
        try{StopObserver();StartObserver(true);}catch{notice.Text="素材目录已保存。请重新保存设置以刷新后台监听。";}
      }
      return true;
    }catch(Exception ex){
      if(!IsDisposed){
        notice.Text="素材目录未更改。";
        MessageBox.Show(this,ex.Message,"无法更改素材目录",MessageBoxButtons.OK,MessageBoxIcon.Information);
      }
      return false;
    }finally{FormClosing-=wait;changingMedia=false;}
  }
}
