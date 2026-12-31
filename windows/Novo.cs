using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Diagnostics;
using System.Reflection;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Speech.Synthesis;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using System.Windows.Media.Imaging;

namespace Salto {
    partial class Brain {
        public async Task<Dictionary<string,string>> Route(string input,Job job){
            string system="Você é Airi, assistente no Windows do usuário. Responda só JSON {\"acao\":\"\",\"texto\":\"\"}. "+
                "acao: abrir (texto = nomes de apps ou endereços https, separados por ;), pesquisar (texto = o que digitar na barra do navegador; para buscar no YouTube use https://www.youtube.com/results?search_query=termos+com+mais), "+
                "tela (precisa clicar ou escrever dentro de um app já aberto), falar (conversa; texto = resposta curta em português).";
            using(var req=Request(system,input))
            using(var res=await SendMeasured(req,job,job.Token)){
                string raw=await res.Content.ReadAsStringAsync();
                if(!res.IsSuccessStatusCode)throw new InvalidOperationException(Conexao.Http((int)res.StatusCode,settings.Provider,raw,false));
                string t=Extract(settings.Provider,raw);
                try{return new JavaScriptSerializer().Deserialize<Dictionary<string,string>>(t);}
                catch(ArgumentException){return new Dictionary<string,string>{{"acao","falar"},{"texto",t}};}
            }
        }
    }

    // Abre qualquer item do menu Iniciar, inclusive apps da Loja.
    static class Abrir {
        static bool Blocked(string n){return Regex.IsMatch(n,"cmd|prompt|powershell|terminal|regedit|registro",RegexOptions.IgnoreCase);}
        public static bool Run(string name,Job job){
            name=name.Trim();
            if(name.StartsWith("https://")){Process.Start(name);return true;}
            string fixedApp=Local.App(name);
            if(fixedApp!=null&&fixedApp!="Code.exe"){Local.Open(fixedApp,job);return true;}
            string key=Text.Key(name);
            if(key.Length<2||Blocked(key))return false;
            var type=Type.GetTypeFromProgID("Shell.Application");
            object shell=Activator.CreateInstance(type);
            object folder=Call(shell,"NameSpace","shell:AppsFolder");
            object items=Call(folder,"Items");
            int count=(int)items.GetType().InvokeMember("Count",BindingFlags.GetProperty,null,items,null);
            object best=null;string bestName=null;
            for(int i=0;i<count;i++){
                object item=Call(items,"Item",i);
                string n=Text.Key((string)item.GetType().InvokeMember("Name",BindingFlags.GetProperty,null,item,null));
                if(n.Contains(key)&&!Blocked(n)&&(bestName==null||n.Length<bestName.Length)){best=item;bestName=n;}
            }
            if(best==null)return false;
            job.Check();Call(best,"InvokeVerb");return true;
        }
        static object Call(object o,string method,params object[] args){return o.GetType().InvokeMember(method,BindingFlags.InvokeMethod,null,o,args);}
    }

    partial class Desk {
        MediaPlayer player;
        DateTime quietUntil;
        bool busyUnified;

