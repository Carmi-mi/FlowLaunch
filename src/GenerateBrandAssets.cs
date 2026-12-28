using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
internal static class GenerateBrandAssets {
 static void Main(string[] args) {
  Directory.CreateDirectory(args[0]);
  using(var image=new Bitmap(256,256,PixelFormat.Format32bppArgb))using(var g=Graphics.FromImage(image)) {
   g.Clear(Color.Transparent);g.SmoothingMode=SmoothingMode.AntiAlias;
   using(var teal=new Pen(Color.FromArgb(22,140,152),10))using(var orange=new Pen(Color.FromArgb(233,129,57),10)) {
    teal.LineJoin=orange.LineJoin=LineJoin.Round;teal.StartCap=teal.EndCap=orange.StartCap=orange.EndCap=LineCap.Round;
    g.DrawLines(teal,new[]{new Point(113,43),new Point(53,63),new Point(53,194),new Point(113,214),new Point(113,43)});
    g.DrawLines(teal,new[]{new Point(139,60),new Point(160,65),new Point(160,104)});
    g.DrawLines(teal,new[]{new Point(160,156),new Point(160,193),new Point(139,199)});
    g.DrawLine(teal,88,130,89,130);
    g.DrawLine(orange,130,130,217,130);g.DrawLines(orange,new[]{new Point(192,105),new Point(217,130),new Point(192,155)});
   }
   image.Save(Path.Combine(args[0],"flow-mark.png"),ImageFormat.Png);
  }
 }
}