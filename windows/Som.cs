using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace Salto {
    // Poll completed WinMM headers on the media worker. No callback enters WPF.
    sealed class Sound : IDisposable {
        [StructLayout(LayoutKind.Sequential,Pack=2)]
        struct Format {
            public ushort tag,channels;
            public int rate,bytes;
            public ushort align,bits,extra;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Header {
            public IntPtr data;
            public int size,recorded;
            public IntPtr user;
            public int flags,loops;
            public IntPtr next,reserved;
        }
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        struct Caps {
            public ushort maker,product;
            public uint version;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] public string name;
            public uint formats,channels,support;
        }
        const string D="winmm.dll";
        [DllImport(D)] static extern int waveInGetNumDevs();
        [DllImport(D)] static extern int waveOutGetNumDevs();
        [DllImport(D)] static extern int waveInGetDevCapsW(IntPtr id,out Caps caps,int n);
        [DllImport(D)] static extern int waveOutGetDevCapsW(IntPtr id,out Caps caps,int n);
        [DllImport(D)] static extern int waveInOpen(out IntPtr h,int id,ref Format f,IntPtr cb,IntPtr user,int flags);
        [DllImport(D)] static extern int waveOutOpen(out IntPtr h,int id,ref Format f,IntPtr cb,IntPtr user,int flags);
        [DllImport(D)] static extern int waveInPrepareHeader(IntPtr h,IntPtr p,int n);
        [DllImport(D)] static extern int waveOutPrepareHeader(IntPtr h,IntPtr p,int n);
        [DllImport(D)] static extern int waveInUnprepareHeader(IntPtr h,IntPtr p,int n);
        [DllImport(D)] static extern int waveOutUnprepareHeader(IntPtr h,IntPtr p,int n);
        [DllImport(D)] static extern int waveInAddBuffer(IntPtr h,IntPtr p,int n);
        [DllImport(D)] static extern int waveOutWrite(IntPtr h,IntPtr p,int n);
        [DllImport(D)] static extern int waveInStart(IntPtr h);
        [DllImport(D)] static extern int waveInReset(IntPtr h);
        [DllImport(D)] static extern int waveOutReset(IntPtr h);
        [DllImport(D)] static extern int waveInClose(IntPtr h);
        [DllImport(D)] static extern int waveOutClose(IntPtr h);
        static readonly int N=Marshal.SizeOf(typeof(Header));
        readonly Queue<IntPtr> buffers=new Queue<IntPtr>();
        readonly bool input;
        IntPtr h;
        public static string[] Devices(bool mic){
            var names=new List<string>{"Padrão do Windows"};
            int n=mic?waveInGetNumDevs():waveOutGetNumDevs();
            for(int i=0;i<n;i++){
                Caps c; int size=Marshal.SizeOf(typeof(Caps));
                int err=mic?waveInGetDevCapsW((IntPtr)i,out c,size):waveOutGetDevCapsW((IntPtr)i,out c,size);
                names.Add(err==0?c.name:"Indisponível");
            }
            return names.ToArray();
        }
        static void Check(int code){
            if(code!=0)throw new InvalidOperationException("Áudio indisponível. Confira dispositivos e permissão do microfone.");
        }
        public Sound(bool mic,int id,int rate){
            input=mic;
            var f=new Format{tag=1,channels=1,rate=rate,bytes=rate*2,align=2,bits=16};
            IntPtr z=IntPtr.Zero;
            Check(mic?waveInOpen(out h,id,ref f,z,z,0):waveOutOpen(out h,id,ref f,z,z,0));
            try{
                if(mic){
                    for(int i=0;i<6;i++) Add(null,rate/10);
                    Check(waveInStart(h));
                }
            }catch{ Dispose();throw; }
        }
        void Add(byte[] data,int length){
            var p=Marshal.AllocHGlobal(N+length);
            var header=new Header{size=length,data=IntPtr.Add(p,N)};
            Marshal.StructureToPtr(header,p,false);
            if(data!=null) Marshal.Copy(data,0,header.data,length);
            int code=input?waveInPrepareHeader(h,p,N):waveOutPrepareHeader(h,p,N);
            if(code!=0){Marshal.FreeHGlobal(p);Check(code);}
            buffers.Enqueue(p);
            Check(input?waveInAddBuffer(h,p,N):waveOutWrite(h,p,N));
        }
        bool Done(){
            return buffers.Count>0 && (Marshal.ReadInt32(buffers.Peek(),IntPtr.Size*2+8)&1)!=0;
        }
        void Release(){
            var p=buffers.Dequeue();
            if((input?waveInUnprepareHeader(h,p,N):waveOutUnprepareHeader(h,p,N))==0) Marshal.FreeHGlobal(p);
        }
        public byte[] Read(){
            if(!Done())return null;
            var p=buffers.Dequeue();
            var hdr=(Header)Marshal.PtrToStructure(p,typeof(Header));
            var block=new byte[hdr.recorded];
            Marshal.Copy(hdr.data,block,0,block.Length);
            buffers.Enqueue(p);Check(waveInAddBuffer(h,p,N));
            return block;
        }
        public static int Scale(byte[] data,int volume){
            int peak=0;
            for(int i=0;i+1<data.Length;i+=2){
                int sample=BitConverter.ToInt16(data,i)*volume/100;
                peak=Math.Max(peak,Math.Abs(sample));
                data[i]=(byte)sample;data[i+1]=(byte)(sample>>8);
            }
            return Math.Min(100,peak*100/32768);
        }
        public void Play(byte[] data,int volume){
            while(Done())Release();
            if(buffers.Count>=96 || data.Length>480000)throw new InvalidOperationException("Fila de áudio cheia.");
            Scale(data,volume);Add(data,data.Length);
        }
        public void Flush(){
            if(input)waveInReset(h);else waveOutReset(h);
            while(buffers.Count>0)Release();
        }
        public void Dispose(){
            if(h==IntPtr.Zero)return;
            Flush();
            if(input)waveInClose(h);else waveOutClose(h);
            h=IntPtr.Zero;
        }
    }
}