        async void Unified(string text){
            if(busyUnified||run!=null)return;
            string kind=Local.Kind(Text.Key(Pedido.Clean(text)));
            if(new[]{"volume","timer","time","organize","undo","demo","find"}.Contains(kind)){Start(text);return;}
            var search=Regex.Match(Pedido.Clean(text),@"^(?:pesquise|pesquisa|pesquisar|procure|procura|busque|busca)\s+(?:tudo\s+)?(?:(?:sobre|por)\s+)?(.+?)[\s.…]*$",RegexOptions.IgnoreCase);
            if(search.Success){
                busyUnified=true;entry.Clear();
                try{using(var j=new Job()){Keep("Você",text);await TypeInBrowser(search.Groups[1].Value,j);}Speak("Pesquisei para você.");await Task.Delay(1500);Home();}
                catch(Exception e){status.Text=Text.Short(e.Message,90);Speak(e.Message);}
                finally{busyUnified=false;}
                return;
            }
            var site=Regex.Match(Text.Key(Pedido.Clean(text)),@"^(?:abra|abre|abrir|entre|entra)(?: (?:no|na|o|a))? (youtube|google|navegador)$");
            if(site.Success){
                busyUnified=true;entry.Clear();
                try{using(var j=new Job())await TypeInBrowser(site.Groups[1].Value=="youtube"?"youtube.com":"google.com",j);Speak("Prontinho!");await Task.Delay(1500);Home();}
                catch(Exception e){status.Text=Text.Short(e.Message,90);Speak(e.Message);}
                finally{busyUnified=false;}
                return;
            }
            if(String.IsNullOrWhiteSpace(cfg.Keys[0])&&cfg.Provider==0){status.Text="Cole sua chave NVIDIA";Prefs();return;}
            busyUnified=true;entry.Clear();
            try{
                using(var j=new Job()){
                    status.Text="Pensando…";
                    var here=new Point(Left-60,Top+Height-90);
                    airi.Place(cfg,here,3,"Hmm…");
                    var past=File.Exists(Chat)?File.ReadAllLines(Chat):new string[0];
                    var r=await new Brain(cfg).Route("Conversa anterior (só contexto):\n"+String.Join("\n",past.Skip(Math.Max(0,past.Length-8)))+"\nPedido atual: "+text,j);
                    string action=r.ContainsKey("acao")?r["acao"]:"falar",value=r.ContainsKey("texto")?r["texto"]??"":"";
                    Keep("Você",text);
                    if(action=="tela"){busyUnified=false;Start(text);return;}
                    if(action=="abrir"){
                        var missing=new List<string>();
                        foreach(var app in value.Split(';')){
                            var a=SystemParameters.WorkArea;
                            string url=Local.App(app.Trim());
                            if(app.Trim().StartsWith("https://"))url=app.Trim();
                            if(url!=null&&url.StartsWith("https://")){await TypeInBrowser(url.Substring(8).TrimEnd('/'),j);continue;}
                            airi.Place(cfg,new Point(a.Left+a.Width/2,a.Top+90),1,"Abrindo "+app);
                            await Task.Delay(900);airi.Tap();await Task.Delay(600);
                            if(!Abrir.Run(app,j))missing.Add(app);
                        }
                        value=missing.Count==0?"Pronto!":"Não encontrei "+String.Join(", ",missing);
                    } else if(action=="pesquisar"){
                        await TypeInBrowser(value,j);value="Pesquisei para você.";
                    }
                    Keep("Airi",value);
                    status.Text=Text.Short(value,50);status.ToolTip=value;events.Add(value);
                    Speak(value);await Task.Delay(1500);Home();
                }
            } catch(Exception e){status.Text=Text.Short(e.Message,90);status.ToolTip=e.Message;Home();Speak(e.Message);}
            finally{busyUnified=false;}
        }

