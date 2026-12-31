using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace Salto {
    static class ActivitySensor {
        [StructLayout(LayoutKind.Sequential)]
        struct Device { public ushort page,usage; public uint flags; public IntPtr target; }
        [DllImport("user32.dll",SetLastError=true)]
        static extern bool RegisterRawInputDevices([In]Device[] list,uint count,uint size);
        public static bool Listen(IntPtr hwnd){
            uint flags=hwnd==IntPtr.Zero?1u:0x100u;
            var list=new[]{new Device{page=1,usage=2,flags=flags,target=hwnd},
                           new Device{page=1,usage=6,flags=flags,target=hwnd}};
            return RegisterRawInputDevices(list,2,(uint)Marshal.SizeOf(typeof(Device)));
        }
        // Only the notification matters. Never read keys, coordinates or message payloads.
        public static bool Observe(Job job,bool prompt){
            if(job==null||!job.MonitorInput||prompt||job.Paused||job.Token.IsCancellationRequested)return false;
            job.Pause(true);
            job.Set(Phase.PAUSED);
            return true;
        }
    }
    partial class Job {
        public volatile bool MonitorInput;
        public Func<string,bool,int> Authorize;
        CancellationTokenSource thinking;
        internal CancellationTokenSource BeginThinking(){
            var active=CancellationTokenSource.CreateLinkedTokenSource(Token);
            Interlocked.Exchange(ref thinking,active);
            if(Paused)active.Cancel();
            return active;
        }
        internal void EndThinking(CancellationTokenSource active){
            Interlocked.CompareExchange(ref thinking,null,active);
            active.Dispose();
        }
        void CancelThinking(){
            var current=Volatile.Read(ref thinking);
            if(current!=null)try{current.Cancel();}catch(ObjectDisposedException){}
        }
    }
}
