using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Linq;

namespace Salto {
    static class Pointer {
        [StructLayout(LayoutKind.Sequential)] struct Pixel { public int x,y; }
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x,int y);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out Pixel p);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern void mouse_event(uint flags,uint x,uint y,uint data,UIntPtr tag);
        internal static bool Shortcut(string key){
            return new[]{"tab","home","end","pageup","pagedown"}.Contains(key);
        }
        static Point Center(ControlInfo item){
            return new Point(Math.Floor(item.Box.X+item.Box.Width/2),Math.Floor(item.Box.Y+item.Box.Height/2));
        }
        static void Validate(ControlInfo item,Point point){
            if(!item.Valid()||!Automation.Compare(item.Element,AutomationElement.FromPoint(point)))
                throw new InvalidOperationException("Alvo coberto ou movido. Use Ensinar.");
        }
        static void Move(Point point){
            if(!SetCursorPos((int)point.X,(int)point.Y))throw new InvalidOperationException("Movimento recusado.");
            Pixel actual;
            if(!GetCursorPos(out actual)||point.X!=actual.x||point.Y!=actual.y)
                throw new InvalidOperationException("O cursor saiu do alvo.");
        }
        public static void Perform(Decision d,ControlInfo item,ControlInfo dest,Action guard,Job job){
            guard();
            if(new[]{1,2,4,16,17,18,91,92}.Any(key=>GetAsyncKeyState(key)<0))
                throw new InvalidOperationException("Solte os botões e modificadores antes de continuar.");
            if(d.acao=="atalho"){
                if(!Shortcut(d.texto)||!item.Element.Current.HasKeyboardFocus)
                    throw new InvalidOperationException("Atalho ou foco incompatível.");
                byte key=new byte[]{9,36,35,33,34}[Array.IndexOf(new[]{"tab","home","end","pageup","pagedown"},d.texto)];
                guard();
                Native.keybd_event(key,0,0,UIntPtr.Zero);Native.keybd_event(key,0,2,UIntPtr.Zero);return;
            }
            var src=Center(item);
            Validate(item,src);
            if(dest!=null)Validate(dest,Center(dest));
            guard();var active=Native.GetForegroundWindow();Move(src);
            if(d.acao=="mover")return;
            if(d.acao=="arrastar"&&dest==null)throw new InvalidOperationException("Destino ausente.");
            bool right=d.acao=="direito";
            if(!right&&d.acao!="duplo"&&d.acao!="arrastar")throw new InvalidOperationException("Gesto inválido.");
            for(int n=0;n<(d.acao=="duplo"?2:1);n++){
                Validate(item,src);
                Pixel pos;
                if(Native.GetForegroundWindow()!=active||job.Paused||job.Token.IsCancellationRequested||!GetCursorPos(out pos)||pos.x!=src.X||pos.y!=src.Y)
                    throw new InvalidOperationException("Gesto interrompido.");
                mouse_event(right?8u:2u,0,0,0,UIntPtr.Zero);
                try{
                    if(dest!=null){
                        var end=Center(dest);
                        if(job.Paused||job.Token.IsCancellationRequested||Native.GetForegroundWindow()!=active)
                            throw new InvalidOperationException("Gesto interrompido.");
                        Point previous=src;
                        for(int step=1;step<=12;step++){
                            Pixel current;
                            if(job.Token.WaitHandle.WaitOne(12)||job.Paused||Native.GetForegroundWindow()!=active||
                                !GetCursorPos(out current)||current.x!=previous.X||current.y!=previous.Y)
                                throw new InvalidOperationException("Arraste interrompido.");
                            if(step==12)Validate(dest,end);
                            previous=new Point(Math.Round(src.X+(end.X-src.X)*step/12),Math.Round(src.Y+(end.Y-src.Y)*step/12));
                            Move(previous);
                        }
                    }
                }finally{mouse_event(right?16u:4u,0,0,0,UIntPtr.Zero);}
            }
        }
    }
}
