using System;
using System.Diagnostics;
using System.Net;
using System.Net.WebSockets;
using System.Threading;
using System.Threading.Tasks;
using Json=System.Collections.Generic.Dictionary<string,object>;

namespace Salto {
    sealed partial class Live {
        // Opt-in only. Never print provider payloads, exception messages or URIs.
        public static int ValidateGoogle(){
            try{
                var s=Settings.OpenProfile();
                s.Provider=0;
                if(s.Offline||String.IsNullOrWhiteSpace(s.Keys[0])){Console.WriteLine("Chave ausente ou offline.");return 2;}
                using(var j=new Job())new Live(s,j,n=>{}).Probe().GetAwaiter().GetResult();
                return 0;
            }catch(Exception ex){
                Console.WriteLine("Falha Gemini Live: "+ex.GetType().Name);
                if(ex.Message.StartsWith("Gemini/Realtime recusou"))Console.WriteLine(ex.Message);
                for(Exception e=ex;e!=null;e=e.InnerException){
                    var web=e as WebException;
                    if(web!=null) Console.WriteLine("Transporte "+web.Status);
                    if(web!=null&&web.Response is HttpWebResponse)Console.WriteLine("HTTP "+(int)((HttpWebResponse)web.Response).StatusCode);
                }
                return 1;
            }
        }
        async Task Probe(){
            using(var ws=new ClientWebSocket())
            using(var limit=new CancellationTokenSource(25000)){
                var bytes=new byte[1048576];
                var watch=Stopwatch.StartNew();
                await Connect(ws,bytes,limit.Token);
                Console.WriteLine("setupComplete em "+watch.ElapsedMilliseconds+" ms.");
                watch.Restart();
                await Send(ws,new{realtimeInput=new{text="Responda apenas com a palavra pronto."}},limit.Token);
                int count=0;
                while(true){
                    var evt=await Receive(ws,bytes,limit.Token);
                    if(evt.ContainsKey("error"))throw new InvalidOperationException();
                    if(!evt.ContainsKey("serverContent"))continue;
                    var c=(Json)evt["serverContent"];
                    if(c.ContainsKey("modelTurn")){
                        foreach(Json part in (object[])((Json)c["modelTurn"])["parts"]){
                            if(!part.ContainsKey("inlineData"))continue;
                            var p=(Json)part["inlineData"];
                            if(!(Get(p,"mimeType")??"").StartsWith("audio/pcm"))continue;
                            byte[] data=Convert.FromBase64String(Get(p,"data"));
                            if(count==0)Console.WriteLine("Primeiro PCM em "+watch.ElapsedMilliseconds+" ms.");
                            count+=data.Length;
                        }
                    }
                    if(c.ContainsKey("turnComplete")&&true.Equals(c["turnComplete"]))break;
                }
                if(count==0||count%2!=0)throw new FormatException();
                Console.WriteLine("turnComplete em "+watch.ElapsedMilliseconds+" ms. PCM recebido: "+count+" bytes.");
                await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure,"",limit.Token);
            }
        }
    }
}
