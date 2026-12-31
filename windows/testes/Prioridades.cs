using System;
using System.Drawing;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Forms=System.Windows.Forms;
using System.Web.Script.Serialization;

namespace Salto {
    partial class Testes {
        sealed class Script:IPlanner {
            public int Calls;
            public Func<int,string,string> Next;
            public Task<Decision> Think(string input,Job job){
                string data=Next(++Calls,input);
                return Task.FromResult(Decision.Read(data));
            }
        }
        static void Finish(Task task){
            for(int i=0;i<650&&!task.IsCompleted;i++)Pump(30);
            if(!task.IsCompleted)throw new TimeoutException("Teste excedeu 19 segundos.");
        }
        static string PlanFixture(Job j,Script model,WindowPermit[] list,int mode=0,bool ocr=false){
            var s=new Session(new Settings{Provider=2,Mode=mode,IncludeOcr=ocr,LegacyCapture=compatibility},j,model);
            j.Changed=phase=>{if(phase==Phase.PAUSED){Console.WriteLine("Teste pausado por atividade externa.");j.Pause(false);}};
            var t=Task.Run(()=>s.RunApproved("Somente a janela de teste",x=>"ok",list));
            Finish(t);
            return t.GetAwaiter().GetResult();
        }
        static void Priority(){
            Check(Local.Kind("ler janela")=="ocr","Rota de OCR sem API");
            Check(Effect.Compare("antes","depois","recibo")==Evidence.Missing,"Mudanca irrelevante nao confirma meta");
            Check(Effect.Compare("antes","Recibo enviado","recibo")==Evidence.Verified,"Novo rotulo esperado");
            Check(Effect.Compare("antes","depois","")==Evidence.WindowChanged,"Distinguir efeito parcial");
            using(var b=new Bitmap(220,100))
            using(var g=Graphics.FromImage(b)){
                g.Clear(Color.White);
                var label=new Rectangle(50,30,110,20);
                Check(Vision.Outline(b,label).IsEmpty,"Sem borda falsa em area lisa");
                g.DrawRectangle(Pens.Black,20,20,160,40);
                Check(Vision.Outline(b,label).Contains(label),"Delimitar controle desenhado ao redor do texto");
            }
            using(var first=new Forms.Form{Text="Projeto alfa",Width=350,Height=220,ShowInTaskbar=false})
            using(var second=new Forms.Form{Text="Projeto beta",Width=410,Height=230,ShowInTaskbar=false})
            using(var font=new Font("Segoe UI",16)){
                var action=new Forms.Button{Text="Aplicar",Width=180,Height=70,Font=font};
                var label=new Forms.Label{Text="Pendente",Top=85,Width=220,Height=70,Font=font};
                int clicks=0;
                action.Click+=delegate{clicks++;label.Text="Finalizado";};
                second.Controls.Add(action);second.Controls.Add(label);
                first.Show();second.Show();first.Activate();Pump(220);
                Console.WriteLine("Primeira janela em foco antes do teste: "+(Native.GetForegroundWindow()==first.Handle));
                var a=new WindowPermit(first.Handle);var b=new WindowPermit(second.Handle);
                var windows=new[]{a,b};
                bool denied=false;
                try{Session.Resolve(windows,3);}catch(InvalidOperationException){denied=true;}
                Check(denied,"Recusar janela fora da lista");
                Check(ActivitySensor.Listen(first.Handle),"Registrar Raw Input mouse e teclado");
                Check(ActivitySensor.Listen(IntPtr.Zero),"Remover Raw Input");
                var j=Mock();j.MonitorInput=true;
                Check(!ActivitySensor.Observe(j,true)&&!j.Paused,"Ignorar atividade no consentimento");
                var pending=new Brain(new Settings{Provider=2},new HttpClient(new Stub{Wait=true})).Think("test",j);
                var sw=Stopwatch.StartNew();
                Check(ActivitySensor.Observe(j,false)&&j.Paused&&j.Revision==1,"Atividade simulada pausa e invalida revisao");
                Finish(pending);
                Check(pending.IsCanceled,"Cancelar HTTP pendente ao assumir controle");
                Console.WriteLine("Pausa e cancelamento de transporte simulado: {0:F2} ms",sw.Elapsed.TotalMilliseconds);
                j.Pause(false);
                Check(!j.Paused,"Retomar depois da atividade");
                string finish="{\"acao\":\"concluir\",\"texto\":\"Verificado\"}";
                var switcher=new Script{Next=(n,input)=>n==1?"{\"acao\":\"alternar\",\"destino\":2}":finish};
                j=Mock();j.Ask=(t,msg)=>false;
                bool refused=false;
                try{PlanFixture(j,switcher,windows);}catch(InvalidOperationException ex){refused=ex.Message.Contains("recusada");}
                Check(refused&&Native.GetForegroundWindow()!=second.Handle,"Recusa cancela troca antes do foco");
                var model=new Script{Next=delegate(int n,string input){
                    if(n==1)return "{\"acao\":\"alternar\",\"destino\":2,\"plano\":\"Trocar e aplicar\"}";
                    if(n==2){
                        if(!input.Contains("\"ativa\":2")||!input.Contains("Aplicar"))throw new Exception("Faltam controles do destino.");
                        return "{\"acao\":\"clicar\",\"indice\":999}";
                    }
                    if(n==3){
                        var m=Regex.Match(input,@"(\d+) Button Aplicar");
                        if(!m.Success||!input.Contains("Replaneje"))throw new Exception("Faltam instrucoes de replanejamento.");
                        return "{\"acao\":\"clicar\",\"indice\":"+m.Groups[1].Value+",\"esperado\":\"Finalizado\"}";
                    }
                    if(!input.Contains("Efeito observado"))throw new Exception("Falta verificacao.");
                    return finish;
                }};
                j=Mock();
                int approvals=0;j.Ask=(t,msg)=>{approvals++;return true;};
                Console.WriteLine("Ativacao solicitada no dispatcher: "+Native.SetForegroundWindow(first.Handle));
                Pump(120);
                var response=PlanFixture(j,model,windows);
                Check(response=="Verificado"&&approvals==2&&model.Calls==4&&clicks==1,"Troca real de foco, replanejamento, clique UIA e efeito verificado");
                Check(!j.MonitorInput,"Desarmar monitor ao sair");
                var describe=new Script{Next=delegate(int n,string input){
                    if(!input.Contains("OCR")&&!input.Contains("Texto •")&&!input.Contains("Região com borda"))throw new Exception("OCR vazio no contexto");
                    return finish;
                }};
                Check(PlanFixture(Mock(),describe,new[]{b},2,true)=="Verificado","OCR no contexto de Assistir com IA simulada");
                var repeat=new Script{Next=delegate(int n,string input){
                    var m=Regex.Match(input,@"(\d+) Button Aplicar");
                    return n<3?"{\"acao\":\"clicar\",\"indice\":"+m.Groups[1].Value+",\"esperado\":\"ausente\"}":finish;
                }};
                bool unknown=false;
                try{PlanFixture(Mock(),repeat,new[]{b});}catch(InvalidOperationException e){unknown=e.Message.Contains("efeito confirmado");}
                Check(unknown&&clicks==2,"Bloquear duplicata e conclusao sem efeito");
                second.Text="Outro projeto";denied=false;
                try{Session.Resolve(windows,2);}catch(InvalidOperationException){denied=true;}
                Check(denied,"Recusar janela autorizada renomeada");
                second.Close();first.Close();
            }
        }
    }
}
