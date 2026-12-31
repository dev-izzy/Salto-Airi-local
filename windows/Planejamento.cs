using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Automation;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Salto {
    sealed partial class Session {
        static string Labels(IEnumerable<ControlInfo> controls){
            return String.Join("\n",controls.Select(c=>c.Print()));
        }
        static void Replan(List<string> history,ref int attempts,string reason){
            history.Add(reason+" Replaneje sem repetir a ação incerta.");
            if(++attempts>2)throw new InvalidOperationException(reason+" Limite de correções atingido.");
        }
        async Task<string> Plan(string request,Func<string,string> question,Vision vision){
            var history=new List<string>();
            var blocked=new HashSet<string>();
            var cycles=new Steps();
            Effect pending=null;
            int failures=0;
            string plan="";
            bool uncertain=false,unverified=false;
            for(int turn=1;turn<=12;turn++){
                job.Check();
                int revision=job.Revision;
                job.Set(pending==null?Phase.PLANNING:Phase.VERIFYING);
                int slot=windows.IndexOf(activeWindow)+1;
                job.Say((pending==null?"Lendo janela ":"Verificando janela ")+slot+(OcrEnabled?" • OCR":""),turn,-1);
                if(pending!=null)activeWindow.AfterInteraction();
                activeWindow.Validate();
                string title=CheckWindow();
                var list=Read(handle,job,OcrEnabled||ImageEnabled);
                string labels=Labels(list);
                if(title!=CheckWindow())throw new InvalidOperationException("A janela mudou durante a leitura.");
                if(pending!=null){
                    Evidence evidence=pending.Check(title+"\n"+labels);
                    // Delay only for a UI that has not yet committed its effect.
                    for(int n=0;n<2&&evidence==Evidence.Missing;n++){
                        job.Wait(160*(n+1));
                        activeWindow.AfterInteraction();title=CheckWindow();
                        list=Read(handle,job,OcrEnabled||ImageEnabled);labels=Labels(list);
                        if(title!=CheckWindow())throw new InvalidOperationException("Mudança durante a verificação.");
                        evidence=pending.Check(title+"\n"+labels);
                    }
                    if(local!=null&&evidence!=Evidence.Verified)
                        throw new InvalidOperationException("Não consegui confirmar o resultado. Confira a janela antes de continuar.");
                    if(evidence==Evidence.Missing){
                        blocked.Add(pending.Fingerprint);
                        unverified=true;
                        Replan(history,ref failures,"Efeito não verificado em três leituras.");
                    }else if(evidence==Evidence.WindowChanged){
                        uncertain=true;
                        history.Add("A janela mudou. Confira o objetivo pelos controles.");
                    }else{
                        history.Add("Efeito observado localmente.");
                        job.Note("Efeito verificado na janela "+slot+".");
                    }
                    pending=null;
                }
                if(revision!=job.Revision)continue;
                string[] ocr=OcrEnabled?ReadVisual(title,vision):new string[0];
                string frame=null;
                if(ImageEnabled){
                    activeWindow.Validate();
                    frame=vision.Capture(handle,cfg,job,false);
                    activeWindow.Validate();
                }
                // Activity while observing invalidates the entire snapshot.
                job.Check();
                if(revision!=job.Revision)continue;
                Decision d;
                if(local!=null){
                    d=local.Next(list,cfg);
                    if(d.acao!="concluir"&&(local.PointOnly||cfg.Mode==2)){
                        var point=list.Single(x=>x.Id==d.indice);
                        job.Say(d.resumo,1,1);
                        job.Point(point.Box.X+point.Box.Width/2,point.Box.Y+point.Box.Height/2);
                        job.Wait(3000);return d.resumo;
                    }
                }else{
                var input=new JavaScriptSerializer().Serialize(new{
                    pedido=Text.Mask(request),preferencias=Text.Mask(cfg.Memory),janela=Text.Mask(title),ativa=slot,
                    autorizadas=windows.Select((w,i)=>new{destino=i+1,nome=w.Label}).ToArray(),
                    controles=labels,ocr=ocr,historico=history.Skip(Math.Max(0,history.Count-12)).ToArray(),plano=plan});
                job.Say("Pensando • janela "+slot,turn,-1);
                job.Set(Phase.THINKING);
                try{
                    if(frame!=null){
                        var visual=brain as IVisualPlanner;
                        if(visual==null)throw new InvalidOperationException("Este modelo não recebe imagens.");
                        d=await visual.See(input,frame,job).ConfigureAwait(false);
                    }else d=await brain.Think(input,job).ConfigureAwait(false);
                }
                catch(OperationCanceledException){
                    if(job.Token.IsCancellationRequested||revision==job.Revision)throw;
                    history.Add("O usuário assumiu o controle. Observe o estado atualizado.");continue;
                }
                }
                var watch=Stopwatch.StartNew();
                job.Check();
                if(revision!=job.Revision)continue;
                activeWindow.Validate();
                if(!String.IsNullOrWhiteSpace(d.plano)&&d.plano!=plan){
                    plan=Text.Mask(d.plano);
                    job.Note("Plano • "+plan);
                }
                if(d.acao=="concluir"){
                    string result=d.texto.Length>0?d.texto:d.resumo;
                    if(String.IsNullOrWhiteSpace(result))throw new FormatException("Sem resposta da IA.");
                    if(unverified)throw new InvalidOperationException("Há uma ação sem efeito confirmado. Confira o histórico e a janela.");
                    return Text.Short(uncertain?"A janela mudou. Confira o resultado manualmente.\n"+result:result,4000);
                }
                if(cfg.Mode==2)return d.resumo.Length>0?d.resumo:"Peça uma explicação da janela.";
                if(d.acao=="perguntar"){
                    job.Set(Phase.WAITING_USER);
                    var answer=question(d.texto);
                    if(String.IsNullOrWhiteSpace(answer))throw new InvalidOperationException("Pedido interrompido.");
                    history.Add("Pergunta: "+Text.Short(d.texto,500)+" • Resposta: "+Text.Mask(answer));continue;
                }
                string key=slot+"#"+d.acao+"#"+d.indice+"#"+d.destino;
                if(!cycles.Accept(key+"#"+Text.Short(labels,300)))
                    throw new InvalidOperationException("Ciclo de ações detectado.");
                if(d.acao=="esperar"){job.Wait(600);continue;}
                if(d.acao=="alternar"){
                    if(cfg.Mode!=0||d.destino<1||d.destino>windows.Count||slot==d.destino){
                        Replan(history,ref failures,"Escolha outra janela autorizada em Agir.");continue;
                    }
                    var next=Resolve(windows,d.destino);
                    if(!job.Confirm("Trocar de janela?",activeWindow.Label+"\n→ "+next.Label+"\n\n"+d.resumo))
                        throw new InvalidOperationException("Troca recusada.");
                    job.Set(Phase.EXECUTING);
                    try{Activate(next,revision);}
                    catch(RetryStep){history.Add("Troca interrompida. Observe novamente.");continue;}
                    history.Add(job.LastAction);
                    job.Set(Phase.VERIFYING);
                    continue;
                }
                var target=list.FirstOrDefault(x=>x.Id==d.indice);
                var dest=d.acao=="arrastar"?list.FirstOrDefault(x=>x.Id==d.destino):null;
                if(target==null||d.acao=="arrastar"&&(dest==null||dest==target)){
                    Replan(history,ref failures,"Controle ou destino ausente.");continue;
                }
                if(cfg.Mode==0&&d.acao!="mover"&&(ControleLocal.Unsafe(target.Label)||(dest!=null&&ControleLocal.Unsafe(dest.Label))))
                    throw new InvalidOperationException("Esse controle requer ação manual. Você pode usar o modo Ensinar.");
                string fingerprint=slot+"#"+d.acao+"#"+target.Type+"#"+target.Label;
                if(blocked.Contains(fingerprint)){
                    Replan(history,ref failures,"Repetição bloqueada. Use outro caminho ou peça ajuda.");continue;
                }
                string action=d.acao+" • "+target.Print()+(dest==null?"":" → "+dest.Print())+
                    (d.acao=="atalho"?" • "+d.texto:"")+(d.acao=="digitar"?"\nTexto: "+d.texto:"");
                job.Say(d.resumo.Length>0?d.resumo:d.acao,turn,-1);
                job.Point(target.Box.X+target.Box.Width/2,target.Box.Y+target.Box.Height/2);
                job.Wait(47000/cfg.Speed);
                if(job.Revision!=revision)continue;
                bool guide=cfg.Mode==1;
                var effect=new Effect(handle,d,target,title+"\n"+labels,fingerprint);
                if(!job.Confirm(guide?"Faça o passo e confirme":"Autorizar esta ação?",
                    "Janela "+slot+" • "+activeWindow.Label+"\n\n"+action+"\n\nAiri: "+d.resumo+
                    (String.IsNullOrWhiteSpace(d.esperado)?"":"\nEsperado: "+d.esperado)))
                    throw new InvalidOperationException("Interrompido por você.");
                if(job.Revision!=revision)continue;
                job.Set(Phase.EXECUTING);
                try{
                    if(!guide)Execute(d,target,dest,title,revision);
                }catch(RetryStep){
                    Replan(history,ref failures,"Alvo ou controle humano mudou.");continue;
                }catch(ElementNotAvailableException){
                    blocked.Add(fingerprint);unverified=true;
                    Replan(history,ref failures,"Controle removido durante a interação.");continue;
                }
                if(local!=null)local.Advance();
                pending=effect;
                job.Stats.DecisionMs=watch.ElapsedMilliseconds;
                job.Set(Phase.VERIFYING);
                job.LastAction=(guide?"Orientação confirmada":"Entrada solicitada")+" • janela "+slot+" • "+d.acao+" "+target.Print();
                job.Note(job.LastAction);history.Add(job.LastAction);
                job.Wait(22000/cfg.Speed);
            }
            throw new InvalidOperationException("Limite de etapas atingido. Confira a última ação.");
        }
    }
}
