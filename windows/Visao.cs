using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Linq;

namespace Salto {
    sealed partial class Vision : IDisposable {
        [StructLayout(LayoutKind.Sequential)] struct Bounds { public int x,y,w,h; }
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h,out Bounds b);
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h,IntPtr dc,uint flags);
        [DllImport("user32.dll")] static extern bool GetWindowDisplayAffinity(IntPtr h,out uint affinity);
        Bitmap source,small;
        readonly WindowGpu gpu=new WindowGpu();
        byte[] previous;
        static readonly ImageCodecInfo jpeg=ImageCodecInfo.GetImageEncoders().First(c=>c.MimeType=="image/jpeg");
        static void Resize(ref Bitmap b,int w,int h){
            if(b!=null&&b.Width==w&&b.Height==h)return;
            if(b!=null)b.Dispose();
            b=new Bitmap(w,h,PixelFormat.Format32bppRgb);
        }
        public bool Changed(Bitmap b){
            byte[] sample=new byte[128*80];
            int diff=0,min=255,max=0;
            for(int i=0;i<sample.Length;i++){
                Color c=b.GetPixel((i%128)*b.Width/128,(i/128)*b.Height/80);
                int y=(c.R*3+c.G*6+c.B)/10;
                min=Math.Min(y,min);max=Math.Max(y,max);
                sample[i]=(byte)y;
                if(previous==null||Math.Abs(previous[i]-y)>9) diff++;
            }
            if(max-min<3)throw new InvalidOperationException("Janela vazia ou captura bloqueada. Use somente acessibilidade.");
            if(diff==0)return false;
            previous=sample;return true;
        }
        void Grab(IntPtr hwnd,Settings cfg,Job job){
            Bounds b;uint affinity;
            job.Check();
            if(!GetClientRect(hwnd,out b)||b.w<16||b.h<16||(long)b.w*b.h>10000000||
                (GetWindowDisplayAffinity(hwnd,out affinity)&&affinity!=0))
                throw new InvalidOperationException("Captura indisponível. Use os controles acessíveis.");
            Resize(ref source,b.w,b.h);
            if(!cfg.LegacyCapture){
                try{gpu.Copy(hwnd,source,job);}
                catch(UnauthorizedAccessException){throw new InvalidOperationException("O Windows negou a captura de imagem. Confira as permissões ou desative imagem e OCR nos ajustes.");}
                job.Stats.GpuFrames++;
            }else using(var g=Graphics.FromImage(source)){
                g.Clear(Color.Black);
                var dc=g.GetHdc();
                try{if(!PrintWindow(hwnd,dc,1))throw new InvalidOperationException("Captura negada. Use somente acessibilidade.");}
                finally{g.ReleaseHdc(dc);}
            }
            job.Check();
            job.Stats.Frames++;
        }
        public string Capture(IntPtr hwnd,Settings cfg,Job job,bool skipUnchanged=true){
            var watch=Stopwatch.StartNew();
            Grab(hwnd,cfg,job);
            double ratio=Math.Min(1.0,(cfg.Economy?640:cfg.Vision)/(double)Math.Max(source.Width,source.Height));
            Resize(ref small,Math.Max(1,(int)(ratio*source.Width)),Math.Max(1,(int)(ratio*source.Height)));
            using(var g=Graphics.FromImage(small))g.DrawImage(source,0,0,small.Width,small.Height);
            try{
                if(!Changed(small)&&skipUnchanged)return null;
                using(var ms=new MemoryStream())
                using(var options=new EncoderParameters(1)){
                    options.Param[0]=new EncoderParameter(Encoder.Quality,cfg.Economy?50L:73L);
                    small.Save(ms,jpeg,options);
                    return Convert.ToBase64String(ms.GetBuffer(),0,(int)ms.Length);
                }
            }finally{job.Stats.CaptureMs+=watch.ElapsedMilliseconds;}
        }
        public void Dispose(){gpu.Dispose();if(source!=null)source.Dispose();if(small!=null)small.Dispose();}
    }
}
