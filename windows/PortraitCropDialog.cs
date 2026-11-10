/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed class PortraitCropDialog : Form {
  readonly Bitmap source;
  readonly PortraitCrop crop;
  readonly CropPreview preview;
  readonly TrackBar zoom=new TrackBar{Minimum=0,Maximum=100,SmallChange=1,LargeChange=8,TickStyle=TickStyle.None,
    Dock=DockStyle.Fill,AutoSize=false,Height=30,AccessibleName="图片缩放"};
  readonly Label value=new Label{AutoSize=false,Width=65,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleRight};

  internal PortraitCropDialog(Bitmap image,Font font){
    source=image;crop=new PortraitCrop(image.Size);
    Text="裁剪档案版形象";Name="PortraitCropDialog";ClientSize=new Size(616,554);Font=font;
    AutoScaleMode=AutoScaleMode.Font;StartPosition=FormStartPosition.CenterParent;FormBorderStyle=FormBorderStyle.FixedDialog;
    MaximizeBox=false;MinimizeBox=false;ShowInTaskbar=false;BackColor=Color.White;ForeColor=UiShape.Ink;

    var body=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,Padding=new Padding(20,16,20,14)};
    body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
    body.RowStyles.Add(new RowStyle(SizeType.AutoSize));body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
    body.RowStyles.Add(new RowStyle(SizeType.Percent,100));body.RowStyles.Add(new RowStyle(SizeType.AutoSize));body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
    var heading=new Label{Text="调整形象构图",AutoSize=true,Font=new Font(font.FontFamily,14,FontStyle.Bold),Margin=new Padding(0,0,0,6)};
    var hint=new Label{Text="拖动图片调整位置，用滚轮或滑块缩放。框内是保留的画面。",AutoSize=true,ForeColor=UiShape.Muted,Margin=new Padding(0,0,0,12)};
    preview=new CropPreview(image,crop){Dock=DockStyle.Fill,Margin=new Padding(0,0,0,10)};
    body.Controls.Add(heading,0,0);body.Controls.Add(hint,0,1);body.Controls.Add(preview,0,2);

    var scale=new TableLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,ColumnCount=3,Margin=new Padding(0,0,0,8)};
    scale.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));scale.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
    scale.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
    var scaleLabel=new Label{Text="缩放",AutoSize=true,Anchor=AnchorStyles.Left,Margin=new Padding(0,0,8,0)};
    scale.Controls.Add(scaleLabel,0,0);scale.Controls.Add(zoom,1,0);scale.Controls.Add(value,2,0);body.Controls.Add(scale,0,3);
    var actions=new TableLayoutPanel{AutoSize=true,Dock=DockStyle.Fill,ColumnCount=3,Margin=Padding.Empty};
    actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
    actions.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
    var presets=new FlowLayoutPanel{AutoSize=true,WrapContents=false,Margin=Padding.Empty};
    var confirm=new FlowLayoutPanel{AutoSize=true,WrapContents=false,Margin=Padding.Empty};
    var fit=Button("适应画框",false,99);var fill=Button("填满画框",false,99);
    var cancel=Button("取消",false,78);var use=Button("使用裁剪",true,108);
    presets.Controls.Add(fit);presets.Controls.Add(fill);confirm.Controls.Add(cancel);confirm.Controls.Add(use);
    actions.Controls.Add(presets,0,0);actions.Controls.Add(confirm,2,0);body.Controls.Add(actions,0,4);
    Controls.Add(body);

    cancel.DialogResult=DialogResult.Cancel;use.DialogResult=DialogResult.OK;CancelButton=cancel;AcceptButton=use;
    fit.Click+=(s,e)=>{crop.Reset(false);RefreshPreview();};
    fill.Click+=(s,e)=>{crop.Reset(true);RefreshPreview();};
    zoom.ValueChanged+=(s,e)=>{crop.ZoomTo(zoom.Value,new PointF(PortraitCrop.Aspect/2,.5f));RefreshPreview();};
    preview.ZoomChanged+=(s,e)=>RefreshPreview();
    Shown+=(s,e)=>{
      var area=Screen.FromControl(this).WorkingArea;
      Size=new Size(Math.Min(Width,area.Width-16),Math.Min(Height,area.Height-16));
      Location=new Point(Math.Max(area.Left+8,Math.Min(Left,area.Right-Width-8)),
        Math.Max(area.Top+8,Math.Min(Top,area.Bottom-Height-8)));
      preview.Focus();
    };
    RefreshPreview();
  }
  static ActionButton Button(string text,bool primary,int width){
    return new ActionButton{Text=text,Primary=primary,Size=new Size(width,38),BackColor=Color.White,Margin=new Padding(0,0,6,0)};
  }
  void RefreshPreview(){
    if(zoom.Value!=crop.ZoomStep)zoom.Value=crop.ZoomStep;
    value.Text=crop.ZoomPercent+"%";
    preview.Invalidate();
  }
  internal Bitmap RenderCrop(){return crop.Render(source);}

  sealed class CropPreview : Control {
    readonly Image image;
    readonly PortraitCrop crop;
    Point last;
    bool dragging;
    internal event EventHandler ZoomChanged;
    internal CropPreview(Image image,PortraitCrop crop){
      this.image=image;this.crop=crop;TabStop=true;Cursor=Cursors.SizeAll;
      AccessibleName="裁剪画框";AccessibleDescription="拖动图片或按方向键移动，可用滚轮缩放。";
      SetStyle(ControlStyles.Selectable|ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
    }
    RectangleF Frame {
      get{
        float h=Math.Max(0,Math.Min(ClientSize.Height-24,(ClientSize.Width-24)/PortraitCrop.Aspect));
        float w=h*PortraitCrop.Aspect;
        return new RectangleF((ClientSize.Width-w)/2,(ClientSize.Height-h)/2,w,h);
      }
    }
    protected override void OnPaint(PaintEventArgs e){
      var frame=Frame;var g=e.Graphics;
      g.Clear(UiShape.Rail);
      if(frame.Height<1)return;
      var state=g.Save();g.SetClip(frame);
      using(var paper=new SolidBrush(Color.White))g.FillRectangle(paper,frame);
      using(var tile=new SolidBrush(UiShape.Border))
        for(int y=0;y*12<frame.Height;y++)for(int x=y%2;x*12<frame.Width;x+=2)
          g.FillRectangle(tile,frame.X+x*12,frame.Y+y*12,12,12);
      g.Restore(state);
      g.InterpolationMode=InterpolationMode.HighQualityBicubic;
      g.DrawImage(image,crop.ImageBounds(frame),new RectangleF(0,0,image.Width,image.Height),GraphicsUnit.Pixel);
      using(var outside=new Region(ClientRectangle))using(var shade=new SolidBrush(Color.FromArgb(136,UiShape.Ink))){
        outside.Exclude(frame);g.FillRegion(shade,outside);
      }
      using(var grid=new Pen(Color.FromArgb(110,UiShape.Accent)))
        for(int i=1;i<=2;i++){
          float x=frame.Left+frame.Width*i/3,y=frame.Top+frame.Height*i/3;
          g.DrawLine(grid,x,frame.Top,x,frame.Bottom);g.DrawLine(grid,frame.Left,y,frame.Right,y);
        }
      using(var edge=new Pen(Focused?UiShape.AccentDark:UiShape.Accent,Focused?2:1))g.DrawRectangle(edge,frame.X,frame.Y,frame.Width,frame.Height);
    }
    protected override void OnMouseDown(MouseEventArgs e){
      base.OnMouseDown(e);if(e.Button!=MouseButtons.Left)return;Focus();last=e.Location;dragging=true;Capture=true;
    }
    protected override void OnMouseMove(MouseEventArgs e){
      base.OnMouseMove(e);
      float h=Frame.Height;if(!dragging||h<1)return;
      crop.Pan((e.X-last.X)/h,(e.Y-last.Y)/h);last=e.Location;Invalidate();
    }
    protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);if(e.Button==MouseButtons.Left){dragging=false;Capture=false;}}
    protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture)dragging=false;}
    protected override void OnMouseWheel(MouseEventArgs e){
      base.OnMouseWheel(e);var frame=Frame;if(frame.Height<1)return;
      var anchor=frame.Contains(e.Location)?new PointF((e.X-frame.X)/frame.Height,(e.Y-frame.Y)/frame.Height):new PointF(PortraitCrop.Aspect/2,.5f);
      crop.ZoomTo(crop.ZoomStep+Math.Sign(e.Delta)*4,anchor);
      if(ZoomChanged!=null)ZoomChanged(this,EventArgs.Empty);
    }
    protected override bool IsInputKey(Keys key){var code=key&Keys.KeyCode;return code==Keys.Left||code==Keys.Right||code==Keys.Up||code==Keys.Down||base.IsInputKey(key);}
    protected override void OnKeyDown(KeyEventArgs e){
      base.OnKeyDown(e);float step=e.Shift ? .05f : .015f;
      switch(e.KeyCode){
        case Keys.Left:crop.Pan(-step,0);break;
        case Keys.Right:crop.Pan(step,0);break;
        case Keys.Up:crop.Pan(0,-step);break;
        case Keys.Down:crop.Pan(0,step);break;
        default:return;
      }
      e.Handled=true;Invalidate();
    }
    protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
    protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
  }
}
