using System;
using System.Text;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Diagnostics;

namespace Salto {
    partial class Testes {
        static int count;
        static bool compatibility;
        static void Check(bool b,string detail){if(!b)throw new Exception(detail);count++;Console.WriteLine("OK "+detail);}
        static Job Mock() {
            return new Job{Report=(a,b,c)=>{},Ask=(a,b)=>true,Point=(x,y)=>{},Note=m=>{}};
        }
        class Stub:HttpMessageHandler {
            public string Content;
            public bool Wait,Offline;
            public int Status=200;
            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token) {
                if(Offline)throw new HttpRequestException();
                if(Wait) await Task.Delay(5000,token);
                return new HttpResponseMessage((HttpStatusCode)Status){Content=new StringContent(Content)};
            }
        }
        static void Services() {
            string[] payloads={
                @"{""candidates"":[{""content"":{""parts"":[{""text"":""{\""acao\"":\""concluir\""}""}]}}]}",
                @"{""output"":[{""content"":[{""text"":""{\""acao\"":\""concluir\""}""}]}]}",
                @"{""response"":""{\""acao\"":\""concluir\""}""}"};
            for(int p=0;p<3;p++) {
                var s=new Settings{Provider=p};s.Keys[p]="testkey";
                var t=new Stub{Content=payloads[p]};var b=new Brain(s,new HttpClient(t));
                using(var req=b.Request("system","teste")) {
                    Check(req.RequestUri.Scheme==(p==2?"http":"https")&&!req.RequestUri.ToString().Contains("testkey")&&
                        !req.Content.ReadAsStringAsync().Result.Contains("testkey"),"URL e corpo "+Settings.Names[p]);
                        if(p==0) Check(s.Models[0]=="gemini-3.8-flash" && req.RequestUri.AbsoluteUri.Contains("/gemini-3.8-flash:generateContent") && req.Content.ReadAsStringAsync().Result.Contains("\"maxOutputTokens\":4096"),"Gemini padrão e limite normal");
                }
                if(p==0) { s.Economy=true; using(var r=b.Request("system","teste")) Check(r.Content.ReadAsStringAsync().Result.Contains("\"maxOutputTokens\":2048"),"Gemini economia"); s.Economy=false; }
                if(p==0) { s.Economy=true; using(var r=b.Request("system","teste")) Check(r.Content.ReadAsStringAsync().Result.Contains("\"thinkingLevel\":\"low\""),"Gemini raciocinio economico"); s.Models[0]="gemini-2.5-flash"; using(var r=b.Request("system","teste")) Check(!r.Content.ReadAsStringAsync().Result.Contains("\"thinkingConfig\""),"Compatibilidade Gemini"); s.Models[0]="gemini-3.8-flash"; s.Economy=false; using(var r=b.Request("system","teste")) Check(!r.Content.ReadAsStringAsync().Result.Contains("\"thinkingConfig\""),"Gemini qualidade padrao"); }
                Check(b.Think("teste",Mock()).Result.acao=="concluir","JSON "+Settings.Names[p]);
                t.Wait=true; var j=Mock();var reply=b.Think("teste",j);j.Stop();
                try{reply.GetAwaiter().GetResult();}catch(OperationCanceledException){}
                Check(reply.IsCanceled,"Cancelar "+Settings.Names[p]);
            }
            bool rejected=false;
            try{Decision.Read("{\"acao\":\"shell\"}");}catch(FormatException){rejected=true;}
            Check(rejected,"Bloquear acao desconhecida");
        }
        static void Storage() {
            var s=new Settings();s.Keys[0]="fake-secret";
            Settings.Save("teste.dat",s);
            Check(Settings.Load<Settings>("teste.dat").Keys[0]=="fake-secret"&&!Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(Settings.Root,"teste.dat"))).Contains("fake-secret"),"DPAPI");
            string a=Path.Combine(Settings.Root,"a.png"),b=Path.Combine(Settings.Root,"teste.txt"),c=Path.Combine(Settings.Root,"Imagens","a.png");
            File.WriteAllText(a,"a");File.WriteAllText(b,"b");
            Directory.CreateDirectory(Path.GetDirectoryName(c));File.WriteAllText(c,"intocado");
            var j=Mock();
            Check(Files.Plan(Settings.Root,j).Count==1,"Conflito ignorado");
            j.Ask=(t,msg)=>false;
            Files.Run(j,Settings.Root,false);Check(File.Exists(b),"Recusar sem mover");
            Files.Run(Mock(),Settings.Root,false);Check(!File.Exists(b)&&File.ReadAllText(c)=="intocado","Organizar");
            Files.Run(Mock(),null,true);Check(File.ReadAllText(b)=="b","Desfazer");
            Files.Run(Mock(),Settings.Root,false);
            File.WriteAllText(Path.Combine(Settings.Root,"Documentos","teste.txt"),"EDITADO");
            Files.Run(Mock(),null,true);Check(!File.Exists(b),"Preservar alterados");
            File.WriteAllText(Path.Combine(Settings.Root,"antes.pdf"),"x");
            File.WriteAllText(Path.Combine(Settings.Root,"depois.pdf"),"y");
            j=Mock();j.Report=(m,n,t)=>{if(n==1)j.Stop();};
            try{Files.Run(j,Settings.Root,false);}catch(OperationCanceledException){}
            Check(Files.Last().Count==1,"Cancelar lote com diario parcial");
            Files.Run(Mock(),null,true);Check(Files.Plan(Settings.Root,Mock()).Count==2,"Restaurar lote parcial");
        }
        static void Capture(Desk w,string name) {
            var v=w.View;v.Measure(new Size(408,416));v.Arrange(new Rect(0,0,408,416));v.UpdateLayout();
            var png=new RenderTargetBitmap(816,832,192,192,PixelFormats.Pbgra32);png.Render(v);
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(png));
            using(var file=File.Create(name+".png"))enc.Save(file);
        }
        static void Preview(Desk w) {
            var a=new Airi();
            a.Place(new Settings{Size=206,Reduce=true},new Point(-2000,-2000),2);
            a.Left=-3200;a.Top=-3000;a.UpdateLayout();
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen()){
                var bg=new RadialGradientBrush(Art.Color("#1556A5").Color,Art.Color("#050E26").Color){Center=new Point(.28,.67),GradientOrigin=new Point(.28,.67),RadiusX=.73,RadiusY=.83};
                dc.DrawRectangle(bg,null,new Rect(0,0,720,520));
                dc.DrawRectangle(new VisualBrush(w.View),null,new Rect(246,52,408,416));
                
                dc.DrawRectangle(new VisualBrush((Grid)a.Content){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(0,0,206,268)},null,new Rect(55,152,206,268));
            }
            var img=new RenderTargetBitmap(1440,1040,192,192,PixelFormats.Pbgra32);img.Render(visual);
            var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(img));
            using(var file=File.Create("Salto-Airi.png"))enc.Save(file);
            a.Rest();a.Close();
        }
        static void Pump(int ms) {
            var f=new DispatcherFrame();var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};
            t.Tick+=delegate { t.Stop();f.Continue=false;};t.Start();Dispatcher.PushFrame(f);
        }
        static void Click(Desk w,string name){
            var peer=new ButtonAutomationPeer(w.Get<Button>(name));
            ((IInvokeProvider)peer.GetPattern(PatternInterface.Invoke)).Invoke(); Pump(80);
        }
        static void Bench(Desk w) {
            var j=Mock();
            var fake=new Stub{Wait=true};
            var brain=new Brain(new Settings{Provider=2},new HttpClient(fake));
            var task=Task.Run(()=>brain.Think("latência",j));
            int ticks=0;
            var pulse=new DispatcherTimer {Interval=TimeSpan.FromMilliseconds(16)};
            pulse.Tick+=delegate{ticks++;};pulse.Start();
            var watch=Stopwatch.StartNew();
            Pump(760);
            double elapsed=watch.Elapsed.TotalMilliseconds;
            pulse.Stop(); watch.Restart();
            j.Stop();while(!task.IsCompleted&&watch.ElapsedMilliseconds<1500)Pump(1);
            Console.WriteLine("UI: "+ticks+" pulsos / "+Math.Round(elapsed)+" ms; cancelamento verificado em "+watch.ElapsedMilliseconds+" ms.");
            Check(task.IsCanceled&&ticks>5,"UI responsiva com HTTP pendente");
            var a=new Airi();
            var s=new Settings{Size=130};
            a.Place(s,new Point(-2550,-2550),1);Pump(50);
            a.Place(s,new Point(-2440,-2400),1);Pump(420);
            Check(a.IsVisible&&Math.Abs(a.Left+2443.64)<2,"Movimento do ponteiro");
            a.Rest();a.Close();
        }
        static void UI(){
            var startup=Stopwatch.StartNew();
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            app.Resources=(ResourceDictionary)Art.Xaml("Estilos.xaml");
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext()); var settings=new Settings{ShowAiri=false};
            var w=new Desk(settings){UsePicker=false};
            w.Left=-3600;w.Top=-3500;w.ShowActivated=false;w.Show();Console.WriteLine("WPF Show {0:F2} ms",startup.Elapsed.TotalMilliseconds);Pump(80);
            Measure(w);
            Bench(w); Capture(w,"Inicio");Preview(w);
            Check(w.Get<TextBlock>("Status").ActualHeight>0,"Renderizar painel");
            PickerFixture(w);
            Click(w,"Chat");
            Check(settings.Mode==3&&w.Get<Button>("Live").Content.ToString()=="Novo chat","Alternar para conversa no painel");
            w.Get<TextBox>("Entry").Text="rascunho";
            Click(w,"Live");
            Check(w.Get<TextBox>("Entry").Text=="","Limpar a conversa no painel");
            Click(w,"Act");
            Check(settings.Mode==0&&w.Get<Button>("Live").Content.ToString().Contains("Ao vivo"),"Voltar para Agir");
            w.Start("Demonstração");Pump(350);
            Click(w,"Go");Check(w.Get<TextBlock>("Status").Text=="Em pausa","Pausar no painel");
            Click(w,"Go");Check(w.Get<TextBlock>("Status").Text!="Em pausa","Retomar no painel");
            Click(w,"Stop");Pump(140);
            Check(!w.Get<Button>("Stop").IsEnabled,"Parar no painel");
            w.Start("Que horas são?");Pump(200);
            Check(w.Get<TextBlock>("Status").Text.Contains(":"),"Reutilizar apos parada");
            settings.Provider=2;
            w.Start("Analise a minha janela");Pump(80);
            w.Get<TextBox>("Entry").Text="somente RTX 3050";
            Click(w,"Send");Pump(150);
            Check(w.Get<Button>("Stop").IsEnabled&&w.Get<TextBox>("Entry").Text=="","Corrigir durante contagem e reiniciar");
            Click(w,"Stop");Pump(200);
            settings.Provider=0;
            w.Start("Temporizador 5 segundos");Pump(130);
            w.Progress("Organizando arquivos",8,12);w.Get<TextBlock>("Step").Text="8 de 12 arquivos";Pump(280);Capture(w,"Salto-painel");
            Click(w,"Stop");Pump(200);
            var hot=new System.Windows.Interop.WindowInteropHelper(w).Handle;
            var read=Task.Run(()=>Session.Read(hot,Mock()));
            for(int i=0;i<80&&!read.IsCompleted;i++)Pump(50);
            Check(read.IsCompleted&&read.Result.Any(c=>c.Label=="Agir"),"Ler controles da janela de teste via UI Automation");
            var teach=read.Result.First(c=>c.Label=="Ensinar");
            var invoke=Task.Run(()=>Session.Apply(new Decision{acao="clicar"},teach.Type,teach.Element,()=>{}));
            for(int i=0;i<80&&!invoke.IsCompleted;i++)Pump(50);
            Pump(120);
            Check(invoke.Status==TaskStatus.RanToCompletion&&settings.Mode==1,"Acionar controle real da janela de teste");
            bool protectedClick=false;
            var block=Task.Run(()=>{
                try{Session.Apply(new Decision{acao="clicar"},teach.Type,teach.Element,()=>{throw new OperationCanceledException();});}
                catch(OperationCanceledException){protectedClick=true;}
            });
            for(int i=0;i<80&&!block.IsCompleted;i++)Pump(50);
            Check(protectedClick,"Recusar controle obsoleto");
            RealCapture();
            Click(w,"Mini");Check(w.Width==62,"Recolher painel");
            var bubble=new ButtonAutomationPeer((Button)w.Content);
            ((IInvokeProvider)bubble.GetPattern(PatternInterface.Invoke)).Invoke();Pump(150);
            Check(w.Width==408,"Restaurar painel");
            w.Close();app.Shutdown();
        }
        [STAThread] public static int Main(string[] args) {
            if(args.Length==1&&args[0]=="--gemini-live")return Live.ValidateGoogle();
            compatibility=args.Contains("--compat");
            if(compatibility)Console.WriteLine("Modo de teste PrintWindow em janelas próprias. WGC não será testado.");
            Settings.Root=Path.Combine(Path.GetTempPath(),"salto-test-"+Guid.NewGuid().ToString("N"));
            try {
                Check(Local.Kind("abrir calculadora")=="app"&&Local.App("abrir calculadora & outra")==null,"Lista de apps");
                Check(Local.Kind("abrir gerenciador de tarefas")=="app"&&Local.App("abra o gerenciador de tarefas")=="taskmgr.exe"&&Local.App("abrir painel de controle")=="control.exe"&&Local.App("abrir gerenciador de senhas")==null,"Apps locais adicionais");
                Check(Local.Kind("que horas sao")=="time","Comandos");
                Check(Session.Restricted("Itaú")&&Session.Restricted("PowerShell")&&!Session.Restricted("Editor"),"Protecao");
                var j=Mock();j.Pause(true);
                var wait=Task.Run(()=>j.Wait(100));Thread.Sleep(150);Check(!wait.IsCompleted,"Pausa real");
                j.Stop();try{wait.Wait();}catch(AggregateException){}
                Check(wait.IsCompleted,"Parar em pausa");
                if(args.Contains("--visao")){RealCapture();Priority();return 0;}
                NetworkChecks();
                if(args.Contains("--rede"))return 0;
                AgentTests();DirectFixture();
                if(args.Contains("--agente")){Console.WriteLine(count+" verificações do agente.");return 0;}
                Services();Storage();More();Priority();UI();
                Console.WriteLine(count+" testes passaram.");return 0;
            } catch(Exception e) {Console.Error.WriteLine(e);return 1;}
            finally { if(Directory.Exists(Settings.Root)) Directory.Delete(Settings.Root,true); }
        }
    }
}

