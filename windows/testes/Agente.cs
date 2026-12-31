using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Net.Http;
using System.Web.Script.Serialization;
using Forms=System.Windows.Forms;
using Json=System.Collections.Generic.Dictionary<string,object>;

namespace Salto {
    partial class Testes {
        static void Fails(Action fn,string text){
            bool refused=false;
            try{fn();}catch(InvalidOperationException){refused=true;}
            Check(refused,text);
        }
        static void AgentTests() {
            var cfg=new Settings{Offline=true};
            var order=new List<string>();
            var command=Pedido.Parse("Airi, por favor, abra o Bloco de Notas e a calculadora");
            Check(command!=null&&command.Apps.Count==2,"Entender dois aplicativos numa frase");
            command.Run(Mock(),cfg,(app,j)=>order.Add(app));
            Check(String.Join(",",order)=="notepad.exe,calc.exe","Sequencia local ordenada em executor de teste");
            var cancel=Mock();cancel.Ask=(title,body)=>false;
            command.Run(cancel,cfg,(app,j)=>order.Add(app));
            Check(order.Count==2,"Recusar todos os passos antes de abrir");
            Check(Pedido.Parse("Abra o Paint e apague tudo")==null&&Pedido.Parse("Abra o Paint e cmd.exe")==null,"Recusar programa fora da lista");
            Fails(()=>Pedido.Parse("Abra o Paint e o YouTube").Run(Mock(),cfg,(a,j)=>order.Add(a)),"Impedir plano parcialmente online");
            var note=Pedido.Parse("Abra o Bloco de Notas e escreva: Olá, Airi!");
            Check(note.Draft=="Olá, Airi!","Preservar acentos e pontuacao");
            var list=Pedido.Parse("Lista de compras: arroz, feijão e leite");
            Check(list.Draft=="Lista de compras\r\n\r\n[ ] arroz\r\n[ ] feijão\r\n[ ] leite","Lista local em tres linhas");
            Check(Pedido.Parse("Airi, anote: estudar e depois abrir a calculadora").Draft=="estudar e depois abrir a calculadora","Conteudo literal sem executar outras tarefas");
            string file=null;
            note.Run(cancel,cfg,null,f=>file=f);
            Check(file==null&&!Directory.Exists(Path.Combine(Settings.Root,"Notas")),"Recusa da nota nao grava arquivo");
            note.Run(Mock(),new Settings{Mode=1},null,f=>file=f);
            Check(file==null,"Ensinar nao grava arquivo");
            note.Run(Mock(),cfg,null,f=>file=f);
            Check(file!=null&&File.ReadAllText(file)==note.Draft,"Conferir criaçao e releitura de TXT temporario");
            string original=file;
            list.Run(Mock(),cfg,null,f=>file=f);
            Check(original!=file&&File.ReadAllText(original)==note.Draft,"Preservar primeira nota");
            var data=new List<ControlInfo>{new ControlInfo{Label="Aplicar",Type="Button",Id=4},new ControlInfo{Label="Nome",Type="Edit",Id=6}};
            var task=ControleLocal.Parse("Airi, clique em Aplicar e depois digite no campo Nome: João");
            Check(task.Count==2&&task.Next(data,cfg).indice==4,"Encontrar botao pelo nome");
            task.Advance();
            var edit=task.Next(data,cfg);
            Check(edit.indice==6&&edit.texto=="João"&&edit.acao=="digitar","Encontrar campo pelo nome e preservar valor");
            Check(ControleLocal.Parse("Onde fica o botão Aplicar?").PointOnly,"Apontar sem autorizar clique");
            Fails(()=>ControleLocal.Parse("Clique em Excluir").Next(new List<ControlInfo>{new ControlInfo{Label="Excluir",Type="Button",Id=7}},cfg),"Acao sensivel recusada no modo local");
            data.Add(new ControlInfo{Label="Aplicar",Type="Button",Id=9});
            Fails(()=>ControleLocal.Parse("Clique em Aplicar").Next(data,cfg),"Recusar dois botoes com mesmo nome");
            Fails(()=>ControleLocal.Parse("Clique em Aplic").Next(data,cfg),"Recusar nome de controle parcial");
            Check(Live.Proposal("Airi, tarefa, abra o Paint, fim do pedido.")=="abra o Paint","Voz gera proposta para revisao");
            Check(Live.Proposal("Airi tarefa abrir calculadora")==null&&Live.Proposal("Airi, tarefa, Airi, pare, fim do pedido")==null,"Pedido incompleto e parada nao geram acao");
            var speech=new Live(new Settings(),Mock(),level=>{});
            var json=new JavaScriptSerializer();
            speech.Handle((Json)json.DeserializeObject("{\"serverContent\":{\"outputTranscription\":{\"text\":\"Airi tarefa teste fim do pedido\"}}}"),null);
            Check(speech.ProposedTask==null,"Ignorar fala da propria IA");
            foreach(string fragment in new[]{"Airi, tare","fa, abra o Paint, ","fim do pedido."})
                speech.Handle((Json)json.DeserializeObject("{\"serverContent\":{\"inputTranscription\":{\"text\":\""+fragment+"\"}}}"),null);
            Check(speech.ProposedTask=="abra o Paint","Reunir transcricao em fragmentos");
            for(int p=0;p<3;p++){
                var settings=new Settings{Provider=p};
                settings.Keys[p]="fake-test";
                var brain=new Brain(settings);
                Fails(()=>brain.Request("s","x","/9j/"),"Imagem desligada por padrao "+p);
                settings.IncludeImage=true;
                using(var r=brain.Request("system","pedido","/9j/")){
                    string body=r.Content.ReadAsStringAsync().Result;
                    Check(body.Contains(new[]{"inlineData","input_image","images"}[p])&&body.Contains("/9j/")&&!body.Contains("fake-test"),"Imagem no formato do provedor "+p);
                }
                settings.Mode=3;
                Fails(()=>brain.Request("s","x","/9j/"),"Bloquear imagem em Conversar "+p);
            }
            var chat=new Conversa();
            var model=new Script{Next=(n,msg)=>"{\"acao\":\"concluir\",\"texto\":\"Airi responde "+n+"\"}"};
            var talk=new Settings{Provider=2,Mode=3};
            Fails(()=>chat.Reply(talk,cancel,"pergunta",model).GetAwaiter().GetResult(),"Recusar conversa");
            Check(model.Calls==0,"Nenhuma consulta sem aprovacao");
            int approved=0;
            var agreed=Mock();agreed.Ask=(a,b)=>{approved++;return true;};
            for(int i=0;i<5;i++)chat.Reply(talk,agreed,"Teste numero "+i,model).GetAwaiter().GetResult();
            Check(chat.Count==4&&approved==1,"Quatro trocas em memoria com uma autorizacao");
            string final="";
            model.Next=delegate(int n,string msg){final=msg;return "{\"acao\":\"concluir\",\"texto\":\"fim\"}";};
            chat.Reply(talk,agreed,"continue",model).GetAwaiter().GetResult();
            Check(!final.Contains("Teste numero 0")&&final.Contains("Airi responde 5")&&!final.Contains("controles"),"Contexto recente sem dados da janela");
            model.Next=(n,msg)=>"{\"acao\":\"clicar\",\"indice\":1}";
            Fails(()=>chat.Reply(talk,agreed,"clique",model).GetAwaiter().GetResult(),"Chat rejeita tentativa de acao do modelo");
            string brief="Abra o Bloco de Notas e escreva uma lista de exercícios de Python";
            Check(Pedido.Parse(brief)==null&&Pedido.NeedsWriting(brief),"Pedido de redacao usa IA sem ler a janela");
            Check(ControleLocal.Parse("Mostre como usar as opções desta janela")==null,"Distinguir pergunta sobre janela de um nome de botao");
            var writer=new Script{Next=(n,request)=>"{\"acao\":\"concluir\",\"texto\":\"Meu rascunho\"}"};
            var draftJob=Mock();int confirms=0;draftJob.Ask=(a,b)=>++confirms==1;
            file=null;
            Conversa.WriteNote(cfg,draftJob,brief,writer,f=>file=f).GetAwaiter().GetResult();
            Check(confirms==2&&file==null,"Duas permissoes e cancelamento antes de criar o arquivo");
            Conversa.WriteNote(cfg,Mock(),brief,writer,f=>file=f).GetAwaiter().GetResult();
            Check(File.ReadAllText(file)=="Meu rascunho","Salvar apenas a resposta do modelo de teste");
            Settings.Save("ajustes.dat",new Settings{Mode=1});
            Check(Settings.OpenProfile().Mode==1,"Importar ajustes anteriores");
            Settings.Save(Settings.Profile,new Settings{Mode=3});
            Check(Settings.OpenProfile().Mode==3&&Settings.Load<Settings>("ajustes.dat").Mode==1,"Perfil 2.1 separado do original");
            chat.Clear();
            Check(chat.Count==0,"Novo chat limpa contexto");
        }

