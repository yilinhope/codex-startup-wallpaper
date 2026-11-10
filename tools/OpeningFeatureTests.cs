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
using System.Web.Script.Serialization;
class OpeningFeatureTests {
  static void Check(bool value,string message){if(!value)throw new Exception(message);}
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
    Console.WriteLine("PASS: managed import/dedup/resize/alpha, thumbnail, source independence, invalid import preservation, metric whitelist/JSONL, native startup deadline");
  }
}
