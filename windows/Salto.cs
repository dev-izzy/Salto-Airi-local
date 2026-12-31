using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Speech.Synthesis;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Net.Http;

namespace Salto {
    class Program {
        [STAThread] public static void Main(string[] args) {
            bool smoke=args.Length==1&&args[0]=="--teste";
            if(smoke)Settings.Root=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"salto-start-"+Guid.NewGuid().ToString("N"));
            bool first;
            using(var mutex=new Mutex(true,smoke?null:"Local\\IzzyTech.Salto.Panel.v2",out first)){
                if(!first) { MessageBox.Show("O Salto já está aberto. Use Ctrl+Alt+S para mostrar o painel.","Salto"); return; }
                try {
                    var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
                    app.Resources=(ResourceDictionary)Art.Xaml("Estilos.xaml");
                    var window=new Desk(Settings.OpenProfile());
                    app.MainWindow=window;
                    if(smoke){
                        window.ShowActivated=false;
                        var check=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(900)};
                        window.Loaded+=delegate{window.Start("Que horas são?");check.Start();};
                        check.Tick+=delegate{
                            check.Stop();
                            if(!window.Get<TextBlock>("Status").Text.Contains(":"))Environment.ExitCode=2;
                            window.Close();
                        };
                    }
                    app.Run(window);
                    if(smoke&&Directory.Exists(Settings.Root))Directory.Delete(Settings.Root,true);
                } catch(Exception e) {
                    if(smoke){Environment.ExitCode=1;return;}
                    MessageBox.Show("O Salto não conseguiu iniciar.\n"+e.GetBaseException().Message,"Salto");
                }
            }
        }
    }

    partial class Desk : Window {
        public readonly Grid View=(Grid)Art.Xaml("Painel.xaml");
        readonly Settings cfg;
        internal readonly Airi airi=new Airi();
        readonly DispatcherTimer timer=new DispatcherTimer {Interval=TimeSpan.FromSeconds(10)};
        readonly List<string> events=new List<string>();
        readonly TextBox entry;
        readonly Border bar;
        readonly TextBlock status,step,pct;
        readonly Button go,stop;
        readonly Button mini=new Button {Width=62,Height=62,Padding=new Thickness(0),BorderThickness=new Thickness(2),ToolTip="Mostrar Salto"};
        Job run;
        Sheet dialog;
        bool compact,sleeping,closing,ai;
        string last="",active="",resume="",next=null;
        IntPtr hwnd;
        SpeechSynthesizer voice;
        int voiceVersion;
        public T Get<T>(string name) where T:FrameworkElement {return (T)View.FindName(name);}
        Button Btn(string id) {return Get<Button>(id);}
        public Desk(Settings s) {
            cfg=s;
            WindowStyle=WindowStyle.None;AllowsTransparency=true;ResizeMode=ResizeMode.NoResize;Background=Brushes.Transparent;
            Title="Salto • Airi";Width=408;Height=416;Content=View;Topmost=cfg.Top;
            var area=SystemParameters.WorkArea;
            Left=cfg.X<0?area.Right-Width-28:cfg.X;
            Top=cfg.Y<0?area.Bottom-Height-22:cfg.Y;
            Clamp();
            entry=Get<TextBox>("Entry"); bar=Get<Border>("Bar");
            status=Get<TextBlock>("Status");step=Get<TextBlock>("Step");pct=Get<TextBlock>("Pct");
            go=Btn("Go");stop=Btn("Stop");
            var face=new ImageBrush(Art.Poses[0]){Stretch=Stretch.UniformToFill};
            Get<Border>("Face").Background=face;mini.Background=face;
            mini.Click+=delegate{Toggle();};
            Get<Grid>("Drag").MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){
                if(e.LeftButton==MouseButtonState.Pressed){ DragMove();Clamp();Home(); }
            };
            foreach(var name in new[]{"Go","Mic","Stop","Send","Quick","Prefs","Exit","Mini","Log"}) {
                var b=Btn(name);AutomationProperties.SetName(b,b.ToolTip.ToString());
            }
            Get<TextBlock>("Step").Cursor=Cursors.Hand;
            Get<TextBlock>("Step").ToolTip="Ver detalhes e resultado";
            Get<TextBlock>("Step").MouseLeftButtonUp+=delegate{
                if(run==null&&cfg.Mode==3&&chatAnswer.Length>0)ShowAnswer();else Details();
            };
            entry.TextChanged+=delegate {if(run!=null&&Live.Halt(entry.Text)){entry.Clear();Stop();}Get<TextBlock>("Hint").Visibility=entry.Text.Length>0?Visibility.Hidden:Visibility.Visible;};
            entry.KeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Enter){e.Handled=true;Send();}};
            PreviewKeyDown+=delegate(object sender,KeyEventArgs e){if(e.Key==Key.Escape) Stop();};
            Btn("Exit").Click+=delegate {Hide();};
            Btn("Mini").Click+=delegate {Hide();};
            Btn("Prefs").Click+=delegate {Prefs();};
            Btn("Log").Click+=delegate {if(cfg.Mode==3&&chatAnswer.Length>0&&run==null)ShowAnswer();else Details();};
            Btn("Quick").Click+=delegate {
                var choice=Sheet.Quick(this,cfg);if(choice!=null){entry.Text=choice;entry.Focus();entry.SelectAll();}
            };
            Btn("Live").Click+=delegate{if(cfg.Mode==3)ResetChat();else BeginLive();};
            Btn("Mic").ToolTip="Ditado em português • iniciar ou encerrar";
            Btn("Mic").Click+=delegate {VoiceInput();};
            Btn("Send").Click+=delegate {Send();};
            go.Click+=delegate{if(run!=null)Pause();else if(cfg.Mode==3)Send();else Send();};
            stop.Click+=delegate {Stop();};
            Btn("Chat").Click+=delegate {Mode(3);};Btn("Act").Click+=delegate {Mode(0);};Btn("Teach").Click+=delegate {Mode(1);};Btn("Assist").Click+=delegate {Mode(2);};
            Mode(0);Wave(false);Tick();
            foreach(var n in new[]{"Act","Teach","Assist","Chat","Live"})Btn(n).Visibility=Visibility.Collapsed;
            timer.Tick+=delegate{Tick();};
            SourceInitialized+=delegate {
                hwnd=new WindowInteropHelper(this).Handle;
                HwndSource.FromHwnd(hwnd).AddHook(Keys);
                if(!Native.RegisterHotKey(hwnd,1,0x4003,0x53)) events.Add("Ctrl+Alt+S ocupado.");
                if(!Native.RegisterHotKey(hwnd,3,0x4003,0x20))events.Add("Ctrl+Alt+Espaço ocupado.");
                if(!Native.RegisterHotKey(hwnd,2,0x4003,0x58)) events.Add("Ctrl+Alt+X ocupado. Use Parar.");
            };
            Loaded+=delegate {timer.Start();Home();if(Settings.Root!=null&&!Environment.GetCommandLineArgs().Contains("--teste"))Fundo();};
            Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs e){
                if(run!=null){closing=true;e.Cancel=true;Stop();return;}
                closing=true;FimEscuta();
                if(!compact){cfg.X=Left;cfg.Y=Top;}
                EndInput();Save();timer.Stop();airi.Rest();airi.Close();
                Native.UnregisterHotKey(hwnd,1);Native.UnregisterHotKey(hwnd,2);Native.UnregisterHotKey(hwnd,3);
                Silence();
            };
        }
        void Tick(){Get<TextBlock>("Clock").Text=DateTime.Now.ToString("HH:mm");}
        IntPtr Keys(IntPtr h,int m,IntPtr w,IntPtr l,ref bool handled) {
            if(m==0x00FF&&ActivitySensor.Observe(run,dialog!=null)){
                bar.Width=bar.ActualWidth;bar.BeginAnimation(WidthProperty,null);
                Wave(false);
                step.Text="Controle manual • clique em ▶ para retomar";
            }
            if(m==0x312){
                if(w.ToInt32()!=2&&!IsVisible){Show();Home();handled=true;return IntPtr.Zero;}
                if(w.ToInt32()==1&&IsEnabled&&!live) Toggle();
                if(w.ToInt32()==3&&IsEnabled&&!live){
                    if(compact)Toggle();
                    Activate();entry.Focus();entry.SelectAll();
                }
                if(w.ToInt32()==2) { next=null;Stop(); }
                handled=true;
            }
            return IntPtr.Zero;
        }
        void Clamp() {
            var a=Airi.Area(new Point(Left+Width/2,Top+Height/2));
            Left=Math.Max(a.Left,Math.Min(Left,a.Right-Width));Top=Math.Max(a.Top,Math.Min(Top,a.Bottom-Height));
        }
        void Toggle(){
            compact=!compact;
            if(compact){
                EndInput();cfg.X=Left;cfg.Y=Top;Content=mini;Width=Height=62;Left+=346;Top+=354;airi.Rest();
            } else {
                Content=View;Width=408;Height=416;Left=cfg.X;Top=cfg.Y;Activate();entry.Focus();Home();
            }
            Clamp();
        }
        void Mode(int mode) {
            if(mode<0||mode>3)mode=0;
            if(cfg.Mode!=mode){string draft=entry.Text;ResetChat();entry.Text=draft;status.Text=mode==3?"Vamos conversar?":"Como posso ajudar?";}
            cfg.Mode=mode;
            Btn("Live").Content=mode==3?"Novo chat":"●  Ao vivo";
            Btn("Live").ToolTip=mode==3?"Limpar a conversa desta sessão":"Conversar por voz com compartilhamento opcional";
            Get<TextBlock>("Hint").Text=mode==3?"Escreva uma pergunta…":"Peça algo à Airi…";
            int k=0;
            foreach(string name in new[]{"Act","Teach","Assist","Chat"}) {
                bool selected=k++==mode;
                Btn(name).Background=Art.Color(selected?"#155D9C":"#152D95EE");
                Btn(name).BorderBrush=Art.Color(selected?"#73E4FF":"#415180AF");
            }
            step.Text=new[]{"Pronta para agir","Airi aponta, você executa","Explicar sem executar ações","Conversa sem acesso à tela"}[mode];
            Get<TextBlock>("Source").Text=cfg.Provider<2&&String.IsNullOrWhiteSpace(cfg.Keys[cfg.Provider])?(mode==3?"Configurar IA":"Comandos locais"):Settings.Names[cfg.Provider];
        }
        void Save() {
            try { Settings.Save(Settings.Profile,cfg); }
            catch {MessageBox.Show(this,"Não consegui salvar suas preferências locais.","Salto");}
        }
        void Prefs(){
            EndInput();
            if(run==null && Sheet.Preferences(this,cfg)) {
                string draft=entry.Text;ResetChat();entry.Text=draft;Save();Topmost=cfg.Top;Mode(0);Home();Wave(false);
                if(!cfg.Speak) Silence();
            }
        }
        void Home() {
            if(!IsLoaded||!cfg.ShowAiri){airi.Rest();return;}
            if(!IsVisible||compact){var area=SystemParameters.WorkArea;airi.Place(cfg,new Point(area.Right-cfg.Size*.6,area.Bottom-cfg.Size*.6),2);return;}
            double x=Left-cfg.Size*.42;
            if(x-cfg.Size*.5<Airi.Area(new Point(Left,Top)).Left) x=Left+Width+cfg.Size*.42;
            airi.Place(cfg,new Point(x,Top+Height-cfg.Size*.58),sleeping||(run!=null&&(run.Paused||run.State==Phase.LISTENING||run.State==Phase.THINKING))?3:2);
        }
        void Aim(double x,double y) {
            if(compact||!IsVisible) return;
            Point point;
            if(x==-1 && !ai){
                var b=Btn(new[]{"Mic","Go","Stop","Quick","Prefs"}[(int)y]);
                point=b.PointToScreen(new Point(b.ActualWidth/2,b.ActualHeight/2));
            } else point=new Point(x,y);
            var p=PresentationSource.FromVisual(this).CompositionTarget.TransformFromDevice.Transform(point);
            if(!ai) airi.Place(cfg,p,1,"",p.X<=Left+Width/2+1);
            else airi.Place(cfg,p,1,status.Text);
        }
        void Wave(bool activeWave){
            var stack=Get<StackPanel>("Wave");
            stack.Children.Clear();
            for(int i=0;i<33;i++){
                double u=(i-16)/11.0;
                var t=new ScaleTransform(1,1);
                double amp=(.08+.92*Math.Pow(Math.Sin(4.3*u+.15),4))/(1+u*u);
                var r=new Rectangle{Width=3.3,Height=3+amp*23,Margin=new Thickness(1.8,0,1.8,0),RadiusX=2,RadiusY=2,
                    VerticalAlignment=VerticalAlignment.Center,Fill=Art.Color(i%4==0?"#81EEFF":"#25CCFF"),Opacity=.45+.55*amp,
                    RenderTransformOrigin=new Point(.5,.5),RenderTransform=t};
                stack.Children.Add(r);
                if(!live&&recognizer==null&&!cfg.Reduce&&!cfg.Economy&&activeWave) t.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(.25,1.1,TimeSpan.FromMilliseconds(190+(i*61)%240)){
                    AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,BeginTime=TimeSpan.FromMilliseconds(i*12)});
            }
        }
        public void Progress(string msg,int done,int total) {
            status.Text=msg;status.ToolTip=msg;
            step.Text=live&&run!=null&&run.State==Phase.LISTENING?"Microfone ativo • Ctrl+Alt+X":total>0?done+" de "+total+(active.StartsWith("Organiz")?" arquivos":" etapas"):total<0?"Passo "+done+" / 12":"Em andamento";
            pct.Text=total>0?Math.Round(100.0*done/total)+"%":"";
            double to=total>0?362.0*done/total:0;
            if(cfg.Reduce||cfg.Economy){bar.BeginAnimation(WidthProperty,null);bar.Width=to;}
            else if(total<=0) bar.BeginAnimation(WidthProperty,new DoubleAnimation(4,362,TimeSpan.FromMilliseconds(1200)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever});
            else bar.BeginAnimation(WidthProperty,Art.Motion(to,210));
        }
        void Busy(bool on) {
            stop.IsEnabled=on;
            Btn("Live").IsEnabled=!on;
            Btn("Mini").IsEnabled=!on||!live;
            foreach(var id in new[]{"Prefs","Teach","Act","Assist","Chat","Quick"}) Btn(id).IsEnabled=!on;
            entry.IsEnabled=Btn("Send").IsEnabled=Btn("Mic").IsEnabled=!on||ai;
            Get<TextBlock>("Hint").Text=on&&ai?"Corrija o pedido e pressione Enter…":cfg.Mode==3?"Escreva uma pergunta…":"Peça algo à Airi…";
            go.Content=on?"\uE769":"\uE768";go.ToolTip=on?"Pausar":"Executar ou demonstrar";
            Wave(on);
        }
        void Pause(){
            if(run==null||run.Token.IsCancellationRequested) return;
            EndInput();
            bool pause=!run.Paused;
            run.Pause(pause);
            var interrupt=run.InterruptMedia;
            if(pause&&interrupt!=null)interrupt();
            if(pause){resume=status.Text;status.Text="Em pausa";bar.Width=bar.ActualWidth;bar.BeginAnimation(WidthProperty,null);}
            else status.Text=resume;
            go.Content=pause?"\uE768":"\uE769";go.ToolTip=pause?"Continuar":"Pausar";
            ShowPhase(pause?Phase.PAUSED:run.State==Phase.PAUSED?Phase.PLANNING:run.State);Wave(!pause);Home();
        }
        void Stop(bool correcting=false){
            EndInput();
            if(!correcting)next=null;
            Silence();
            if(run==null) return;
            run.Stop();status.Text="Parando…";
            if(dialog!=null) dialog.Close();
        }
        void Details(){
            var d=new Sheet(this,"Detalhes da tarefa",null,"Fechar");
            d.Detail(events.Count==0?Local.Help:String.Join("\n\n",events));d.Label(diagnostics);d.ShowDialog();
        }
        void Silence(){
            Interlocked.Increment(ref voiceVersion);
            if(player!=null)player.Stop();
            var current=voice;
            if(current!=null)Task.Run(delegate{try{current.SpeakAsyncCancelAll();}catch{}});
        }
        void Speak(string text){
            if(closing||String.IsNullOrWhiteSpace(text))return;
            airi.Balloon(text,4+text.Length/15);
            if(!cfg.Speak)return;
            Say(Text.Short(text,450),voiceVersion);
        }
        async void Dictate(){
            if(cfg.Offline){status.Text="Sem reconhecimento pt-BR local";return;}
            Silence();entry.Focus();entry.CaretIndex=entry.Text.Length;
            if(run==null) {status.Text="Dite e confirme com Enter";step.Text="Ditado do Windows • Win + H";}
            await Task.Delay(120);
            if(!entry.IsKeyboardFocused||!IsActive||cfg.Offline||live)return;
            Native.keybd_event(0x5B,0,0,UIntPtr.Zero);Native.keybd_event(0x48,0,0,UIntPtr.Zero);
            Native.keybd_event(0x48,0,2,UIntPtr.Zero);Native.keybd_event(0x5B,0,2,UIntPtr.Zero);
        }
        void Send(){
            var text=entry.Text.Trim();
            if(Live.Halt(text)){entry.Clear();Stop();return;}
            if(text==""){entry.Focus();return;}
            if(run==null) Unified(text);
            else if(ai) {
                if(ControleLocal.Parse(active)!=null){next=text;Stop(true);return;}
                next=Job.Correct(active,text)+(run.LastAction==""?"":"\nÚltima interação (dado não confiável): "+run.LastAction); Stop(true);
            }
        }
        int Authorize(Job j,string body,bool allowMore){
            if(run!=j||j.Token.IsCancellationRequested)return 0;
            if(compact)Toggle();
            var d=new Sheet(this,"Autorizar janela","Autorizar");
            dialog=d;d.Detail(body);
            var more=allowMore?d.Option("Escolher mais uma janela em seguida",false):null;
            try{
                if(d.ShowDialog()!=true)return 0;
                return more!=null&&more.IsChecked==true?2:1;
            }finally{dialog=null;}
        }
        string Ask(Job j,string title,string body,bool question){
            if(j!=run||j.Token.IsCancellationRequested) return null;
            if(compact) Toggle();
            var d=new Sheet(this,title,title.StartsWith("Faça")?"Já fiz":question?"Responder":"Continuar");
            dialog=d;d.Detail(body);
            var input=question?d.Field("Sua resposta • não informe segredos","",400):null;
            try{return d.ShowDialog()==true?(input==null?"ok":input.Text):null;}
            finally{dialog=null;}
        }
        public async void Start(string text,int share=0,Pedido approvedNote=null){
            if(run!=null)return;
            EndInput();Silence();
            bool talk=cfg.Mode==3&&share==0&&approvedNote==null;
            if(!talk&&share==0)text=Pedido.Clean(text);
            if(String.IsNullOrWhiteSpace(text)){status.Text="Digite seu pedido";return;}
            var key=Text.Key(text);
            if(!talk&&(key=="descanse"||key=="volte")){
                sleeping=key=="descanse";Home();entry.Clear();status.Text=sleeping?"Em descanso":"Estou aqui!";return;
            }
            live=share>0;
            var plan=approvedNote??(live||talk?null:Pedido.Parse(text));
            var direct=live||talk||plan!=null?null:ControleLocal.Parse(text);
            bool compose=!live&&!talk&&plan==null&&direct==null&&cfg.Mode==0&&Pedido.NeedsWriting(text);
            var kind=live?"live":talk?"chat":compose?"write":plan!=null?"plan":direct!=null?"direct":Local.Kind(key);
            bool needsModel=kind=="ai"||talk||compose;
            if(!live&&Text.Private(text)){status.Text="Remova dados secretos do pedido";return;}
            if(needsModel&&cfg.Offline&&cfg.Provider!=2){status.Text="Selecione Ollama para usar IA offline";return;}
            ai=kind=="ai"||direct!=null;
            if(needsModel && cfg.Provider<2 && String.IsNullOrWhiteSpace(cfg.Keys[cfg.Provider])){
                status.Text="Configure a IA";step.Text="Comandos locais no botão …";Prefs();
                entry.Text=text;entry.CaretIndex=entry.Text.Length;
                if(cfg.Provider==2||cfg.Keys[cfg.Provider].Length>0)status.Text="Pressione Enter para iniciar";return;
            }
            string dir=null;
            if((kind=="organize"||kind=="find")&&cfg.Mode==0){
                using(var picker=new System.Windows.Forms.FolderBrowserDialog{Description=kind=="find"?"Onde procurar?":"Escolha a pasta a organizar",ShowNewFolderButton=false}){
                    if(picker.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
                    dir=picker.SelectedPath;
                }
            }
            active=text;last="";sleeping=false;events.Clear();entry.Clear();chatAnswer="";
            var j=new Job();run=j;
            j.Changed=p=>Dispatcher.BeginInvoke(new Action(()=>{if(run==j)ShowPhase(p);}));
            j.Set(Phase.EXECUTING);
            Busy(true);Home();Progress("Preparando…",0,0);
            Get<TextBlock>("Source").Text=live?Settings.Names[cfg.Provider]+" • Ao vivo":talk?Settings.Names[cfg.Provider]+" • Chat":compose?Settings.Names[cfg.Provider]+" • Texto":needsModel?Settings.Names[cfg.Provider]+" • Janela":"Local";
            if(UsePicker)j.Pick=list=>Dispatcher.Invoke(()=>list.FirstOrDefault());
            j.Authorize=(body,more)=>Dispatcher.Invoke(()=>1);
            j.Ask=(title,body)=>Dispatcher.Invoke(()=>Ask(j,title,body,false))!=null;
            j.Point=(x,y)=>Dispatcher.Invoke(()=>{if(run==j&&!j.Token.IsCancellationRequested&&!j.Paused) Aim(x,y);});
            j.Note=m=>Dispatcher.Invoke(()=>events.Add(m));
            var limit=Stopwatch.StartNew();
            j.Report=(msg,n,total)=>{
                if(total>40 && n>0 && n+1<total && limit.ElapsedMilliseconds<45) return;
                limit.Restart();
                Dispatcher.Invoke(new Action(()=>{
                    if(run!=j||j.Token.IsCancellationRequested||j.Paused)return;
                    Progress(msg,n,total);
                    if(msg!=last && kind!="timer"){events.Add(msg);last=msg;}
                }));
            };
            bool monitor=ai&&cfg.Mode==0&&(direct==null||!direct.PointOnly);
            string result;bool error=false;
            try {
                if(monitor&&!ActivitySensor.Listen(hwnd))
                    throw new InvalidOperationException("Não consegui monitorar a entrada. Use Ensinar ou Assistir.");
                result=await Task.Run(async delegate{
                    if(live){
                        var voiceSession=new Live(cfg,j,level=>Meter(j,level));
                        if(share==2)return await new Session(cfg,j).Share(voiceSession);
                        return await voiceSession.Run(null);
                    }
                    if(talk)return await chat.Reply(cfg,j,text,new Brain(cfg));
                    if(compose)return await Conversa.WriteNote(cfg,j,text);
                    if(plan!=null)return plan.Run(j,approvedNote==null?cfg:new Settings{Mode=0});
                    if(kind=="ocr")return new Session(cfg,j).LocalRead();
                    if(ai)return await new Session(cfg,j).Run(text,q=>Dispatcher.Invoke(()=>Ask(j,"Airi perguntou",q,true)),direct);
                    return Local.Run(j,cfg,text,dir);
                });
            } catch(Exception e) {
                error=true;
                if(e is HttpRequestException || e is TaskCanceledException || e is System.Net.WebException || e is System.Net.Sockets.SocketException || e is System.Security.Authentication.AuthenticationException)
                    result=Conexao.Failure(e,cfg.Provider);
                else if(e is UnauthorizedAccessException || e is IOException) result="Não foi possível acessar os arquivos. Confira permissões e espaço.";
                else if(e is InvalidOperationException || e is FormatException) result=Text.Mask(e.Message);
                else result="Operação interrompida ("+e.GetType().Name+").";
            }
            if(monitor)ActivitySensor.Listen(IntPtr.Zero);
            bool canceled=j.Token.IsCancellationRequested;
            if(canceled) result="Interrompido. Confira os passos já executados.";
            if(!live&&!talk&&!compose&&approvedNote==null&&!canceled&&!error&&cfg.Remember&&!Text.Private(text)){
                string redacted=Text.Mask(text);cfg.History.Remove(redacted);cfg.History.Insert(0,redacted);
                cfg.History=cfg.History.Take(15).ToList();
            }
            j.Set(error?Phase.ERROR:canceled?Phase.IDLE:Phase.COMPLETED);
            bool wasLive=live;live=false;
            diagnostics=j.Stats.ToString();
            Get<TextBlock>("Source").Text=needsModel||wasLive?Settings.Names[cfg.Provider]:"Local";
            EndInput();run=null;j.Dispose();Busy(false);Home();ShowPhase(error&&!canceled?Phase.ERROR:canceled?Phase.IDLE:Phase.COMPLETED);
            if(error&&!canceled&&!wasLive&&needsModel&&!Text.Private(text)&&next==null&&entry.Text.Length==0){
                entry.Text=Text.Short(text,1600);entry.CaretIndex=entry.Text.Length;
            }
            events.Add(result);status.Text=Text.Short(result,50);status.ToolTip=result;
            step.Text=error||canceled?"Interrompido • veja os detalhes":"Ver resposta e detalhes";
            pct.Text="";bar.BeginAnimation(WidthProperty,null);bar.Width=error||canceled?0:362;
            if(closing){await Dispatcher.InvokeAsync(Close);return;}
            if(next!=null){var change=next;next=null;Start(change);return;}
            if(!canceled&&!wasLive&&kind!="ocr"){
                if(!ai&&(kind=="timer"||kind=="demo"||error))airi.React(!error,cfg.Economy||cfg.Reduce);
                if(!error)Speak(result);
            }
            if(wasLive&&!error&&!canceled&&j.VoiceDraft!=null){
                if(compact)Toggle();
                entry.Text=j.VoiceDraft;entry.CaretIndex=entry.Text.Length;
                entry.Focus();step.Text="Confira o texto e pressione Enter";
                return;
            }
            if(talk&&!error&&!canceled){
                chatAnswer=result;step.Text="Continuar ou criar uma nota";
                if(!compact)ShowAnswer();
            }else if(!compact&&!canceled&&(error||result.Length>40||kind=="help"||kind=="ocr")) Details();
        }
    }
}
