using System;
using System.Linq;
using System.Reflection;
using System.IO;
using System.Diagnostics;
using System.Net.Http;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Salto {
    // Segundo plano: ícone na bandeja, início com o Windows e escuta do nome.
    partial class Desk {
        System.Windows.Forms.NotifyIcon tray;
        DateTime awake,pendingUntil;
        string pending;
        const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";

        void Fundo(){
            string exe=Assembly.GetExecutingAssembly().Location;
            using(var k=Registry.CurrentUser.OpenSubKey(RunKey,true)){
                if(k.GetValue("Airi")==null)cfg.Speak=true;
                k.SetValue("Airi","\""+exe+"\" --fundo");
            }
            tray=new System.Windows.Forms.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(exe),Text="Airi",Visible=true};
            var menu=new System.Windows.Forms.ContextMenu();
            menu.MenuItems.Add("Mostrar",delegate{Show();Home();});
            menu.MenuItems.Add("Não ligar com o Windows e sair",delegate{
                using(var k=Registry.CurrentUser.OpenSubKey(RunKey,true))k.DeleteValue("Airi",false);
                Close();
            });
            menu.MenuItems.Add("Sair",delegate{Close();});
            tray.ContextMenu=menu;
            tray.DoubleClick+=delegate{Show();Home();};
            menu.MenuItems.Add(0,new System.Windows.Forms.MenuItem("Configurações",delegate{Show();Prefs();}));
            IsVisibleChanged+=delegate{Home();};
            cfg.Provider=2;cfg.Offline=false;
            menu.MenuItems.Add("Abrir conversas",delegate{if(File.Exists(Chat))Process.Start("notepad.exe","\""+Chat+"\"");});
            Hide();Home();
            Escutar();
        }
        volatile bool hearing;
        Process server;
        // Grava quando há som e transcreve no Whisper da Groq (o Windows não entende pt-BR aqui).
        void Escutar(){
            hearing=true;
            try{server=Process.Start(new ProcessStartInfo("py","\""+Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location),"ouvir.py")+"\""){UseShellExecute=false,CreateNoWindow=true});}
            catch(System.ComponentModel.Win32Exception){Show_("Python não encontrado.");}
            Task.Run(async delegate{
                try{
                    using(var mic=new Sound(true,-1,16000))
                    using(var web=new HttpClient{Timeout=TimeSpan.FromSeconds(20)}){
                        var phrase=new MemoryStream();
                        var before=new Queue<byte[]>();
                        double noise=2;int quiet=0,loud=0;
                        while(hearing){
                            var block=mic.Read();
                            if(block==null){await Task.Delay(20);continue;}
                            if(speaking>0||DateTime.Now<quietUntil){phrase.SetLength(0);before.Clear();loud=quiet=0;continue;}
                            int level=Sound.Scale((byte[])block.Clone(),100);
                            bool voiceNow=level>Math.Max(3,noise*2);
                            if(phrase.Length==0){
                                if(!voiceNow){noise=noise*.95+level*.05;before.Enqueue(block);if(before.Count>4)before.Dequeue();continue;}
                                foreach(var b in before)phrase.Write(b,0,b.Length);
                                before.Clear();loud=quiet=0;
                            }
                            phrase.Write(block,0,block.Length);
                            if(voiceNow){loud++;quiet=0;}else quiet++;
                            if(quiet<20&&phrase.Length<320000)continue;
                            var audio=phrase.ToArray();phrase.SetLength(0);
                            if(loud<2)continue;
                            var ignore=Transcribe(web,audio);
                        }
                    }
                }catch(Exception){Show_("Não consegui abrir o microfone. Confira a permissão no Windows.");}
            });
        }
        void Show_(string text){Dispatcher.BeginInvoke(new Action(()=>{status.Text=text;status.ToolTip=text;airi.Balloon(text,6);if(tray!=null)tray.Text=Text.Short(text,60);}));}
        async Task Transcribe(HttpClient web,byte[] pcm){
            var wav=new MemoryStream();
            var w=new BinaryWriter(wav);
            w.Write("RIFF".ToCharArray());w.Write(36+pcm.Length);w.Write("WAVEfmt ".ToCharArray());
            w.Write(16);w.Write((short)1);w.Write((short)1);w.Write(16000);w.Write(32000);w.Write((short)2);w.Write((short)16);
            w.Write("data".ToCharArray());w.Write(pcm.Length);w.Write(pcm);
            try{
                using(var res=await web.PostAsync("http://127.0.0.1:8765/",new ByteArrayContent(wav.ToArray()))){
                    string said=(await res.Content.ReadAsStringAsync()).Trim();
                    if(said.Length==0)return;
                    await Dispatcher.BeginInvoke(new Action(()=>{if(speaking==0&&DateTime.Now>=quietUntil)Heard(said,1);}));
                }
            }catch(HttpRequestException){Show_("A escuta ainda está carregando…");}
            catch(TaskCanceledException){Show_("A escuta demorou demais neste PC.");}
        }
        void Heard(string said,float confidence){
            if(DateTime.Now<quietUntil||recognizer!=null||confidence<0.3f)return;
            // aceita o nome entre as 3 primeiras palavras, em várias grafias
            var m=Regex.Match(said,@"^\W*(?:(?:oi|ei|ol[aá])\W+)?\b(?:h?[aá][iíy]?\W?r{1,2}[iíye]+|e?ir[ií])\b\W*(.*)$",RegexOptions.IgnoreCase);
            if(!m.Success&&DateTime.Now>awake)return;
            
            cfg.Speak=true;
            string order=m.Success?m.Groups[1].Value.Trim():said.Trim();
            if(order.Length==0||!Regex.IsMatch(order,@"\w")){awake=DateTime.Now.AddSeconds(10);status.Text="Ouvindo…";airi.Place(cfg,new System.Windows.Point(Left-60,Top+Height-90),3,"Ouvindo…");return;}
            awake=DateTime.MinValue;
            if(Live.Halt(order)){Stop();return;}
            // frase cortada: guarda o começo e junta com a próxima
            if(pending!=null&&DateTime.Now<pendingUntil)order=pending+" "+order;
            pending=null;
            var cut=Regex.Match(order,@"^((?:pesquis\w*|procur\w*|busc\w*)(?:\s+tudo)?(?:\s+(?:sobre|por))?)[\s.…,!?]*$",RegexOptions.IgnoreCase);
            if(cut.Success){
                pending=cut.Groups[1].Value;pendingUntil=DateTime.Now.AddSeconds(15);awake=pendingUntil;
                status.Text="Sobre o quê? Pode falar.";Speak("Sobre o quê?");return;
            }
            status.Text=Text.Short("Fazendo: "+order,50);
            if(run!=null){Speak("Ainda estou fazendo a tarefa anterior.");return;}
            Unified(order);
        }
        void FimEscuta(){
            hearing=false;
            if(server!=null){if(!server.HasExited)server.Kill();server=null;}
            if(tray!=null){tray.Dispose();tray=null;}
        }
    }
}