        sealed class ImageStub : IVisualPlanner {
            public string Frame;
            public Task<Decision> Think(string input,Job j){throw new Exception("Faltou imagem autorizada");}
            public Task<Decision> See(string input,string jpeg,Job job){
                Frame=jpeg;
                return Task.FromResult(Decision.Read("{\"acao\":\"concluir\",\"texto\":\"Recebi\"}"));
            }
        }
        static void PickerFixture(Desk w){
            // Restrict the picker test to a fixture owned by this test process.
            using(var form=new Forms.Form{Text="Projeto Airi QA",Width=300,Height=140,ShowInTaskbar=false}){
                form.Show();Pump(100);
                var permit=new WindowPermit(form.Handle);
                var field=typeof(Desk).GetField("run",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
                var method=typeof(Desk).GetMethod("Choose",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
                using(var fakeJob=Mock()){
                    field.SetValue(w,fakeJob);
                    bool noMatches=false;
                    var dispatcher=w.Dispatcher;
                    dispatcher.BeginInvoke(new Action(delegate{
                        Sheet sheet=w.OwnedWindows.OfType<Sheet>().Single();
                        var filter=sheet.Panel.Children.OfType<System.Windows.Controls.TextBox>().Single();
                        var panel=sheet.Panel.Children.OfType<System.Windows.Controls.StackPanel>().Single();
                        filter.Text="Ausente";
                        noMatches=!panel.Children.OfType<System.Windows.Controls.Button>().Any();
                        filter.Text="projeto airi";
                        var button=panel.Children.OfType<System.Windows.Controls.Button>().FirstOrDefault();
                        if(button==null){sheet.Close();return;}
                        button.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                    }),System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    try{
                        var result=(WindowPermit)method.Invoke(w,new object[]{fakeJob,new List<WindowPermit>{permit}});
                        Check(noMatches&&result==permit,"Filtrar e selecionar janela propria no seletor WPF");
                    }finally{field.SetValue(w,null);}
                }
                form.Close();
            }
        }
        static void DirectFixture(){
            using(var form=new Forms.Form{Text="Projeto Airi QA",Width=420,Height=200,ShowInTaskbar=false}){
                var check=new Forms.CheckBox{Text="Realçar",Width=125,Top=20,Left=20};
                var field=new Forms.TextBox{AccessibleName="Apelido",Top=72,Left=20,Width=220};
                form.Controls.Add(check);form.Controls.Add(field);
                form.Show();form.Activate();Pump(180);
                var permit=new WindowPermit(form.Handle);
                var s=new Settings{Provider=2,Mode=0,Offline=true,IncludeImage=true,IncludeOcr=true,LegacyCapture=compatibility};
                int approvals=0;
                var j=Mock();j.Ask=(t,msg)=>{approvals++;return true;};
                j.Changed=phase=>{if(phase==Phase.PAUSED)j.Pause(false);};
                var session=new Session(s,j,new Script{Next=(n,input)=>{throw new Exception("IA indevida");}});
                var task=Task.Run(()=>session.RunApproved("teste",q=>"",new[]{permit},ControleLocal.Parse("Clique em Realçar e depois digite no campo Apelido: Airi")));
                Finish(task);
                Check(task.GetAwaiter().GetResult().Contains("verificadas")&&approvals==2&&check.Checked&&field.Text=="Airi","Duas acoes locais reais e verificadas em formulario proprio");
                Check(j.Stats.Frames==0&&j.Stats.Calls==0,"Plano local sem captura ou IA mesmo com visao ativada");
                s.Mode=2;s.IncludeOcr=false;
                var mock=new ImageStub();
                var image=Task.Run(()=>new Session(s,Mock(),mock).RunApproved("descrever",q=>"",new[]{permit}));
                Finish(image);
                Check(image.GetAwaiter().GetResult()=="Recebi"&&Convert.FromBase64String(mock.Frame)[0]==255,"JPEG de janela propria chega ao modelo visual simulado");
                form.Close();
            }
        }
    }
}
