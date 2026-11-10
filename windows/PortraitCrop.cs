/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;

internal sealed class PortraitCrop {
  // The widescreen dossier displays the image in 51% of a 16:9 frame by 84% of its height.
  internal const float Aspect=27f/25f;
  readonly int width,height;
  readonly double fit,cover,maximum;
  double scale;
  PointF center;
  internal int ZoomStep {get{return (int)Math.Round(100*Math.Log(scale/fit)/Math.Log(maximum/fit));}}
  internal int ZoomPercent {get{return (int)Math.Round(100*scale/fit);}}

  internal PortraitCrop(Size image){
    if(image.Width<=0||image.Height<=0)throw new ArgumentException("图片尺寸无效。");
    width=image.Width;height=image.Height;
    fit=Math.Min((double)Aspect/width,1d/height);
    cover=Math.Max((double)Aspect/width,1d/height);
    maximum=cover*4;
    Reset(false);
  }
  internal void Reset(bool fill){
    scale=fill?cover:fit;
    center=new PointF(Aspect/2,.5f);
  }
  static float ClampCenter(float value,float extent,float frame){
    var half=extent/2;
    return Math.Max(Math.Min(half,frame-half),Math.Min(Math.Max(half,frame-half),value));
  }
  void Position(float x,float y){
    center=new PointF(ClampCenter(x,(float)(width*scale),Aspect),ClampCenter(y,(float)(height*scale),1));
  }
  internal void Pan(float dx,float dy){Position(center.X+dx,center.Y+dy);}
  internal void ZoomTo(int step,PointF anchor){
    step=Math.Max(0,Math.Min(100,step));
    if(step==ZoomStep)return;
    double next=fit*Math.Pow(maximum/fit,step/100d),ratio=next/scale;
    scale=next;
    Position((float)(anchor.X+(center.X-anchor.X)*ratio),(float)(anchor.Y+(center.Y-anchor.Y)*ratio));
  }
  internal RectangleF ImageBounds(RectangleF frame){
    float w=(float)(width*scale*frame.Height),h=(float)(height*scale*frame.Height);
    return new RectangleF(frame.X+center.X*frame.Height-w/2,frame.Y+center.Y*frame.Height-h/2,w,h);
  }
  internal Bitmap Render(Image image){
    int h=(int)Math.Max(1,Math.Min(1500,Math.Round(1/scale)));
    int w=(int)Math.Max(1,Math.Round(h*Aspect));
    var result=new Bitmap(w,h,PixelFormat.Format32bppArgb);
    try{
      using(var graphics=Graphics.FromImage(result)){
        graphics.Clear(Color.Transparent);
        graphics.CompositingMode=CompositingMode.SourceCopy;
        graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;
        graphics.DrawImage(image,ImageBounds(new RectangleF(0,0,w,h)),new RectangleF(0,0,width,height),GraphicsUnit.Pixel);
      }
      return result;
    }catch{result.Dispose();throw;}
  }
}
