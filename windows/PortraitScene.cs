/*
This Source Code Form is subject to the terms of the Mozilla Public
License, v. 2.0. If a copy of the MPL was not distributed with this
file, You can obtain one at https://mozilla.org/MPL/2.0/.
*/
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

internal static class PortraitScene {
  internal static double[] ReadBounds(string path){
    try{
      if(new FileInfo(path).Length>16*1024*1024)return null;
      using(var stream=File.OpenRead(path))
      using(var source=Image.FromStream(stream)){
        if(source.RawFormat.Guid!=ImageFormat.Png.Guid||Math.Max(source.Width,source.Height)>2560)return null;
        return Bounds(source);
      }
    }catch(IOException){return null;}catch(UnauthorizedAccessException){return null;}
     catch(ArgumentException){return null;}catch(ExternalException){return null;}catch(OutOfMemoryException){return null;}
  }

  static double[] Bounds(Image source){
    const int size=64;
    using(var sample=new Bitmap(size,size,PixelFormat.Format32bppArgb)){
      using(var graphics=Graphics.FromImage(sample)){
        graphics.CompositingMode=CompositingMode.SourceCopy;
        graphics.InterpolationMode=InterpolationMode.Bilinear;
        graphics.DrawImage(source,0,0,size,size);
      }
      // Fit mode can leave a transparent margin around a rectangular photograph.
      int left=size,top=size,right=0,bottom=0,opaque=0;
      for(int y=0;y<size;y++)for(int x=0;x<size;x++){
        if(sample.GetPixel(x,y).A<224)continue;
        left=Math.Min(left,x);top=Math.Min(top,y);
        right=Math.Max(right,x+1);bottom=Math.Max(bottom,y+1);
        opaque++;
      }
      int width=right-left,height=bottom-top;
      if(width<5||height<5||opaque*10<width*height*9||
        sample.GetPixel(left+1,top+1).A<224||sample.GetPixel(right-2,top+1).A<224||
        sample.GetPixel(left+1,bottom-2).A<224||sample.GetPixel(right-2,bottom-2).A<224)return null;
      return new[]{left/(double)size,top/(double)size,right/(double)size,bottom/(double)size};
    }
  }
}
