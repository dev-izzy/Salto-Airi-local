using System;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Linq;
using System.Diagnostics;
using System.Windows.Media;
using System.Windows.Controls;
using System.Web.Script.Serialization;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace Salto {
    partial class Testes {
        static void More(){
            foreach(int code in new[]{401,403,429,0,200,500}){
                var t=new Stub{Status=code,Content="invalid",Offline=code==0};
                var b=new Brain(new Settings{Provider=2},new HttpClient(t));
                var j=Mock();
                bool ok=false;
                try{b.Think("test",j).GetAwaiter().GetResult();}
                catch(HttpRequestException){ok=code==0;}
                catch(FormatException){ok=code==200&&j.Stats.Calls==2;}
                catch(InvalidOperationException ex){ok=code==500?j.Stats.Calls==2:ex.Message.Contains(code==429?"Limite":"recusada");}
                Check(ok,"Simular HTTP "+code);
            }
            var cfg=new Settings{Offline=true};
            Check(Art.Poses.Length==4&&Art.Poses.All(p=>p.IsFrozen),"Quatro poses congeladas");
            Check(Decision.Read("{\"acao\":\"arrastar\",\"indice\":1,\"destino\":2}").destino==2,"Destino de arraste");
            bool blocked=false;
            try{Decision.Read("{\"acao\":\"atalho\",\"texto\":\"ctrl+v\"}");}catch(FormatException){blocked=true;}
            Check(blocked,"Recusar colagem da area de transferencia");
            bool denied=false;
            try{new Brain(cfg).Request("x","y");}catch(InvalidOperationException){denied=true;}
            Check(denied,"Offline impede envio externo");
            denied=false;
            var budget=Mock();
            try{new Brain(new Settings{Provider=2,Budget=1},new HttpClient(new Stub{Content="bad"})).Think("x",budget).GetAwaiter().GetResult();}
            catch(InvalidOperationException){denied=budget.Stats.Calls==1;}
            Check(denied&&budget.Stats.Calls==1,"Orcamento inclui repeticoes");
            Check(Text.Private("senha: exemplo")&&Text.Mask("token=valor")=="[oculto]","Bloquear segredo explicito");
            var steps=new Steps();
            Check("ABABA".All(x=>steps.Accept(x.ToString()))&&!steps.Accept("B"),"Ciclo alternado");
            Check(Job.Correct(new string('a',2400),"somente RTX 3050").EndsWith("RTX 3050"),"Preservar correcao");
            Check(Pointer.Shortcut("tab")&&!Pointer.Shortcut("alt+f4"),"Atalhos restritos");
            Check(Live.Halt("Airi, pare!")&&!Live.Halt("Airi parece"),"Parada por transcricao");
            var pcm=new byte[]{0,128,0,64};
            Check(Sound.Scale(pcm,50)==50&&BitConverter.ToInt16(pcm,0)==-16384,"Nivel PCM e volume simulado");
            Check(Sound.Devices(true).Length>=1&&Sound.Devices(false).Length>=1,"Enumerar audio WinMM");
            var ser=new JavaScriptSerializer();
            for(int p=0;p<2;p++){
                var stream=new Live(new Settings{Provider=p},Mock(),level=>{});
                Check(ser.Serialize(stream.Setup()).Contains(p==0?"responseModalities":"session.update")&&
                    ser.Serialize(stream.Packet("sample",false)).Contains(p==0?"16000":"input_audio_buffer.append")&&
                    ser.Serialize(stream.Packet("sample",true)).Contains("image/jpeg"),"Mensagens WS "+p);
            }
            var stats=new Metrics();
            var events=Mock();
            var heard=new Live(new Settings(),events,l=>{});
            heard.Handle((System.Collections.Generic.Dictionary<string,object>)ser.DeserializeObject("{\"serverContent\":{\"inputTranscription\":{\"text\":\"Airi, pare\"}}}"),null);
            Check(events.Token.IsCancellationRequested,"Interromper por evento Gemini simulado");
            events=Mock();
            heard=new Live(new Settings{Provider=1},events,l=>{});
            heard.Handle((System.Collections.Generic.Dictionary<string,object>)ser.DeserializeObject("{\"type\":\"conversation.item.input_audio_transcription.completed\",\"transcript\":\"Airi pare!\"}"),null);
            Check(events.Token.IsCancellationRequested,"Interromper por evento OpenAI simulado");
            stats.Usage("{\"usage\":{\"total_tokens\":21}}",1);
            stats.Usage("{\"usageMetadata\":{\"totalTokenCount\":17}}",0);
            Check(stats.Tokens==38,"Somar tokens informados");
            Check(Local.Run(Mock(),cfg,"localizar arquivo antes",Settings.Root).Contains("antes.pdf"),"Buscar arquivo temporario");
            using(var v=new Vision())
            using(var b=new Drawing.Bitmap(128,80)){
                b.SetPixel(20,20,Drawing.Color.White);
                Check(v.Changed(b)&&!v.Changed(b),"Descartar quadro repetido");
                b.SetPixel(25,25,Drawing.Color.Red);
                Check(v.Changed(b),"Detectar mudanca");
            }
        }
        static void RealCapture(){
            using(var f=new Forms.Form{Text="Salto Fixture",Width=400,Height=240,ShowInTaskbar=false,BackColor=Drawing.Color.Navy}){
                f.Controls.Add(new Forms.Button{Text="Somente teste",Width=240,Height=90,Font=new Drawing.Font("Segoe UI",18)});
                f.Show();Pump(120);
                var handle=f.Handle;var j=Mock();string title=Native.Title(handle);
                var read=Task.Run(delegate{
                    using(var vision=new Vision())return vision.Capture(handle,new Settings{LegacyCapture=compatibility},j);
                });
                for(int i=0;i<100&&!read.IsCompleted;i++)Pump(20);
                Check(read.IsCompleted&&Convert.FromBase64String(read.GetAwaiter().GetResult())[0]==255,"Captura real JPEG da janela de teste");
                Console.WriteLine((compatibility?"PrintWindow":"WGC")+" + JPEG: {0} ms",j.Stats.CaptureMs);
                if(!compatibility)Check(j.Stats.GpuFrames==1,"D3D11 hardware por HWND");
                  else Check(j.Stats.GpuFrames==0&&j.Stats.Frames==1,"PrintWindow somente na janela de teste");
                var ocr=Task.Run(delegate{
                    using(var vision=new Vision())return vision.Recognize(handle,new Settings{LegacyCapture=compatibility},j);
                });
                for(int i=0;i<300&&!ocr.IsCompleted;i++)Pump(20);
                Check(ocr.GetAwaiter().GetResult().Any(l=>l.Text.ToLowerInvariant().Contains("teste")&&l.Area.Width>20),"OCR local pt e geometria");
                Console.WriteLine((compatibility?"PrintWindow":"WGC")+" + JPEG e segunda captura OCR: {0} ms",j.Stats.CaptureMs);
                f.Text="Banco";Pump(30);
                Check(Native.Title(handle)!=title&&Session.Restricted(Native.Title(handle)),"Troca para titulo protegido");
                f.Close();
            }
        }
        static void Measure(Desk w){
            Check(w.Get<Button>("Live").ActualWidth>0,"Botao Ao vivo");
            using(var process=Process.GetCurrentProcess()){
                double left=w.Left,top=w.Top;
                w.Left=System.Windows.SystemParameters.WorkArea.Right-w.Width-14;
                w.Top=System.Windows.SystemParameters.WorkArea.Bottom-w.Height-24;
                var sprite=w.airi;
                var motion=new Settings();
                sprite.Place(motion,new System.Windows.Point(w.Left-100,w.Top+200),2);
                Pump(350);
                process.Refresh();
                var cpu=process.TotalProcessorTime;
                var sw=Stopwatch.StartNew();
                Pump(2000);
                process.Refresh();
                Console.WriteLine("Repouso {0:F0} ms, CPU normalizada {1:F2}%, RAM {2:F1} MiB",sw.Elapsed.TotalMilliseconds,
                    (process.TotalProcessorTime-cpu).TotalMilliseconds*100/sw.Elapsed.TotalMilliseconds/Environment.ProcessorCount,process.WorkingSet64/1048576.0);
                int n=0;double last=-1,worst=0;
                EventHandler tick=delegate(object o,EventArgs e){
                    double now=((RenderingEventArgs)e).RenderingTime.TotalMilliseconds;
                    if(now==last)return;
                    if(last>=0)worst=Math.Max(worst,now-last);last=now;n++;
                };
                CompositionTarget.Rendering+=tick;
                sw.Restart();
                w.Progress("Teste",0,0);
                for(int i=0;i<5;i++){
                    sprite.Place(motion,new System.Windows.Point(w.Left-200,w.Top+80+i*65),1);
                    Pump(500);
                }
                CompositionTarget.Rendering-=tick;
                Console.WriteLine("Rendering {0} em {1:F0} ms, {2:F1} fps, media {3:F2} ms, pior {4:F2} ms",n,sw.Elapsed.TotalMilliseconds,n/sw.Elapsed.TotalSeconds,sw.Elapsed.TotalMilliseconds/Math.Max(1,n),worst);
                sprite.Rest();w.Left=left;w.Top=top;
                w.Get<Border>("Bar").BeginAnimation(Border.WidthProperty,null);
                w.Get<TextBlock>("Status").Text="Como posso ajudar?";
                w.Get<TextBlock>("Step").Text="Pronta para agir";
                var mem=GC.GetTotalMemory(true);
                for(int i=0;i<100;i++)using(var job=Mock()){job.Wait(1);job.Stop();}
                Console.WriteLine("Delta gerenciado 100 Jobs apos GC: {0} bytes",GC.GetTotalMemory(true)-mem);
            }
        }
    }
}
