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
using System.Linq;
using System.Web.Script.Serialization;
class OpeningFeatureTests {
  static void Check(bool value,string message){if(!value)throw new Exception(message);}
  static void CheckPortraitCrop(string state){
    var file=Path.Combine(state,"crop-source.png");
    using(var original=new Bitmap(320,180,PixelFormat.Format32bppArgb)){
      using(var g=Graphics.FromImage(original)){
        g.Clear(Color.Blue);g.FillRectangle(Brushes.Red,0,0,160,180);
      }
      original.Save(file,ImageFormat.Png);
    }
    var source=File.ReadAllBytes(file);
    Check(PortraitScene.ReadBounds(file).SequenceEqual(new[]{0d,0d,1d,1d}),"opaque photo fills the frame");
    using(var image=WallpaperLibrary.Prepare(file)){
      var crop=new PortraitCrop(image.Size);
      using(var fitted=crop.Render(image)){
        Check(Math.Abs((double)fitted.Width/fitted.Height-PortraitCrop.Aspect)<.01,"portrait output uses the display aspect");
        Check(fitted.GetPixel(fitted.Width/4,4).A==0&&fitted.GetPixel(fitted.Width/4,fitted.Height/2).R>240,
          "fitting the image preserves it and adds transparent space");
        var bounds=PortraitScene.ReadBounds(WallpaperLibrary.PathFor(state,WallpaperLibrary.Store(fitted,state)));
        Check(bounds!=null&&bounds[0]==0&&bounds[1]>.18&&bounds[1]<.23&&bounds[2]==1&&bounds[3]>.77&&bounds[3]<.82,
          "scene fade follows the photograph inside transparent padding");
      }
      crop.Reset(true);crop.Pan(4,0);
      using(var left=crop.Render(image)){
        Check(left.GetPixel(left.Width/2,left.Height/2).R>240,"dragging right selects the left part of the image");
        Check(left.GetPixel(left.Width-4,4).A==255,"cover framing does not expose transparent gaps");
      }
      crop.Pan(-8,0);
      using(var right=crop.Render(image)){
        Check(right.GetPixel(right.Width/2,right.Height/2).B>240,"dragging left selects the right part of the image");
      }
      crop.ZoomTo(100,new PointF(PortraitCrop.Aspect/2,.5f));
      using(var zoomed=crop.Render(image)){
        Check(zoomed.Height<image.Height/2,"zoom narrows the crop");
        var name=WallpaperLibrary.Store(zoomed,state);
        using(var saved=new Bitmap(WallpaperLibrary.PathFor(state,name)))
          Check(saved.Size==zoomed.Size&&saved.GetPixel(saved.Width/2,saved.Height/2).B>240,"saved portrait matches the visible crop");
      }
    }
    Check(source.SequenceEqual(File.ReadAllBytes(file)),"cropping left the source image untouched");
    var cutout=Path.Combine(state,"cutout.png");
    using(var image=new Bitmap(120,120,PixelFormat.Format32bppArgb)){
      using(var graphics=Graphics.FromImage(image))graphics.FillEllipse(Brushes.Red,6,0,108,120);
      image.Save(cutout,ImageFormat.Png);
    }
    Check(PortraitScene.ReadBounds(cutout)==null,"transparent cutout keeps the portrait treatment");
  }
  static void Main(string[] args){
    string state=args[0];Directory.CreateDirectory(state);string source=Path.Combine(state,"source.png");
    using(var image=new Bitmap(3200,800)){using(var g=Graphics.FromImage(image))g.Clear(Color.FromArgb(150,80,40,160));image.Save(source,ImageFormat.Png);}
    string name=WallpaperLibrary.Import(source,state),path=WallpaperLibrary.PathFor(state,name);Check(WallpaperLibrary.ValidName(name),"hashed managed name");Check(name==WallpaperLibrary.Import(source,state),"repeat import is deduplicated");
    Check(!WallpaperLibrary.ValidName(name+"\n"),"newline suffix rejected");File.WriteAllText(path,"corrupt");Check(WallpaperLibrary.Import(source,state)==name,"reimport repairs managed resource");
    using(var saved=Image.FromFile(path)){Check(saved.Width==2560&&saved.Height==640,"bounded resolution and preserved aspect");Check(((Bitmap)saved).GetPixel(100,100).A<255,"PNG alpha preserved");}
    using(var thumbnail=WallpaperLibrary.Thumbnail(path))Check(thumbnail.Width==112&&thumbnail.Height==76,"thumbnail dimensions");File.Delete(source);Check(File.Exists(path),"managed copy independent of original");
    Check(!WallpaperLibrary.ValidName("../source.png")&&!WallpaperLibrary.ValidName(null),"invalid paths rejected");
    string invalid=Path.Combine(state,"invalid.png");File.WriteAllText(invalid,"not an image");bool failed=false;int count=Directory.GetFiles(Path.Combine(state,"wallpapers")).Length;try{WallpaperLibrary.Import(invalid,state);}catch{failed=true;}Check(failed&&count==Directory.GetFiles(Path.Combine(state,"wallpapers")).Length,"bad import preserves library");
    var json=new JavaScriptSerializer();var message=json.Deserialize<Dictionary<string,object>>("{\"metrics\":{\"frames\":600,\"p95FrameMs\":17.2,\"secret\":\"never log\",\"slowFrames\":-1}}");var metrics=StartupTrace.FrameMetrics(message);Check(metrics.Count==2&&!metrics.ContainsKey("secret")&&!metrics.ContainsKey("slowFrames"),"metrics whitelist");
    var trace=new StartupTrace(state,"fixture");trace.Write("first-frame");trace.Write("frame-summary",metrics);string[] lines=File.ReadAllLines(Path.Combine(state,"fixture.jsonl"));Check(lines.Length==2,"two JSONL events");var first=json.Deserialize<Dictionary<string,object>>(lines[0]);var second=json.Deserialize<Dictionary<string,object>>(lines[1]);Check((string)first["run"]==(string)second["run"]&&Convert.ToDouble(first["elapsedMs"])<=Convert.ToDouble(second["elapsedMs"]),"correlated monotonic timing");
    Check(!NativeTriggerPolicy.Expired(100)&&!NativeTriggerPolicy.Expired(1499)&&NativeTriggerPolicy.Expired(1500)&&NativeTriggerPolicy.Expired(94000),"late and foreground-delayed candidates expire");
    CheckPortraitCrop(state);
    Console.WriteLine("PASS: managed import, crop fit/drag/zoom/alpha, photo bounds, cutout, source independence and startup checks");
  }
}
