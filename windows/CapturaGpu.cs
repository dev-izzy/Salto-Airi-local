using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Diagnostics;
using Windows.Foundation;
using Point=System.Drawing.Point;
using Windows.Graphics.Capture;
using Windows.Storage.Streams;
using System.Threading.Tasks;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;

namespace Salto {
    // Desktop WinRT interop: bind only to a confirmed top-level HWND.
    sealed class WindowGpu : IDisposable {
        [ComImport, Guid("3628e81b-3cac-4c60-b7f4-23ce0e0c3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ItemInterop {
            [PreserveSig] int CreateForWindow(IntPtr hwnd,ref Guid iid,out IntPtr item);
        }
        [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(IntPtr adapter,int driver,IntPtr software,
            uint flags,IntPtr levels,int count,int sdk,out IntPtr device,out int level,out IntPtr context);
        [DllImport("d3d11.dll")] static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgi,out IntPtr wrapped);
        [StructLayout(LayoutKind.Sequential)] struct Box { public int left,top,right,bottom; }
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr w,int key,out Box rc,int size);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr w,out Box rc);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr w,ref Point pt);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr w,out Box rect);

        // The Framework compiler references the installed split WinMD files.
        internal static T Finish<T>(IAsyncOperation<T> op,Job job){
            var result=new TaskCompletionSource<T>();
            op.Completed=delegate(IAsyncOperation<T> done,AsyncStatus status){
                try{result.TrySetResult(done.GetResults());}
                catch(Exception ex){result.TrySetException(ex);}
            };
            using(job.Token.Register(()=>op.Cancel()))return result.Task.GetAwaiter().GetResult();
        }
        static IDirect3DDevice Hardware(){
            IntPtr raw=IntPtr.Zero,ctx=IntPtr.Zero,dxgi=IntPtr.Zero,wrap=IntPtr.Zero;
            try{
                int level;
                Marshal.ThrowExceptionForHR(D3D11CreateDevice(IntPtr.Zero,1,IntPtr.Zero,32,IntPtr.Zero,0,7,out raw,out level,out ctx));
                var id=new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c");
                Marshal.ThrowExceptionForHR(Marshal.QueryInterface(raw,ref id,out dxgi));
                Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi,out wrap));
                return (IDirect3DDevice)Marshal.GetObjectForIUnknown(wrap);
            }finally{
                foreach(IntPtr p in new[]{wrap,dxgi,ctx,raw})if(p!=IntPtr.Zero)Marshal.Release(p);
            }
        }
        static GraphicsCaptureItem Bind(IntPtr hwnd){
            var factory=(ItemInterop)WindowsRuntimeMarshal.GetActivationFactory(typeof(GraphicsCaptureItem));
            var id=new Guid("79c3f95b-31f7-4ec2-a464-632ef5d30760");
            IntPtr p;
            Marshal.ThrowExceptionForHR(factory.CreateForWindow(hwnd,ref id,out p));
            try{return (GraphicsCaptureItem)Marshal.GetObjectForIUnknown(p);}
            finally{Marshal.Release(p);}
        }
        static Point Offset(IntPtr hwnd,Bitmap client,int width,int height){
            Point origin=new Point();
            Box frame,area;
            if(!GetClientRect(hwnd,out area)||area.right!=client.Width||area.bottom!=client.Height||!ClientToScreen(hwnd,ref origin))
                throw new InvalidOperationException("A janela mudou de tamanho.");
            if(DwmGetWindowAttribute(hwnd,9,out frame,16)!=0||frame.right-frame.left!=width||frame.bottom-frame.top!=height){
                if(!GetWindowRect(hwnd,out frame)||frame.right-frame.left!=width||frame.bottom-frame.top!=height)
                    throw new InvalidOperationException("Escala da janela incompatível com a captura. Use acessibilidade.");
            }
            var offset=new Point(origin.X-frame.left,origin.Y-frame.top);
            if(offset.X<0||offset.Y<0||offset.X+client.Width>width||offset.Y+client.Height>height)
                throw new InvalidOperationException("Limites da captura inválidos.");
            return offset;
        }
        IDirect3DDevice device;
        byte[] pixels;
        public void Copy(IntPtr hwnd,Bitmap client,Job job){
            if(!GraphicsCaptureSession.IsSupported())throw new InvalidOperationException("A captura por GPU não está disponível no Windows.");
            if(device==null)device=Hardware();
            var item=Bind(hwnd);
            var size=item.Size;
            if(size.Width<1||size.Height<1||(long)size.Width*size.Height>12000000)
                throw new InvalidOperationException("Resolução incompatível com a captura.");
            var offset=Offset(hwnd,client,size.Width,size.Height);
            // A short session per sample avoids streaming unrequested frames while paused or waiting for AI.
            using(var pool=Direct3D11CaptureFramePool.CreateFreeThreaded(device,DirectXPixelFormat.B8G8R8A8UIntNormalized,1,size))
            using(var session=pool.CreateCaptureSession(item)){
                int rev=job.Revision;
                job.Token.ThrowIfCancellationRequested();
                if(job.Paused)throw new OperationCanceledException();
                session.StartCapture();
                Direct3D11CaptureFrame frame;
                var wait=Stopwatch.StartNew();
                while((frame=pool.TryGetNextFrame())==null){
                    if(wait.ElapsedMilliseconds>1500)throw new InvalidOperationException("Nenhum quadro da janela. Confira a permissão de captura.");
                    if(job.Token.WaitHandle.WaitOne(5)||job.Paused||job.Revision!=rev)throw new OperationCanceledException();
                }
                using(frame){
                    if(frame.ContentSize.Width!=size.Width||frame.ContentSize.Height!=size.Height||
                        Offset(hwnd,client,size.Width,size.Height)!=offset)throw new InvalidOperationException("A geometria da janela mudou.");
                    using(var sw=Finish(SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface),job)){
                        if(sw.PixelWidth!=size.Width||sw.PixelHeight!=size.Height||sw.BitmapPixelFormat!=BitmapPixelFormat.Bgra8)
                            throw new InvalidOperationException("Formato de captura incompatível.");
                        int length=size.Width*size.Height*4;
                        if(pixels==null||pixels.Length!=length)pixels=new byte[length];
                        var buffer=new Windows.Storage.Streams.Buffer((uint)length);
                        sw.CopyToBuffer(buffer);
                        using(var reader=DataReader.FromBuffer(buffer))reader.ReadBytes(pixels);
                        var data=client.LockBits(new Rectangle(0,0,client.Width,client.Height),ImageLockMode.WriteOnly,PixelFormat.Format32bppRgb);
                        try{
                            for(int y=0;y<client.Height;y++)
                                Marshal.Copy(pixels,((offset.Y+y)*size.Width+offset.X)*4,IntPtr.Add(data.Scan0,y*data.Stride),client.Width*4);
                        }finally{client.UnlockBits(data);}
                    }
                }
            }
        }
        public void Dispose(){if(device!=null)device.Dispose();device=null;pixels=null;}
    }
}
