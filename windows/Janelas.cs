using System;
using System.Diagnostics;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Salto {
    sealed class WindowPermit {
        public readonly IntPtr Handle;
        public readonly int Pid;
        public readonly string App;
        public string Title {get;private set;}
        readonly long started;
        public WindowPermit(IntPtr handle){
            Handle=handle;Pid=Native.Id(handle);
            if(Pid<=0||handle==IntPtr.Zero)throw new InvalidOperationException("Nenhuma janela válida.");
            using(var p=Process.GetProcessById(Pid)){
                App=p.ProcessName;started=p.StartTime.ToUniversalTime().Ticks;
            }
            Title=ReadTitle();
        }
        public string ReadTitle(){
            string current=Native.Title(Handle);
            if(!Native.IsWindowVisible(Handle)||Native.IsIconic(Handle)||Native.Id(Handle)!=Pid||
                String.IsNullOrWhiteSpace(current)||Session.Restricted(App+" "+current)||Text.Private(current))
                throw new InvalidOperationException("Janela indisponível ou protegida.");
            return current;
        }
        public void Validate(){
            if(ReadTitle()!=Title)throw new InvalidOperationException("Título alterado. Autorize a janela novamente.");
            using(var p=Process.GetProcessById(Pid))
                if(p.StartTime.ToUniversalTime().Ticks!=started)throw new InvalidOperationException("Aplicativo reiniciado.");
        }
        public void AfterInteraction(){Title=ReadTitle();}
        public string Label {get{return App+" • "+Text.Short(Text.Mask(Title),128);}}
    }
    sealed partial class Session {
        readonly List<WindowPermit> windows=new List<WindowPermit>();
        WindowPermit activeWindow;
        void Use(WindowPermit target){
            target.Validate();activeWindow=target;
            handle=target.Handle;pid=target.Pid;program=target.App;
        }
        internal static WindowPermit Resolve(IList<WindowPermit> slots,int destination){
            if(destination<=0||destination>slots.Count)throw new InvalidOperationException("Janela não autorizada.");
            var target=slots[destination-1];
            target.Validate();return target;
        }
        internal void Activate(WindowPermit target,int revision){
            job.Check();
            target.Validate();
            if(job.Revision!=revision||job.Paused||job.Token.IsCancellationRequested)throw new RetryStep();
            Native.SetForegroundWindow(target.Handle);
            for(int n=0;n<10&&Native.GetForegroundWindow()!=target.Handle;n++)job.Wait(30);
            if(job.Revision!=revision)throw new RetryStep();
            if(Native.GetForegroundWindow()!=target.Handle)
                throw new InvalidOperationException("O Windows não permitiu trocar o foco. Nenhuma entrada enviada. Coloque a janela autorizada em primeiro plano e inicie a tarefa novamente.");
            Use(target);
            job.LastAction="Foco verificado • "+target.Label;
            job.Note(job.LastAction);
        }
        public string LocalRead(){
            string title=SelectWindow();
            if(!job.Confirm("Ler texto localmente?",Text.Mask(title)+"\n\nO OCR do Windows vai ler a área interna da janela. Nada será enviado à IA. Não prossiga com dados privados."))
                throw new InvalidOperationException("Leitura cancelada.");
            using(var vision=new Vision()){
                job.Say("Lendo texto no Windows…");
                Read(handle,job,true);
                var labels=ReadVisual(title,vision);
                return labels.Length==0?"Nenhum texto reconhecido.":"OCR local • "+labels.Length+" regiões\n\n"+String.Join("\n",labels);
            }
        }
        string[] ReadVisual(string title,Vision vision){
            if(title!=CheckWindow())throw new InvalidOperationException("A janela mudou antes da captura.");
            var labels=vision.Recognize(handle,cfg,job);
            if(title!=CheckWindow())throw new InvalidOperationException("A janela mudou durante o OCR.");
            return labels.Select(l=>l.Description()).ToArray();
        }
        ControleLocal local;
        bool OcrEnabled { get { return local==null&&cfg.IncludeOcr; } }
        bool ImageEnabled { get { return local==null&&cfg.IncludeImage; } }
        public async Task<string> Run(string request,Func<string,string> question,ControleLocal direct=null){
            local=direct;
            int answer;
            do{
                string title=SelectWindow();
                var permit=new WindowPermit(handle);
                if(permit.Title!=title||windows.Any(w=>w.Handle==handle))
                    throw new InvalidOperationException("Janela alterada ou já autorizada.");
                string consent=local!=null?permit.Label+"\n\nVou procurar os controles pelo nome no Windows. Nada será enviado à IA. "+
                    (local.PointOnly||cfg.Mode!=0?"Você mantém o controle.":"Cada ação exige confirmação.")+"\n\n"+Text.Mask(request):
                    permit.Label+"\n\n"+Settings.Names[cfg.Provider]+" receberá o pedido, preferências, títulos autorizados e rótulos da janela em uso, inclusive após navegar."+
                    (OcrEnabled?" Também será enviado o texto reconhecido por OCR local.":"")+
                    (ImageEnabled?"\n\nATENÇÃO • IMAGENS ATIVADAS\nO modelo receberá uma imagem da área interna desta janela a cada consulta, incluindo dados visíveis sem ocultação.":"")+
                    "\n\nEvite dados privados. Até "+cfg.Budget+" chamadas, com possível cobrança."+
                    (cfg.Mode==0?" Cada ação ou troca de foco exige aprovação. Mover o mouse ou digitar pausa o agente.":"");
                job.Set(Phase.WAITING_USER);
                answer=job.Authorize(consent,local==null&&cfg.Mode==0&&windows.Count<3);
                job.Check();
                if(answer==0)throw new InvalidOperationException("Leitura cancelada.");
                permit.Validate();windows.Add(permit);
            }while(answer==2&&windows.Count<4);
            return await RunApproved(request,question,windows.ToArray()).ConfigureAwait(false);
        }
        internal async Task<string> RunApproved(string request,Func<string,string> question,WindowPermit[] approved,ControleLocal localPlan=null){
            if(localPlan!=null)local=localPlan;
            if(approved.Length<1||approved.Length>4||approved.Select(w=>w.Handle).Distinct().Count()!=approved.Length)
                throw new InvalidOperationException("Lista de janelas inválida.");
            windows.Clear();windows.AddRange(approved);
            foreach(var w in windows)w.Validate();
            Use(windows[0]);
            job.MonitorInput=cfg.Mode==0&&(local==null||!local.PointOnly);
            try{
                using(var vision=new Vision())return await Plan(request,question,vision).ConfigureAwait(false);
            }finally{job.MonitorInput=false;}
        }
    }
}
