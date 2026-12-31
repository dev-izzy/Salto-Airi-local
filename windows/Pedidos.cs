using System;
using System.Linq;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Salto {
    // Only recognize complete local requests. Text after a note command is data, never a new action.
    sealed class Pedido {
        const RegexOptions Flags=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant|RegexOptions.Singleline;
        const string Notas=@"(?:bloco\s+de\s+notas|notepad|notas)";
        const string Abrir=@"(?:abra|abre|abrir|inicie|iniciar)";
        public readonly List<string> Apps=new List<string>();
        public string Draft;
        internal static string Clean(string s) {
            return Regex.Replace(s.Trim(),@"^(?:(?:airi|airí|aíri|ayri|aire|a iri|ai ri|iri|eiri|hairi)[,:\s]+)?(?:por favor[,:\s]+)?(?:(?:voc[eê]\s+)?(?:pode|poderia|consegue)\s+)?","",Flags).Trim();
        }
        static string Literal(string text) {
            string t=text.Trim();
            if(t.Length>=2 && ((t[0]=='"'&&t.Last()=='"')||(t[0]=='“'&&t.Last()=='”')))
                t=t.Substring(1,t.Length-2);
            return t.Replace("\r\n","\n").Replace("\r","\n").Replace("\n","\r\n");
        }
        public static bool NeedsWriting(string request) {
            string text=Text.Key(Clean(request));
            return Regex.IsMatch(text,@"^(?:(?:abra|abre|abrir)\s+(?:o\s+)?(?:notepad|bloco de notas|notas)\s+e\s+)?(?:escreva|escrever|crie|monte|faca|gere|redija)\s+(?:no bloco de notas\s+)?(?:um |uma |o |a )?(?:lista|poema|redacao|historia|texto|carta|resumo|mensagem|roteiro|email|e-mail|plano|cronograma|checklist|rascunho|conto)\b");
        }
        public static Pedido Parse(string request) {
            string text=Clean(request);
            var note=Regex.Match(text,@"^(?:"+Abrir+@"\s+(?:o\s+)?"+Notas+@"\s*,?\s+(?:e\s+)?(?:depois\s+)?(?:escreva|escreve|escrever|digite|digita|digitar|anote|coloque)|(?:anote|anota|anotar)(?:\s+(?:no|nas)\s+"+Notas+@")?|(?:crie|criar|faça|faca)\s+(?:uma\s+)?nota|(?:escreva|digite)\s+(?:no|nas)\s+"+Notas+@")\s*(?:[:\-]\s*|\s+)(?<data>.+)$",Flags);
            string content=note.Success?note.Groups["data"].Value.Trim():text;
            var list=Regex.Match(content,@"^(?:(?:fa[cç]a|monte|crie|criar|fazer)\s+)?(?:uma\s+)?lista(?:\s+de\s+(?<title>[^:\r\n]{1,55}?))?\s*:\s*(?<items>.+)$",Flags);
            if(list.Success){
                var items=Regex.Split(list.Groups["items"].Value,@"\s*(?:[,;\r\n]+|\s+e\s+)\s*",Flags).Select(x=>x.Trim()).Where(x=>x.Length>0).ToArray();
                if(items.Length==0)return null;
                string title=list.Groups["title"].Value.Trim();
                return new Pedido{ Draft="Lista"+(title.Length>0?" de "+title:"")+"\r\n\r\n"+String.Join("\r\n",items.Select(x=>"[ ] "+x)) };
            }
            if(note.Success) {
                // Requests for original writing belong to the model. Only quote or transcribe literal content.
                if(NeedsWriting(text)
                    && !note.Value.Substring(0,note.Groups["data"].Index).Contains(":"))return null;
                var value=Literal(content);
                return String.IsNullOrWhiteSpace(value)?null:new Pedido{Draft=value};
            }
            if(!Regex.IsMatch(text,"^"+Abrir+@"\s+",Flags))return null;
            var parts=Regex.Split(text,@"(?:\s*,\s*|\s+e\s+(?:depois\s+)?|\s+depois\s+)",Flags);
            if(parts.Length<2||parts.Length>6)return null;
            var plan=new Pedido();
            foreach(var part in parts){
                string app=Local.App(Regex.Replace(part,@"^as\s+notas$","notas",Flags));
                if(app==null || plan.Apps.Contains(app)) return null;
                plan.Apps.Add(app);
            }
            return plan;
        }
        static string Name(string app) {
            switch(app) {
                case "notepad.exe": return "Bloco de Notas";
                case "calc.exe": return "Calculadora";
                case "mspaint.exe": return "Paint";
                case "taskmgr.exe": return "Gerenciador de Tarefas";
                case "control.exe": return "Painel de Controle";
                case "Code.exe": return "Visual Studio Code";
                case "explorer.exe": return "Explorador de Arquivos";
                default: return app;
            }
        }
        public string Run(Job j,Settings cfg,Action<string,Job> launch=null,Action<string> openNote=null){
            j.Check();
            if(Draft!=null) {
                if(cfg.Mode!=0)return "Abra o Bloco de Notas, crie um documento e escreva o seguinte texto.\n\n"+Draft;
                if(Text.Private(Draft))throw new InvalidOperationException("Remova chaves ou senhas da nota.");
                string dir=Path.Combine(Settings.Root,"Notas");
                string file=Path.Combine(dir,"Nota-"+DateTime.Now.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,6)+".txt");
                if(!j.Confirm("Criar nota no Windows?","Vou salvar um novo TXT em texto simples e abri-lo no Bloco de Notas.\n\n"+file+"\n\n"+Draft))
                    return "Nenhuma nota criada.";
                j.Set(Phase.EXECUTING);
                j.Say("Salvando a nota",0,2);
                j.Check();
                Directory.CreateDirectory(dir);
                if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0)throw new InvalidOperationException("A pasta de notas precisa ser local.");
                j.Check();
                using(var f=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                using(var w=new StreamWriter(f,new UTF8Encoding(true)))w.Write(Draft);
                j.Note("Arquivo criado em "+file);
                j.Set(Phase.VERIFYING);
                if(File.ReadAllText(file)!=Draft)throw new IOException("Texto não verificado.");
                j.Say("Abrindo no Bloco de Notas",1,2);j.Check();
                try{
                    if(openNote!=null)openNote(file);
                    else using(Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"notepad.exe"),"\""+file+"\""){UseShellExecute=false})){}
                }catch(System.ComponentModel.Win32Exception){return "Nota salva. Abra manualmente o arquivo em "+file;}
                j.Say("Nota salva",2,2);
                return "Nota salva e conferida.";
            }
            if(Apps.Count==0)throw new InvalidOperationException("Plano vazio.");
            string instructions=String.Join("\n",Apps.Select((a,i)=>(i+1)+". Abrir "+Name(a)));
            if(cfg.Mode!=0)return instructions;
            if(cfg.Offline&&Apps.Any(a=>a.StartsWith("https:")))throw new InvalidOperationException("Navegação desativada no modo offline.");
            if(!j.Confirm("Abrir "+Apps.Count+" aplicativos?",instructions))return "Nenhum aplicativo aberto.";
            j.Set(Phase.EXECUTING);
            for(int i=0;i<Apps.Count;i++){
                j.Say("Abrindo "+Name(Apps[i]),i,Apps.Count);j.Check();
                if(launch==null)Local.Open(Apps[i],j);else launch(Apps[i],j);
                j.Note("Abertura solicitada • "+Name(Apps[i]));
                if(i<Apps.Count-1)j.Wait(220);
            }
            return "Solicitei a abertura de "+Apps.Count+" aplicativos.";
        }
    }
}
