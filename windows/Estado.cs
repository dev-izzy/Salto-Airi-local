using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Salto {
    partial class Desk {
        bool live;
        string diagnostics="";
        int meterPending;
        void BeginLive(){
            if(run!=null)return;
            EndInput();
            if(cfg.Offline||cfg.Provider==2||String.IsNullOrWhiteSpace(cfg.Keys[cfg.Provider])){
                status.Text="Ao vivo requer chave online";
                step.Text="Escolha Gemini ou OpenAI nos ajustes";
                Prefs();return;
            }
            int choice=Sheet.Share(this,cfg);
            if(choice!=0)Start("Ao vivo",choice);
        }
        void ShowPhase(Phase phase){
            if(phase==Phase.PAUSED&&run!=null&&run.Paused){
                if(status.Text!="Em pausa")resume=status.Text;
                status.Text="Em pausa";go.Content="\uE768";go.ToolTip="Continuar";
                step.Text="Pressione ▶ para continuar";
            }
            var led=Get<Ellipse>("Led");
            led.Fill=Art.Color(phase==Phase.ERROR?"#FF8DAA":phase==Phase.LISTENING?"#5AFFBA":phase==Phase.WAITING_USER||phase==Phase.PAUSED?"#FFCC75":"#25EFFF");
            led.ToolTip=phase.ToString();
            if(phase==Phase.LISTENING||phase==Phase.THINKING||phase==Phase.PAUSED)Home();
        }
        void Meter(Job j,int peak){
            if(Interlocked.Exchange(ref meterPending,1)!=0)return;
            Dispatcher.BeginInvoke(new Action(delegate{
                Interlocked.Exchange(ref meterPending,0);
                if(j!=run||j.Paused||j.Token.IsCancellationRequested)return;
                DrawLevel(peak);
            }));
        }
        void DrawLevel(int peak){
                var bars=Get<StackPanel>("Wave").Children;
                for(int i=bars.Count-1;i>=0;i--){
                    var scale=(ScaleTransform)((Rectangle)bars[i]).RenderTransform;
                    scale.ScaleY=i==0?.09+Math.Sqrt(peak/100.0):((ScaleTransform)((Rectangle)bars[i-1]).RenderTransform).ScaleY;
                }
        }
    }
}
