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
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

static class WallpaperLibrary {
  public static bool ValidName(string name){return name!=null&&name.Length==68&&Regex.IsMatch(name,"^[a-f0-9]{64}\\.png$");}
  public static string PathFor(string state,string name){if(!ValidName(name))throw new ArgumentException("自选图片记录无效，请重新选择图片。");return Path.Combine(state,MediaStorage.Images,name);}
  public static string Import(string source,string state){using(var bitmap=Prepare(source))return Store(bitmap,state);}
  internal static Bitmap Prepare(string source){
    var file=new FileInfo(source);if(!file.Exists||file.Length>20*1024*1024)throw new ArgumentException("请选择不超过 20 MB 的 PNG 或 JPG 图片。");
    using(var stream=File.OpenRead(source))using(var image=Image.FromStream(stream,true,true)){
      if((image.RawFormat.Guid!=ImageFormat.Png.Guid&&image.RawFormat.Guid!=ImageFormat.Jpeg.Guid)||(long)image.Width*image.Height>40000000)throw new ArgumentException("请选择不超过 4000 万像素的 PNG 或 JPG 图片。");
      const int orientation=0x112;if(Array.IndexOf(image.PropertyIdList,orientation)>=0){int value=image.GetPropertyItem(orientation).Value[0];var rotations=new[]{RotateFlipType.RotateNoneFlipNone,RotateFlipType.RotateNoneFlipNone,RotateFlipType.RotateNoneFlipX,RotateFlipType.Rotate180FlipNone,RotateFlipType.Rotate180FlipX,RotateFlipType.Rotate90FlipX,RotateFlipType.Rotate90FlipNone,RotateFlipType.Rotate270FlipX,RotateFlipType.Rotate270FlipNone};if(value>=1&&value<=8)image.RotateFlip(rotations[value]);}
      double ratio=Math.Min(1,2560.0/Math.Max(image.Width,image.Height));
      var bitmap=new Bitmap(Math.Max(1,(int)Math.Round(image.Width*ratio)),Math.Max(1,(int)Math.Round(image.Height*ratio)),PixelFormat.Format32bppArgb);
      try{
        using(var graphics=Graphics.FromImage(bitmap)){graphics.CompositingMode=CompositingMode.SourceCopy;graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;graphics.DrawImage(image,new Rectangle(0,0,bitmap.Width,bitmap.Height));}
        return bitmap;
      }catch{bitmap.Dispose();throw;}
    }
  }
  internal static string Store(Bitmap image,string state){
    byte[] bytes;
    using(var output=new MemoryStream()){image.Save(output,ImageFormat.Png);bytes=output.ToArray();}
    if(bytes.Length>16*1024*1024)throw new ArgumentException("图片处理后仍过大，请先降低图片分辨率。");
    string name;using(var hash=SHA256.Create())name=BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","").ToLowerInvariant()+".png";
    string destination=PathFor(state,name);var directory=Path.GetDirectoryName(destination);Directory.CreateDirectory(directory);
    if(!MediaStorage.Plain(state)||!MediaStorage.Plain(directory)||File.Exists(destination)&&!MediaStorage.Plain(destination))
      throw new IOException("图片存储目录不可用。");
    if(!File.Exists(destination)||!bytes.SequenceEqual(File.ReadAllBytes(destination))){var temp=destination+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllBytes(temp,bytes);if(File.Exists(destination))File.Replace(temp,destination,null);else File.Move(temp,destination);}finally{if(File.Exists(temp))File.Delete(temp);}}
    return name;
  }
  public static Image Thumbnail(string path){using(var source=Image.FromFile(path)){var bitmap=new Bitmap(112,76);using(var graphics=Graphics.FromImage(bitmap)){graphics.Clear(Color.FromArgb(247,246,250));graphics.InterpolationMode=InterpolationMode.HighQualityBicubic;double scale=Math.Min(112.0/source.Width,76.0/source.Height);int w=Math.Max(1,(int)(source.Width*scale)),h=Math.Max(1,(int)(source.Height*scale));graphics.DrawImage(source,(112-w)/2,(76-h)/2,w,h);}return bitmap;}}
}
