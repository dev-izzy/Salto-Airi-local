using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Linq;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace Salto {
    sealed class VisualLabel {
        public string Text;
        public Rectangle Area;
        public bool Framed;
        public string Description(){
            return (Framed?"Região com borda • ":"Texto • ")+Salto.Text.Short(Salto.Text.Mask(Text),100);
        }
    }
    sealed partial class Vision {
        OcrEngine reader;
        static bool Edge(Bitmap b,int x,int y,bool vertical){
            Color a=b.GetPixel(x,y), c=b.GetPixel(vertical?x:x+1,vertical?y+1:y);
            return Math.Max(Math.Abs(a.R-c.R),Math.Max(Math.Abs(a.G-c.G),Math.Abs(a.B-c.B)))>32;
        }
        // Locate simple, contrasting control borders around a text line. Never creates a clickable target.
        internal static Rectangle Outline(Bitmap b,Rectangle line){
            int pad=Math.Min(100,line.Height*2+8);
            int top=-1,bottom=-1,left=-1,right=-1;
            for(int d=0;d<=pad;d++){
                foreach(int y in new[]{line.Top-1-d,line.Bottom+d}){
                    if(y<0||y>=b.Height-1)continue;
                    int hits=0;
                    for(int i=1;i<9;i++)if(Edge(b,line.Left+line.Width*i/9,y,true))hits++;
                    if(hits>=7){if(y<line.Top&&top<0)top=y;if(y>=line.Bottom&&bottom<0)bottom=y;}
                }
                if(top>=0&&bottom>=0)break;
            }
            if(top<0||bottom<0)return Rectangle.Empty;
            for(int d=0;d<=pad*3;d++){
                foreach(int x in new[]{line.Left-1-d,line.Right+d}){
                    if(x<0||x>=b.Width-1)continue;
                    int hits=0;
                    for(int i=1;i<9;i++)if(Edge(b,x,top+(bottom-top)*i/9,false))hits++;
                    if(hits>=7){if(x<line.Left&&left<0)left=x;if(x>=line.Right&&right<0)right=x;}
                }
                if(left>=0&&right>=0)break;
            }
            return (left<0||right<0)?Rectangle.Empty:Rectangle.FromLTRB(left,top,right,bottom);
        }
        public List<VisualLabel> Recognize(IntPtr hwnd,Settings settings,Job job){
            var time=Stopwatch.StartNew();
            Grab(hwnd,settings,job);
            if(reader==null)reader=OcrEngine.TryCreateFromUserProfileLanguages();
            if(reader==null)throw new InvalidOperationException("Instale o recurso de OCR do idioma no Windows ou desative OCR nos ajustes.");
            int w=source.Width,h=source.Height;
            if(Math.Max(w,h)>OcrEngine.MaxImageDimension)throw new InvalidOperationException("Reduza a janela para usar OCR.");
            var pixels=new byte[w*h*4];
            var data=source.LockBits(new Rectangle(0,0,w,h),ImageLockMode.ReadOnly,PixelFormat.Format32bppRgb);
            try{Marshal.Copy(data.Scan0,pixels,0,pixels.Length);}
            finally{source.UnlockBits(data);}
            var labels=new List<VisualLabel>();
            using(var writer=new DataWriter()){
                writer.WriteBytes(pixels);
                using(var bitmap=SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(),BitmapPixelFormat.Bgra8,w,h,BitmapAlphaMode.Ignore)){
                    var result=WindowGpu.Finish(reader.RecognizeAsync(bitmap),job);
                    foreach(var line in result.Lines.Take(48)){
                        job.Check();
                        Rectangle bounds=Rectangle.Empty;
                        foreach(var word in line.Words){
                            var box=word.BoundingRect;
                            var r=Rectangle.FromLTRB((int)box.X,(int)box.Y,(int)Math.Ceiling(box.Right),(int)Math.Ceiling(box.Bottom));
                            bounds=bounds.IsEmpty?r:Rectangle.Union(bounds,r);
                        }
                        bounds.Intersect(new Rectangle(0,0,w,h));
                        if(bounds.Width<=0||bounds.Height<=0||String.IsNullOrWhiteSpace(line.Text))continue;
                        var border=Outline(source,bounds);
                        labels.Add(new VisualLabel{Text=line.Text,Area=border.IsEmpty?bounds:border,Framed=!border.IsEmpty});
                    }
                }
            }
            job.Stats.OcrRuns++;
            job.Stats.CaptureMs+=time.ElapsedMilliseconds;
            return labels;
        }
    }
}
