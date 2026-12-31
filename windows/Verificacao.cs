using System;
using System.Windows.Automation;

namespace Salto {
    enum Evidence { Missing, WindowChanged, Verified }
    sealed class Effect {
        readonly ControlInfo target;
        readonly Decision action;
        readonly string original,expected,initial;
        readonly IntPtr hwnd;
        public readonly string Fingerprint;
        public Effect(IntPtr window,Decision d,ControlInfo item,string labels,string key){
            target=item;action=d;hwnd=window;original=labels;Fingerprint=key;
            initial=State();
            expected=Text.Key(d.esperado??"");
        }
        string State(){
            try{
                object p;
                if(target.Element.Current.IsPassword)return "";
                if(action.acao=="rolar"&&target.Element.TryGetCurrentPattern(ScrollPattern.Pattern,out p))
                    return "scroll "+((ScrollPattern)p).Current.VerticalScrollPercent;
                if(action.acao=="clicar"&&target.Element.TryGetCurrentPattern(TogglePattern.Pattern,out p))
                    return "toggle "+((TogglePattern)p).Current.ToggleState;
                if(action.acao=="clicar"&&target.Element.TryGetCurrentPattern(SelectionItemPattern.Pattern,out p))
                    return "select "+((SelectionItemPattern)p).Current.IsSelected;
            }catch(ElementNotAvailableException){}
            return "";
        }
        public Evidence Check(string current){
            try{
                if(action.acao=="digitar"){
                    object pattern;
                    if(!target.Element.Current.IsPassword&&target.Element.TryGetCurrentPattern(ValuePattern.Pattern,out pattern)
                        &&((ValuePattern)pattern).Current.Value==action.texto)return Evidence.Verified;
                    return Evidence.Missing;
                }
                if(action.acao=="mover"&&Native.GetForegroundWindow()==hwnd){
                    var p=System.Windows.Forms.Cursor.Position;
                    return target.Box.Contains(p.X,p.Y)?Evidence.Verified:Evidence.Missing;
                }
                var after=State();
                if(initial!=""&&after!="")return after==initial?Evidence.Missing:Evidence.Verified;
            }catch(ElementNotAvailableException){}
            return Compare(original,current,expected);
        }
        internal static Evidence Compare(string before,string after,string expected){
            if(expected.Length>1&&!Text.Key(before).Contains(expected))
                return Text.Key(after).Contains(expected)?Evidence.Verified:Evidence.Missing;
            return before==after?Evidence.Missing:Evidence.WindowChanged;
        }
    }
}
