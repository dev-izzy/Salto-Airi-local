using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Salto {
    static class Local {
        public const string Help="Anote: minha ideia  •  Abra as Notas e a Calculadora\nClique em Aplicar  •  Onde fica o botão Ajuda?\nDigite no campo Nome: Airi  •  Conversar para perguntas\nLer janela  •  Demonstração  •  Organizar pasta  •  Desfazer organização\nQue horas são?  •  Temporizador 2 minutos\nAbrir calculadora  •  Abrir notas  •  Abrir explorador\nAbrir VS Code  •  Abrir navegador  •  Pesquisar por…\nLocalizar arquivo nome  •  Aumentar volume  •  Diminuir volume\nModo programação  •  Descanse  •  Volte\nAbrir gerenciador de tarefas · Abrir painel de controle";
        public static string App(string key) {
            key=Regex.Replace(Text.Key(key),@"^(?:(?:abra|abrir|abre|inicie|iniciar) )?(?:(?:o|a) )?","");
            switch(key) {
                case "calculadora": case "calc": return "calc.exe";
                case "notas": case "notepad": case "bloco de notas": return "notepad.exe";
                case "explorador": case "explorador de arquivos": case "arquivos": return "explorer.exe";
                case "gerenciador de tarefas": case "task manager": return "taskmgr.exe";
                case "painel de controle": return "control.exe";
                case "paint": return "mspaint.exe";
                case "youtube": return "https://www.youtube.com/";
                case "navegador": case "google": return "https://www.google.com/";
                case "vs code": case "vscode": case "visual studio code": return "Code.exe";
                default: return null;
            }
        }
        public static string Kind(string key) {
            if(key.StartsWith("localizar arquivo ")) return "find";
            if(key=="aumentar volume"||key=="diminuir volume"||key=="silenciar volume") return "volume";
            if(App(key)!=null) return "app";
            if(Regex.IsMatch(key,@"^(?:pesquise|pesquisa|pesquisar|busque|buscar) .+")) return "search";
            if(Regex.IsMatch(key,@"^(?:organiza|organizar|organize)(?: (a |os |meus |minha )?(pasta|downloads|area de trabalho|arquivos|fotos))?$")) return "organize";
            if(Regex.IsMatch(key,@"^(desfazer|desfaca)( organizacao)?$")) return "undo";
            if(Regex.IsMatch(key,@"^(timer|temporizador|cronometro) (de )?\d{1,4}( (s|min|segundos?|minutos?))?$")) return "timer";
            switch(key) {
                case "modo programacao": case "rotina": case "ative o modo programacao": return "routine";
                case "ler janela": case "ler tela": case "ocr": return "ocr";
                case "demonstracao": case "teste": case "demo": return "demo";
                case "que horas sao": case "horas": case "data": case "hora": return "time";
                case "ajuda": case "comandos": return "help";
                case "oi": case "ola": case "oi airi": return "hi";
                default: return "ai";
            }
        }
        internal static void Open(string target,Job job) {
            if(target=="Code.exe") {
                var paths=new[]{Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs","Microsoft VS Code","Code.exe"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"Microsoft VS Code","Code.exe")};
                target=paths.FirstOrDefault(File.Exists);
                if(target==null) throw new InvalidOperationException("VS Code não encontrado nas pastas padrão.");
            } else if(target=="explorer.exe") target=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),target);
            else if(!target.StartsWith("https://")) target=Path.Combine(Environment.SystemDirectory,target);
            job.Check();
            using(var process=Process.Start(new ProcessStartInfo(target){UseShellExecute=target.StartsWith("https://")})) {}
        }
        public static string Run(Job j, Settings s,string request,string dir) {
            var key=Text.Key(request);
            var k=Kind(key);
            bool guide=s.Mode!=0;
            j.Check();
            if(s.Offline && (k=="search" || (App(key)??"").StartsWith("https:") || k=="routine" && s.Routine.Split(',').Any(a=>(App(a)??"").StartsWith("https:"))))
                throw new InvalidOperationException("Navegação desativada no modo offline.");
            switch(k) {
                case "find":
                    if(guide) return "Abra a pasta e use a busca do Explorador.";
                    var term=key.Substring("localizar arquivo ".Length);
                    var matches=new List<string>();
                    foreach(var file in new DirectoryInfo(dir).EnumerateFiles()){
                        j.Check();
                        if((file.Attributes&(FileAttributes.Hidden|FileAttributes.System|FileAttributes.ReparsePoint))==0 && Text.Key(file.Name).Contains(term)) matches.Add(file.Name);
                        if(matches.Count==50) break;
                    }
                    return matches.Count==0?"Nenhum arquivo encontrado.":String.Join("\n",matches);
                case "volume":
                    if(guide)return "Use as teclas de volume do teclado.";
                    byte vk=(byte)(key=="aumentar volume"?175:key=="diminuir volume"?174:173);
                    j.Check();Native.keybd_event(vk,0,0,UIntPtr.Zero);Native.keybd_event(vk,0,2,UIntPtr.Zero);
                    return "Comando de volume enviado.";
                case "app":
                    if(guide) return "Use o menu Iniciar para abrir o app ou acesse "+App(key)+".";
                    Open(App(key),j); return "Abertura solicitada.";
                case "routine":
                    var names=s.Routine.Split(',').Select(a=>a.Trim()).ToArray();
                    if(names.Length>6 || names.Any(a=>App(a)==null)) return "Revise os apps da rotina nos ajustes.";
                    if(guide) return "Abra, em ordem: "+s.Routine;
                    if(!j.Confirm("Modo programação","Abrir estes aplicativos?\n"+s.Routine)) return "Rotina cancelada.";
                    for(int i=0;i<names.Length;i++) {
                        j.Say("Abrindo "+names[i],i,names.Length);
                        Open(App(names[i]),j); j.Wait(350);
                    }
                    return "Aberturas solicitadas.";
                case "search":
                    var q=Regex.Replace(request,@"^\S+\s+(?:por\s+)?","",RegexOptions.IgnoreCase);
                    if(guide) return "No navegador, digite na barra de pesquisa: "+q;
                    if(j.Confirm("Pesquisar no Google","Abrir o navegador e pesquisar por:\n"+q)) {
                        Open("https://www.google.com/search?q="+Uri.EscapeDataString(q),j);
                        return "Pesquisa solicitada ao navegador.";
                    }
                    return "Pesquisa cancelada.";
                case "organize": case "undo":
                    if(guide) return "Em Agir, escolha Organizar pasta e confira a lista antes de mover. Desfazer restaura o último lote.";
                    return Files.Run(j,dir,k=="undo");
                case "time": return DateTime.Now.ToString("HH:mm  •  dd/MM/yyyy");
                case "timer":
                    int sec=Math.Max(1,Math.Min(86400,Int32.Parse(Regex.Match(key,@"\d+").Value)*(Regex.IsMatch(key,@" s")?1:60)));
                    for(int i=0;i<sec;i++) {j.Say(TimeSpan.FromSeconds(sec-i).ToString(),i,sec);j.Wait(1000);}
                    System.Media.SystemSounds.Asterisk.Play(); return "Tempo esgotado!";
                case "hi": return "Oi! Sou a Airi. Clique em … para ver os comandos.";
                case "demo":
                    string[] steps={"Este é o microfone.","Aqui você pausa.","Aqui você para.","Veja os atalhos aqui.","Aqui ficam os ajustes."};
                    for(int i=0;i<steps.Length;i++) {
                        j.Say(steps[i],i,steps.Length);
                        j.Point(-1,i); j.Wait(1600);
                    }
                    return "Tudo pronto. É sua vez!";
                default: j.Note(Help);return "Veja os comandos em Detalhes.";
            }
        }
    }
}
