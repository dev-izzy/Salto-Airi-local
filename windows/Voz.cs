using System;
using System.Linq;
using System.Speech.Recognition;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Salto {
    partial class Desk {
        SpeechRecognitionEngine recognizer;
        int generation;
        bool starting;
        void EndInput(){
            generation++;starting=false;
            var old=recognizer;recognizer=null;
            if(old!=null){
                Task.Run(delegate{try{old.RecognizeAsyncCancel();}catch{}finally{old.Dispose();}});
                Wave(false);
            }
            Btn("Mic").Foreground=Art.Color("#DEF3FF");
            Btn("Live").IsEnabled=run==null;
            if(run==null)stop.IsEnabled=false;
        }
        async void VoiceInput(){
            if(live)return;
            if(starting||recognizer!=null){EndInput();status.Text="Ditado encerrado";return;}
            var d=new Sheet(this,"Ditado • português","Ativar");
            d.Label("O Salto usará o microfone padrão para preencher o pedido. Confira o texto e pressione Enter. Diga Airi, pare para interromper.");
            d.Label(cfg.Offline?"Requer reconhecimento pt-BR instalado.":"Se faltar reconhecimento local, será aberto o ditado do Windows (Win+H), que pode usar serviços online e tem controle de microfone próprio.");
            var current=run;
            if(d.ShowDialog()!=true||live||closing||current!=run)return;
            int version=++generation;starting=true;Silence();
            Btn("Live").IsEnabled=false;stop.IsEnabled=true;
            try{
                var engine=await Task.Run(delegate{
                    var info=SpeechRecognitionEngine.InstalledRecognizers().FirstOrDefault(x=>x.Culture.Name=="pt-BR");
                    if(info==null)return null;
                    var r=new SpeechRecognitionEngine(info);
                    try{
                        r.LoadGrammar(new DictationGrammar());
                        r.EndSilenceTimeout=TimeSpan.FromMilliseconds(800);
                        r.SetInputToDefaultAudioDevice();
                        return r;
                    }catch{r.Dispose();throw;}
                });
                if(generation!=version){if(engine!=null)engine.Dispose();return;}
                starting=false;
                if(engine==null){EndInput();Dictate();return;}
                recognizer=engine;
                engine.AudioLevelUpdated+=(o,e)=>Dispatcher.BeginInvoke(new Action(()=>{
                    if(generation==version)DrawLevel(e.AudioLevel);
                }));
                engine.SpeechRecognized+=(o,e)=>Dispatcher.BeginInvoke(new Action(()=>{
                    if(generation!=version)return;
                    if(Live.Halt(e.Result.Text)){Stop();return;}
                    entry.Text=Text.Short((entry.Text+" "+e.Result.Text).Trim(),1600);
                    entry.CaretIndex=entry.Text.Length;
                }));
                engine.RecognizeCompleted+=(o,e)=>Dispatcher.BeginInvoke(new Action(()=>{
                    if(generation==version){EndInput();status.Text="Confira o ditado";}
                }));
                Btn("Mic").Foreground=Art.Color("#5AFFBA");
                status.Text="Ouvindo • ditado local";entry.Focus();Wave(false);
                engine.RecognizeAsync(RecognizeMode.Multiple);
            }catch{
                if(generation==version){EndInput();status.Text="Verifique o microfone e o idioma";}
            }
        }
    }
}