        static string Chat{get{return System.IO.Path.Combine(Settings.Root,"conversas.txt");}}
        static void Keep(string who,string what){
            if(Text.Private(what))return;
            Directory.CreateDirectory(Settings.Root);
            File.AppendAllText(Chat,DateTime.Now.ToString("dd/MM HH:mm")+" "+who+": "+what.Replace("\r"," ").Replace("\n"," ")+"\r\n");
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h,int cmd);
        // Puxa o navegador padrão para a frente (o Windows costuma bloquear).
        static void Front(){
            string id="";
            using(var k=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice"))
                if(k!=null)id=((string)k.GetValue("ProgId",""))??"";
            id=id.ToLowerInvariant();
            string exe=id.Contains("firefox")?"firefox":id.Contains("edge")?"msedge":id.Contains("brave")?"brave":id.Contains("opera")?"opera":id.Contains("vivaldi")?"vivaldi":"chrome";
            foreach(var p in Process.GetProcessesByName(exe)){
                IntPtr h=p.MainWindowHandle;
                if(h==IntPtr.Zero)continue;
                if(Native.IsIconic(h))ShowWindow(h,9);
                Native.keybd_event(0x12,0,0,UIntPtr.Zero);
                Native.SetForegroundWindow(h);
                Native.keybd_event(0x12,0,2,UIntPtr.Zero);
                return;
            }
        }

        async Task TypeInBrowser(string query,Job j){
            Process.Start("https://www.google.com/");
            int pid=0;string name="";
            var browsers=new[]{"chrome","firefox","msedge","opera","brave","vivaldi"};
            for(int i=0;i<20&&!browsers.Contains(name);i++){
                await Task.Delay(500);
                if(i>=3&&i%3==0)Front();
                pid=Native.Id(Native.GetForegroundWindow());
                if(pid>0)using(var p=Process.GetProcessById(pid))name=p.ProcessName.ToLowerInvariant();
            }
            await Task.Delay(1200);
            if(!browsers.Contains(name))
                throw new InvalidOperationException("O navegador não ficou em primeiro plano.");
            var a=SystemParameters.WorkArea;
            airi.Place(cfg,new Point(a.Left+a.Width/2,a.Top+55),1,"Clicando");
            await Task.Delay(900);airi.Tap();
            System.Windows.Forms.SendKeys.SendWait("^l");
            await Task.Delay(500);
            airi.Place(cfg,new Point(a.Right-200,a.Bottom-200),3,"Digitando");airi.Keyboard();
            foreach(char c in query.Replace("\r"," ").Replace("\n"," ")){
                j.Check();
                if(Native.Id(Native.GetForegroundWindow())!=pid)throw new InvalidOperationException("A janela mudou. Parei de digitar.");
                string k="+^%~(){}[]".IndexOf(c)>=0?"{"+c+"}":c.ToString();
                System.Windows.Forms.SendKeys.SendWait(k);
                await Task.Delay(55);
            }
            System.Windows.Forms.SendKeys.SendWait("{ENTER}");
        }

        // Voz neural da Microsoft (edge-tts, grátis). Reservas: Google e Windows.
        volatile int speaking;
        async void Say(string text,int version){
            speaking++;
            string id=System.IO.Path.Combine(System.IO.Path.GetTempPath(),"airi-"+Guid.NewGuid().ToString("N"));
            string file=id+".mp3";
            try{
                File.WriteAllText(id+".txt",text,new System.Text.UTF8Encoding(false));
                bool ok=await Task.Run(delegate{
                    foreach(var exe in new[]{"py","python"}){
                        try{
                            var info=new ProcessStartInfo(exe,"-m edge_tts --voice pt-BR-FranciscaNeural --pitch=+14Hz --rate=+4% --file \""+id+".txt\" --write-media \""+file+"\""){UseShellExecute=false,CreateNoWindow=true};
                            using(var p=Process.Start(info))if(p.WaitForExit(15000)&&p.ExitCode==0)return true;
                        }catch(System.ComponentModel.Win32Exception){}
                    }
                    return false;
                });
                if(!ok)using(var web=new WebClient()){
                    web.Headers.Add("User-Agent","Mozilla/5.0");
                    await web.DownloadFileTaskAsync("https://translate.google.com/translate_tts?ie=UTF-8&client=tw-ob&tl=pt-BR&q="+Uri.EscapeDataString(Text.Short(text,180)),file);
                }
                if(version!=voiceVersion)return;
                var done=new TaskCompletionSource<bool>();
                player=new MediaPlayer{Volume=cfg.Volume/100.0};
                player.MediaEnded+=delegate{done.TrySetResult(true);};
                player.MediaFailed+=delegate{done.TrySetResult(false);};
                player.Open(new Uri(file));player.Play();
                quietUntil=DateTime.Now.AddSeconds(30);
                await Task.WhenAny(done.Task,Task.Delay(30000));
                player.Close();quietUntil=DateTime.Now.AddMilliseconds(400);
                File.Delete(file);File.Delete(id+".txt");
            } catch(Exception){
                var synth=new SpeechSynthesizer{Volume=cfg.Volume};
                voice=synth;quietUntil=DateTime.Now.AddSeconds(1+text.Length/12);synth.SpeakAsync(text);
            }
            finally{speaking--;if(quietUntil<DateTime.Now.AddSeconds(1))quietUntil=DateTime.Now.AddSeconds(1);}
        }
    }

    partial class Airi {
        public void Tap(){
            var jab=new DoubleAnimation(0,14,TimeSpan.FromMilliseconds(130)){AutoReverse=true,RepeatBehavior=new RepeatBehavior(2)};
            drift.BeginAnimation(TranslateTransform.YProperty,jab);
        }
        DispatcherTimer typing;
        static BitmapSource[] frames;
        public void Keyboard(){
            if(frames==null){
                var png=new BitmapImage();
                using(var s=Art.Asset("AiriDigitando.png")){png.BeginInit();png.CacheOption=BitmapCacheOption.OnLoad;png.StreamSource=s;png.EndInit();}
                int w=png.PixelWidth/2,h=png.PixelHeight/2;
                frames=Enumerable.Range(0,4).Select(i=>(BitmapSource)new CroppedBitmap(png,new Int32Rect(i%2*w,i/2*h,w,h))).ToArray();
            }
            var order=new[]{0,1,0,1,0,1,2,3,2,3};int n=0;
            sprite.Source=frames[0];
            typing=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(170)};
            typing.Tick+=delegate{sprite.Source=frames[order[++n%order.Length]];};
            typing.Start();
        }
        public void StopTyping(){if(typing!=null){typing.Stop();typing=null;}}
    }
}
