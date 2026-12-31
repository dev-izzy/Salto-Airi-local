using System;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using System.Windows;
using System.Web.Script.Serialization;

namespace Salto {
    static class Native {
        [StructLayout(LayoutKind.Sequential)] struct LastInput {public uint size,time;}
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput data);
        public static uint InputStamp(){
            var data=new LastInput{size=8};
            if(!GetLastInputInfo(ref data))throw new InvalidOperationException("Não foi possível validar a entrada.");
            return data.time;
        }
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr w);
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h,out int id);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr h,StringBuilder txt,int n);
        [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h,int id,uint mods,uint key);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h,int id);
        [DllImport("user32.dll")] public static extern int GetWindowLong(IntPtr h,int index);
        [DllImport("user32.dll")] public static extern int SetWindowLong(IntPtr h,int index,int value);
        [DllImport("user32.dll")] public static extern void keybd_event(byte key,byte scan,uint flags,UIntPtr extra);
        public static string Title(IntPtr h) {
            var title=new StringBuilder(512);
            GetWindowText(h,title,title.Capacity);
            return title.ToString();
        }
        public static int Id(IntPtr h) { int id; GetWindowThreadProcessId(h,out id); return id; }
    }

    class ControlInfo {
        public AutomationElement Element;
        public Rect Box;
        public string Label,Type;
        public int Id;
        public bool Valid() {
            var c=Element.Current;
            return !c.IsOffscreen && c.IsEnabled && !c.IsPassword && Label==c.Name && c.BoundingRectangle==Box;
        }
        public string Print() {return Id+" "+Type+" "+Text.Short(Text.Mask(Label),85);}
    }

    sealed partial class Session {
        public static bool Restricted(string title) {
            return Regex.IsMatch(Text.Key(title),@"\b(passwords?|senhas?|nubank|itau|caixa|bradesco|santander|sicoob|sicredi|pagbank|pagseguro|mercado pago|picpay|gov\.br|banco|bank|banking|wallet|pagamento|pix|paypal|login|entrar|keepass\w*|1password|lastpass|bitwarden|dashlane|enpass|nordpass|exodus|ledger|terminal|windowsterminal|powershell|pwsh|cmd|regedit|wsl|conhost|mmc|bash|executar|run|autenticacao|verification|security|seguranca)\b");
        }
        readonly Job job;
        readonly Settings cfg;
        readonly IPlanner brain;
        IntPtr handle;
        int pid;
        string program;
        public Session(Settings settings,Job current,IPlanner planner=null) { cfg=settings;job=current;brain=planner??new Brain(cfg); }
        string CheckWindow() {
            job.Check();
            if(activeWindow!=null)return activeWindow.ReadTitle();
            var title=Native.Title(handle);
            if(!Native.IsWindowVisible(handle)||Native.IsIconic(handle)||Native.Id(handle)!=pid||title.Length==0||Restricted(program+" "+title))
                throw new InvalidOperationException("Janela indisponível ou protegida. Tarefa interrompida.");
            return title;
        }
        // Use accessibility labels only. Never get a field's value or a bitmap of the desktop.
        internal static List<ControlInfo> Read(IntPtr handle,Job job,bool strict=false) {
            var result=new List<ControlInfo>();
            var root=AutomationElement.FromHandle(handle);
            var walk=TreeWalker.ControlViewWalker;
            var pending=new Queue<AutomationElement>();
            pending.Enqueue(root);
            int count=0;
            var sw=Stopwatch.StartNew();
            while(pending.Count>0 && sw.ElapsedMilliseconds<2400 && result.Count<110 && count<750) {
                job.Check();
                var parent=pending.Dequeue();
                for(var el=walk.GetFirstChild(parent);el!=null && count++<750 && result.Count<110;el=walk.GetNextSibling(el)) {
                    job.Check();
                    if(sw.ElapsedMilliseconds>=2400) break;
                    var c=el.Current;
                    if(c.IsPassword) throw new InvalidOperationException("Há um campo de senha. Feche essa tela antes de continuar.");
                    if(c.IsOffscreen) continue;
                    pending.Enqueue(el);
                    string kind=c.ControlType.ProgrammaticName.Replace("ControlType.","");
                    if(!Regex.IsMatch(kind,"^(Button|Hyperlink|Edit|MenuItem|ListItem|TreeItem|TabItem|ComboBox|RadioButton|CheckBox|Text|List|Document)$")) continue;
                    var box=c.BoundingRectangle;
                    var name=c.Name??"";
                    if(box.IsEmpty||box.Width<2||box.Height<2 || (name.Length==0&&kind=="Text")) continue;
                    result.Add(new ControlInfo {Element=el,Box=box,Label=name,Type=kind,Id=result.Count+1});
                }
            }
            if(strict&&(pending.Count>0||sw.ElapsedMilliseconds>=2400||count>=750||result.Count>=110))
                throw new InvalidOperationException("Janela complexa demais para verificar. Use só o áudio.");
            return result;
        }
        void Execute(Decision d,ControlInfo item,ControlInfo dest,string title,int revision) {
            uint stamp=Native.InputStamp();
            job.Check();
            if(CheckWindow()!=title || !item.Valid() || revision!=job.Revision) throw new RetryStep();
            Native.SetForegroundWindow(handle);
            job.Wait(150);
            if(revision!=job.Revision)throw new RetryStep();
            if(Native.GetForegroundWindow()!=handle || CheckWindow()!=title || !item.Valid())
                throw new InvalidOperationException("A janela perdeu o foco. Nenhuma ação enviada.");
            var e=item.Element;
            Action guard=delegate {
                job.Check();
                if(job.Revision!=revision)throw new RetryStep();
                if(Native.InputStamp()!=stamp){
                    job.Pause(true);
                    job.Set(Phase.PAUSED);
                    job.Check();
                    throw new RetryStep();
                }
                if(Native.GetForegroundWindow()!=handle||title!=CheckWindow()||!item.Valid()||job.Revision!=revision||job.Paused||job.Token.IsCancellationRequested)
                    throw new InvalidOperationException("A tela mudou. Ação cancelada.");
            };
            if(new[]{"mover","direito","duplo","arrastar","atalho"}.Contains(d.acao))
                Pointer.Perform(d,item,dest,guard,job);
            else Apply(d,item.Type,e,guard);
        }
        internal static void Apply(Decision d,string type,AutomationElement e,Action guard) {
            object p;
            if(d.acao=="clicar") {
                if(e.TryGetCurrentPattern(InvokePattern.Pattern,out p)) {guard();((InvokePattern)p).Invoke();return;}
                if(e.TryGetCurrentPattern(SelectionItemPattern.Pattern,out p)) {guard();((SelectionItemPattern)p).Select();return;}
                if(e.TryGetCurrentPattern(TogglePattern.Pattern,out p)) {guard();((TogglePattern)p).Toggle();return;}
            }
            if(d.acao=="digitar"&&type=="Edit"&&e.TryGetCurrentPattern(ValuePattern.Pattern,out p)) {
                var edit=(ValuePattern)p;
                if(!edit.Current.IsReadOnly&&String.IsNullOrEmpty(edit.Current.Value)) {
                    guard();edit.SetValue(d.texto);return;
                }
            }
            if(d.acao=="rolar"&&e.TryGetCurrentPattern(ScrollPattern.Pattern,out p)) {
                guard();((ScrollPattern)p).Scroll(ScrollAmount.NoAmount,d.texto=="cima"?ScrollAmount.LargeDecrement:ScrollAmount.LargeIncrement);return;
            }
            throw new InvalidOperationException("Controle incompatível ou campo preenchido. Use Ensinar.");
        }
        class RetryStep:Exception {}
        string SelectWindow(){
            if(job.Pick!=null)return PickVisible();
            for(int n=4;n>=1;n--) { job.Say("Escolha a janela "+(windows.Count+1)+" · "+n+"s"); job.Wait(1000); }
            handle=Native.GetForegroundWindow(); pid=Native.Id(handle);
            if(handle==IntPtr.Zero||pid==Process.GetCurrentProcess().Id||pid<=0) throw new InvalidOperationException("Escolha outra janela durante a contagem.");
            using(var pr=Process.GetProcessById(pid)) program=pr.ProcessName;
            return CheckWindow();
        }
        public async Task<string> Share(Live live){
            string title=SelectWindow();
            if(!job.Confirm("Compartilhar áudio e imagem?",program+" • "+Text.Mask(title)+"\n\n"+Settings.Names[cfg.Provider]+" receberá o microfone e imagens da área interna desta janela, inclusive dados visíveis. Use uma janela sem informações privadas. Mudanças de título encerram a sessão."))
                throw new InvalidOperationException("Compartilhamento cancelado.");
            using(var vision=new Vision()){
                return await live.Run(delegate{
                    if(title!=CheckWindow())throw new InvalidOperationException("A janela mudou.");
                    Read(handle,job,true);
                    if(title!=CheckWindow())throw new InvalidOperationException("A janela mudou.");
                    string frame=vision.Capture(handle,cfg,job);
                    if(title!=CheckWindow())throw new InvalidOperationException("A janela mudou.");
                    return frame;
                }).ConfigureAwait(false);
            }
        }
    }
}
