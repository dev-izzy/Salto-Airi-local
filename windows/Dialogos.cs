using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Salto {
    class Sheet : Window {
        public readonly StackPanel Panel=new StackPanel();
        public readonly Button Ok,Cancel;
        public Func<bool> Validate=()=>true;
        public Sheet(Window owner,string title,string yes="Continuar",string no="Cancelar") {
            Owner=owner;Title="Salto • "+title;Topmost=true;ShowInTaskbar=false;
            WindowStartupLocation=WindowStartupLocation.CenterOwner;Width=406;SizeToContent=SizeToContent.Height;
            WindowStyle=WindowStyle.None;AllowsTransparency=true;ResizeMode=ResizeMode.NoResize;Background=Brushes.Transparent;
            var dock=new DockPanel();
            Content=new Border {Child=dock,CornerRadius=new CornerRadius(24),BorderThickness=new Thickness(1),
                BorderBrush=(Brush)FindResource("Edge"),Background=Art.Color("#FD0B2346"),Padding=new Thickness(22,18,22,18)};
            var heading=new TextBlock{Text=title,FontSize=20,FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,0,0,12),Cursor=Cursors.SizeAll};
            heading.MouseLeftButtonDown+=delegate { DragMove(); };
            DockPanel.SetDock(heading,Dock.Top);dock.Children.Add(heading);
            var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,16,0,0)};
            DockPanel.SetDock(actions,Dock.Bottom);dock.Children.Add(actions);
            Cancel=new Button{Content=no,IsCancel=true,MinWidth=82};
            Ok=new Button{Content=yes,Background=Art.Color("#0962AE"),Margin=new Thickness(10,0,0,0),MinWidth=88};
            if(no!=null) actions.Children.Add(Cancel);
            if(yes!=null) actions.Children.Add(Ok);
            Ok.Click+=delegate{if(Validate()) DialogResult=true;};
            dock.Children.Add(new ScrollViewer{Content=Panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                MaxHeight=Math.Max(180,Math.Min(480,SystemParameters.WorkArea.Height-170))});
            Loaded+=delegate {
                Rect a=Airi.Area(new Point(owner.Left+owner.Width/2,owner.Top+owner.Height/2));
                Top=Math.Max(a.Top,Math.Min(Top,a.Bottom-ActualHeight));
                Left=Math.Max(a.Left,Math.Min(Left,a.Right-ActualWidth));
            };
        }
        public void Label(string s) {Panel.Children.Add(new TextBlock{Text=s,Foreground=Art.Color("#BEDDFA"),Margin=new Thickness(0,6,6,5)});}
        public TextBox Field(string title,string initial,int limit) {
            Label(title);
            var input=new TextBox{Text=initial,MaxLength=limit,Margin=new Thickness(0,0,5,3)};
            Panel.Children.Add(input);return input;
        }
        public CheckBox Option(string name,bool on) {
            var c=new CheckBox{Content=new TextBlock{Text=name,MaxWidth=302,TextWrapping=TextWrapping.Wrap},IsChecked=on};Panel.Children.Add(c);return c;
        }
        public void Detail(string body) {
            Panel.Children.Add(new TextBox{Text=body,IsReadOnly=true,TextWrapping=TextWrapping.Wrap,BorderThickness=new Thickness(0),Background=Brushes.Transparent,Padding=new Thickness(1,2,8,2)});
        }
        Slider Range(string label,int value,int min,int max,int step){
            Label(label);
            var caption=(TextBlock)Panel.Children[Panel.Children.Count-1];
            var slider=new Slider{Minimum=min,Maximum=max,Value=value,TickFrequency=step,IsSnapToTickEnabled=true,Margin=new Thickness(0,2,10,6)};
            caption.Text=label+"  ·  "+value;
            slider.ValueChanged+=delegate{caption.Text=label+"  ·  "+(int)slider.Value;};
            Panel.Children.Add(slider);return slider;
        }
        ComboBox Device(bool mic,int id){
            Label(mic?"Entrada ao vivo":"Saída ao vivo");
            var choices=Sound.Devices(mic);
            var box=new ComboBox{ItemsSource=choices,SelectedIndex=id>=0&&id+1<choices.Length?id+1:0,Padding=new Thickness(5)};
            Panel.Children.Add(box);return box;
        }
        public static int Share(Window owner,Settings s){
            var d=new Sheet(owner,"Ao vivo • "+Settings.Names[s.Provider],"Iniciar");
            d.Label("O áudio do microfone será transmitido e transcrito pelo provedor selecionado. Podem ocorrer cobranças. Use fones e evite informações privadas.");
            d.Label("Somente orientação. Ctrl+Alt+X encerra. Limite de "+Math.Min(s.Economy?60:120,s.Budget*10)+" segundos. Retomar inicia outra conexão.");
            d.Label("Para preparar uma tarefa, diga “Airi, tarefa, abrir a calculadora, fim do pedido”. O áudio será encerrado. Confira o texto no painel e pressione Enter para executar.");
            var share=d.Option("Também escolher uma janela para mostrar",false);
            return d.ShowDialog()==true?(share.IsChecked==true?2:1):0;
        }
        public static bool Preferences(Window owner,Settings s) {
            var d=new Sheet(owner,"Ajustes do Salto","Salvar");
            d.Label("IA para pedidos fora dos comandos locais");
            var provider=new ComboBox{ItemsSource=Settings.Names,SelectedIndex=s.Provider,Padding=new Thickness(6),Margin=new Thickness(0,0,6,3)};
            d.Panel.Children.Add(provider);
            int current=s.Provider;
            var keys=(string[])s.Keys.Clone(); var models=(string[])s.Models.Clone();
            var model=d.Field("Modelo",models[current],96);
            var key=new PasswordBox{Password=keys[current],Padding=new Thickness(7),MaxLength=512,Margin=new Thickness(0,0,5,3),
                Background=Art.Color("#102F54"),Foreground=Brushes.White,BorderBrush=Art.Color("#426B94"),IsEnabled=current<2};
            d.Label("Chave pessoal da API • dispensada no Ollama"); d.Panel.Children.Add(key);
            d.Label("As chaves ficam protegidas pela conta do Windows. Ollama requer serviço local na porta 11434 e modelo instalado. APIs externas podem cobrar por uso.");
            Action commit=delegate { keys[current]=key.Password.Trim(); models[current]=model.Text.Trim(); };
            provider.SelectionChanged+=delegate {
                commit(); current=provider.SelectedIndex;key.Password=keys[current];model.Text=models[current];key.IsEnabled=current<2;
            };
            var offline=d.Option("Offline • somente comandos locais e Ollama",s.Offline);
            var probe=new Button{Content="Testar conexão",Margin=new Thickness(0,6,8,4),Background=Art.Color("#0A588E")};
            var answer=new TextBlock{Margin=new Thickness(0,3,10,6),TextWrapping=TextWrapping.Wrap,FontSize=13};
            d.Panel.Children.Add(probe);d.Panel.Children.Add(answer);
            string instruction="Consulta o modelo no provedor selecionado, sem enviar conversa, janela ou áudio.";
            answer.Text=instruction;answer.Foreground=Art.Color("#BEDDFA");
            Action reset=delegate{answer.Text=instruction;answer.Foreground=Art.Color("#BEDDFA");};
            provider.SelectionChanged+=delegate{reset();};key.PasswordChanged+=delegate{reset();};
            model.TextChanged+=delegate{reset();};offline.Checked+=delegate{reset();};offline.Unchecked+=delegate{reset();};
            System.Threading.CancellationTokenSource pending=null;
            d.Closed+=delegate{if(pending!=null)pending.Cancel();};
            probe.Click+=async delegate{
                if(pending!=null)return;
                commit();
                var trial=new Settings{Provider=current,Keys=(string[])keys.Clone(),Models=(string[])models.Clone(),Offline=offline.IsChecked==true};
                var stop=new System.Threading.CancellationTokenSource();pending=stop;
                probe.IsEnabled=provider.IsEnabled=model.IsEnabled=key.IsEnabled=offline.IsEnabled=d.Ok.IsEnabled=false;
                answer.Foreground=Art.Color("#BEDDFA");answer.Text="Consultando "+Settings.Names[current]+"…";
                try{
                    string message=await System.Threading.Tasks.Task.Run(()=>new Brain(trial).TestConnection(stop.Token));
                    if(!stop.IsCancellationRequested){answer.Foreground=Art.Color("#86FFD7");answer.Text=message;}
                }catch(Exception ex){
                    if(!stop.IsCancellationRequested){
                        answer.Foreground=Art.Color("#FFCAAC");
                        answer.Text=ex is InvalidOperationException?Text.Mask(ex.Message):Conexao.Failure(ex,current);
                    }
                }finally{
                    pending=null;stop.Dispose();
                    probe.IsEnabled=provider.IsEnabled=model.IsEnabled=offline.IsEnabled=d.Ok.IsEnabled=true;key.IsEnabled=current<2;
                }
            };
            var economy=d.Option("Econômico • menos movimento, imagens e tokens",s.Economy);
            var budget=d.Range("Chamadas HTTP por tarefa • 10 s de voz por unidade",s.Budget,1,12,1);
            var ocr=d.Option("Incluir texto do OCR nas tarefas com IA",s.IncludeOcr);
            d.Label("O OCR é local. Ao autorizar a janela, o texto detectado também poderá ser enviado ao provedor escolhido.");
            var image=d.Option("Enviar imagem da janela à IA a cada etapa",s.IncludeImage);
            d.Label("Opcional. Requer um modelo com visão. A imagem inclui tudo que está visível na janela, sem ocultar dados privados. A autorização será pedida antes da tarefa. Conversar e comandos locais não usam esta opção.");
            var legacy=d.Option("Usar PrintWindow em vez da GPU",s.LegacyCapture);
            d.Label("Padrão • captura de janela por Direct3D 11. A alternativa é para incompatibilidade de hardware.");
            var quality=d.Range("Imagem • lado maior em pixels",s.Vision,640,1280,160);
            var speed=d.Range("Velocidade da Airi (%)",s.Speed,60,160,10);
            var google=d.Field("Modelo Gemini Live",s.GeminiLive,96);
            var open=d.Field("Modelo OpenAI Realtime",s.OpenLive,96);
            var input=d.Device(true,s.InputDevice);
            var output=d.Device(false,s.OutputDevice);
            var volume=d.Range("Volume da fala (%)",s.Volume,0,100,5);
            var info=d.Field("Preferências enviadas à IA • opcional",s.Memory,420);
            var show=d.Option("Mostrar Airi na área de trabalho",s.ShowAiri);
            d.Label("Tamanho da personagem");
            var size=new Slider{Minimum=90,Maximum=240,Value=s.Size,Margin=new Thickness(0,2,12,6),TickFrequency=10,IsSnapToTickEnabled=true};
            d.Panel.Children.Add(size);
            var reduce=d.Option("Reduzir movimento e consumo",s.Reduce);
            var top=d.Option("Manter painel acima das janelas",s.Top);
            var speak=d.Option("Ler o resultado com a voz do Windows",s.Speak);
            var history=d.Option("Lembrar os 15 últimos pedidos neste PC",s.Remember);
            d.Label("Desmarcar e salvar apaga o histórico. Ele não é enviado à IA.");
            var recent=s.History.Select((item,i)=>d.Field("Pedido "+(i+1)+" • esvazie para apagar",item,1600)).ToList();
            var routine=d.Field("Modo programação • apps separados por vírgula",s.Routine,200);
            d.Label("Até 6 apps: notas, calculadora, explorador, navegador, VS Code, Paint, YouTube.");
            d.Label("Ctrl+Alt+Espaço  •  fazer um pedido\nCtrl+Alt+S  •  mostrar ou recolher\nCtrl+Alt+X  •  interromper\nSalto 2.1.1 beta  |  IzzyTech");
            d.Validate=delegate {
                commit(); var parts=routine.Text.Split(',');
                if(parts.Length>6 || parts.Any(x=>Local.App(x)==null) || models[current].Length==0) {
                    MessageBox.Show(d,"Informe o modelo e revise os nomes dos apps da rotina.","Ajustes");return false;
                }
                return true;
            };
            if(d.ShowDialog()!=true) return false;
            s.Offline=offline.IsChecked==true;s.Economy=economy.IsChecked==true;
            s.IncludeImage=image.IsChecked==true;s.LegacyCapture=legacy.IsChecked==true;s.IncludeOcr=ocr.IsChecked==true;
            s.Vision=(int)quality.Value;s.Speed=(int)speed.Value;s.Budget=(int)budget.Value;
            s.GeminiLive=google.Text.Trim();s.OpenLive=open.Text.Trim();
            s.InputDevice=input.SelectedIndex-1;s.OutputDevice=output.SelectedIndex-1;s.Volume=(int)volume.Value;
            s.Provider=current;s.Keys=keys;s.Models=models;s.ShowAiri=show.IsChecked==true;s.Reduce=reduce.IsChecked==true;
            s.Speak=speak.IsChecked==true;s.Remember=history.IsChecked==true;s.Top=top.IsChecked==true;s.Size=(int)size.Value;
            s.Memory=info.Text.Trim();s.Routine=routine.Text.Trim();
            s.History=recent.Select(r=>Text.Mask(r.Text.Trim())).Where(r=>s.Remember&&r.Length>0).Take(15).ToList();
            return true;
        }
        public static string Quick(Window owner,Settings s) {
            string choice=null;
            var d=new Sheet(owner,"Comandos rápidos",null,"Fechar");
            Action<string> add=delegate(string cmd){
                var b=new Button{Content=Text.Short(cmd,44),ToolTip=cmd,Margin=new Thickness(0,2,8,2)};
                b.Click+=delegate{choice=cmd;d.DialogResult=true;};d.Panel.Children.Add(b);
            };
            d.Label("Escolha um pedido e pressione Enter.");
            if(s.Mode==3){
                d.Label("Conversar • a Airi responde sem acessar a tela.");
                foreach(string q in new[]{"Crie uma lista de tarefas para estudar Python","Me explique o que é uma API com um exemplo","Como organizar meu projeto no VS Code?"})add(q);
                d.ShowDialog();return choice;
            }
            d.Label("Pedidos locais • sem chave");
            foreach(string name in new[]{"Lista de compras: arroz, feijão e leite","Abra o Bloco de Notas e escreva: Olá, Airi!","Abra o VS Code e a calculadora","Onde fica o botão Ajuda?","Clique em Aplicar","Digite no campo Nome: Airi","Demonstração","Ler janela","Organizar pasta","Desfazer organização","Modo programação","Temporizador 5 minutos","Abrir calculadora","Que horas são?","Descanse","Volte"}) add(name);
            d.Label("Pedidos com IA");
            if(s.Mode==0)add("Crie um plano de estudos de Python para 7 dias");
            add("Resuma o que está nesta janela");
            add("Mostre como usar as opções desta janela");
            d.Label(Local.Help);
            if(s.Remember && s.History.Any()) {d.Label("Pedidos recentes");foreach(string cmd in s.History) add(cmd);}
            d.ShowDialog();return choice;
        }
    }
}
