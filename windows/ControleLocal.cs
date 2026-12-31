using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Salto {
    // The same consent, revalidation, cancellation and verification apply to local and AI actions.
    sealed class ControleLocal {
        sealed class Step {
            public string Action,Name,Value;
        }
        readonly List<Step> steps=new List<Step>();
        public bool PointOnly {get; private set;}
        public int Count {get{return steps.Count;}}
        int current;
        public void Advance(){current++;}
        const RegexOptions Flags=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
        static string Label(string x){
            return Text.Key(x.Trim().TrimEnd('.','!','?').Trim('"','“','”','«','»').Replace("&",""));
        }
        internal static bool Unsafe(string name){
            return Regex.IsMatch(Label(name),@"\b(exclu\w*|apagar|apague|remover|remova|delete|remove|erase|trash|limpar|clear|desinstalar|enviar|send|submit|publicar|postar|publish|comprar|buy|pagar|pay|confirmar|confirm|autorizar|permitir|allow|continuar|aceitar|accept|instalar|sair|fechar|close|salvar|save|baixar|download|aceito|sim|yes|ok|executar|run|terminal|desligar|reiniciar|formatar|restaurar)\b")||Session.Restricted(name);
        }
        public static ControleLocal Parse(string text){
            if(Regex.IsMatch(Text.Key(Pedido.Clean(text)),@"^mostre (?:como|os|as|me|o que|por que|quais|onde (?!fica))\b"))return null;
            var cmd=new ControleLocal();
            var parts=Regex.Split(Pedido.Clean(text),@"\s*,?\s+(?:e\s+)?(?:depois|em seguida)\s+",Flags);
            if(parts.Length>5)return null;
            foreach(string part in parts){
                var m=Regex.Match(part,@"^(?<cmd>clique|clica|clicar|selecione|selecionar|aperte|pressione|mostre onde fica|onde fica|aponte|mostre)(?:\s+(?:em|no|na|para))?(?:\s+(?:o|a))?(?:\s+(?:bot[aã]o|aba|op[cç][aã]o|campo))?\s+(?<name>.{1,85})$",Flags);
                if(m.Success){
                    bool point=Regex.IsMatch(m.Groups["cmd"].Value,@"^(mostre|onde|aponte)",Flags);
                    if(point&&parts.Length!=1)return null;
                    cmd.PointOnly=point;
                    cmd.steps.Add(new Step{Action="clicar",Name=Label(m.Groups["name"].Value),Value=""});
                    continue;
                }
                var fill=Regex.Match(part,@"^(?:digite|digitar|escreva|preencha)\s+(?:no\s+)?campo\s+(?<name>[^:]{1,85}?)\s*(?:\:|\s+com\s+)\s*(?<value>.+)$",Flags);
                if(!fill.Success)return null;
                string value=fill.Groups["value"].Value.Trim();
                if(value.Length==0||value.Length>1500||Text.Private(value))return null;
                cmd.steps.Add(new Step{Action="digitar",Name=Label(fill.Groups["name"].Value),Value=value});
            }
            if(cmd.steps.Any(s=>s.Name.Length==0))return null;
            return cmd;
        }
        public Decision Next(List<ControlInfo> list,Settings settings){
            if(current>=steps.Count)return new Decision{acao="concluir",texto="Etapas verificadas.",resumo=""};
            var s=steps[current];
            if(!PointOnly&&settings.Mode==0 && Unsafe(s.Name))
                throw new InvalidOperationException("Essa ação requer controle manual. Você pode pedir para eu apontar o botão.");
            var matches=list.Where(c=>Label(c.Label)==s.Name
                && (PointOnly||settings.Mode==2||(s.Action=="digitar"?c.Type=="Edit":
                    new[]{"Button","Hyperlink","MenuItem","ListItem","TreeItem","TabItem","RadioButton","CheckBox"}.Contains(c.Type)))).ToArray();
            if(matches.Length!=1)throw new InvalidOperationException(matches.Length==0?
                "Não encontrei um controle acessível com o nome “"+s.Name+"”. Confira o texto exato.":
                "Há mais de um controle com esse nome. Selecione-o manualmente.");
            var c0=matches[0];
            return new Decision{acao=s.Action,indice=c0.Id,texto=s.Value,esperado="",plano="",
                resumo=Text.Short((s.Action=="clicar"?(PointOnly||settings.Mode==2?"Aqui está ":"Clique em "):"Preencha ")+c0.Label,100)};
        }
    }
}
