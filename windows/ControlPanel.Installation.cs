/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

partial class ControlPanel {
  static Form InstallationDialog(string initial,string state){
    var dialog=new Form{Text="安装 Codex 开屏",ClientSize=new Size(584,260),
      Font=new Font("Microsoft YaHei UI",9),BackColor=Color.White,ForeColor=UiShape.Ink,
      FormBorderStyle=FormBorderStyle.FixedDialog,StartPosition=FormStartPosition.CenterScreen,
      MaximizeBox=false,MinimizeBox=false};
    var title=new Label{Text="选择程序安装位置",Font=new Font(dialog.Font.FontFamily,16,FontStyle.Bold)};
    Place(dialog,title,24,22,536,34);
    Place(dialog,new Label{Text="程序会保存到这个目录。开机自启、图标绑定和后续更新都会使用它。"},24,67,536,42);
    var path=new TextBox{ReadOnly=true,Text=initial,Name="InstallationPath",AccessibleName="程序安装目录"};
    Place(dialog,path,24,121,410,28);
    var browse=Command(dialog,"选择目录…",446,115,114);
    var detail=new Label{Text="图片和视频的存储位置可在打开设置后单独选择。",ForeColor=UiShape.Muted};
    Place(dialog,detail,24,161,536,30);
    var cancel=Command(dialog,"取消",320,203,112);
    var install=Command(dialog,"安装并打开",444,203,116,true);
    cancel.DialogResult=DialogResult.Cancel;dialog.CancelButton=cancel;dialog.AcceptButton=install;
    browse.Click+=(s,e)=>{
      using(var picker=new FolderBrowserDialog{Description="选择 Codex 开屏的程序安装目录",ShowNewFolderButton=true,
        SelectedPath=Directory.Exists(path.Text)?path.Text:Path.GetDirectoryName(path.Text)})
        if(picker.ShowDialog(dialog)==DialogResult.OK)path.Text=picker.SelectedPath;
    };
    install.Click+=(s,e)=>{
      try{path.Text=InstallationLocation.Validate(path.Text,state);dialog.DialogResult=DialogResult.OK;}
      catch(Exception ex){MessageBox.Show(dialog,ex.Message,"无法使用这个目录",MessageBoxButtons.OK,MessageBoxIcon.Information);}
    };
    return dialog;
  }
  static string ChooseInstallationDirectory(){
    using(var dialog=InstallationDialog(InstallRoot,StateRoot)){
      if(dialog.ShowDialog()!=DialogResult.OK)throw new OperationCanceledException();
      return dialog.Controls["InstallationPath"].Text;
    }
  }
}
