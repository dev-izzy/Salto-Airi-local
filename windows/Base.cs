using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Globalization;

namespace Salto {
    public class Settings {
        public int Provider, Mode, Size = 142;
        public string[] Models = { "z-ai/glm-5.3-flash", "gpt-4.1-mini", "qwen3:4b" };
        public string[] Keys = { "", "", "" };
        public static readonly string[] Names = { "NVIDIA", "OpenAI", "Ollama" };
        public bool ShowAiri = true, Reduce, Speak, Remember, Top = true;
        public int Speed=100, Budget=12, Vision=960, Volume=75, InputDevice=-1, OutputDevice=-1;
        public bool Economy, Offline, LegacyCapture, IncludeOcr, IncludeImage;
        public string GeminiLive="gemini-live-1", OpenLive="gpt-realtime-2.1";
        public string Memory = "";
        public List<string> History = new List<string>();
        public string Routine = "notas, calculadora";
        public double X = -1, Y = -1;
        public static string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"IzzyTech","Salto");
        public const string Profile="ajustes-21.dat";
        public static Settings OpenProfile(){
            return Load<Settings>(File.Exists(Path.Combine(Root,Profile))?Profile:"ajustes.dat");
        }
        public static T Load<T>(string file) where T:new() {
            try {
                var bytes = ProtectedData.Unprotect(File.ReadAllBytes(Path.Combine(Root,file)),null,DataProtectionScope.CurrentUser);
                return new JavaScriptSerializer().Deserialize<T>(Encoding.UTF8.GetString(bytes));
            } catch { return new T(); }
        }
        public static void Save(string file, object data) {
            Directory.CreateDirectory(Root);
            string path = Path.Combine(Root,file);
            byte[] b = ProtectedData.Protect(Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(data)),null,DataProtectionScope.CurrentUser);
            string tmp = path + "." + Guid.NewGuid().ToString("N");
            File.WriteAllBytes(tmp,b);
            if(File.Exists(path)) File.Replace(tmp,path,null);
            else File.Move(tmp,path);
        }
    }

    // Pause gates every new action. Already dispatched OS operations may finish.
    partial class Job : IDisposable {
        readonly CancellationTokenSource source = new CancellationTokenSource();
        int revision;
        public int Revision { get {return Volatile.Read(ref revision);} }
        readonly ManualResetEventSlim gate = new ManualResetEventSlim(true);
        public CancellationToken Token {get {return source.Token;}}
        public bool Paused {get {return !gate.IsSet;}}
        public void Pause(bool on) { if(on) {gate.Reset(); Interlocked.Increment(ref revision); CancelThinking();} else gate.Set(); }
        public void Stop() { source.Cancel(); gate.Set(); }
        public void Check() { Token.ThrowIfCancellationRequested(); gate.Wait(Token); Token.ThrowIfCancellationRequested(); }
        public void Wait(int ms) {
            while(ms>0) { Check(); int d=Math.Min(ms,45); Token.WaitHandle.WaitOne(d); ms-=d; }
            Check();
        }
        public Action<string,int,int> Report;
        public Func<string,string,bool> Ask;
        public Action<double,double> Point;
        public Action<string> Note;
        public void Say(string text, int done=0, int total=0) { Check(); Report(text,done,total); }
        public bool Confirm(string title,string body) {
            if(!title.StartsWith("Organizar")&&!title.StartsWith("Restaurar")){Check();return true;}
            Check(); Set(Phase.WAITING_USER); bool result = Ask(title,body); Check(); return result;
        }
    }

    static class Text {
        public static string Key(string input) {
            var t=new string(input.Normalize(NormalizationForm.FormD).Where(c=>CharUnicodeInfo.GetUnicodeCategory(c)!=UnicodeCategory.NonSpacingMark).ToArray());
            return Regex.Replace(t.Trim().TrimEnd('.','!','?').ToLowerInvariant(),@"\s+"," ");
        }
        public static bool Private(string s){
            return Regex.IsMatch(s??"", @"(?i)(?:sk-|AIza|gsk_)[\w-]{10,}|\b(?:senha|password|token|secret|chave de api)\s*[:=]\s*\S+");
        }
        public static string Mask(string s) {
            if(Private(s))return "[oculto]";
            return Regex.Replace(s??"", @"(?i)(?:\d[ .-]?){11,19}|(?:sk-|AIza|gsk_)[\w-]{10,}|[\w.+-]+@[\w.-]+\.\w+","[oculto]");
        }
        public static string Short(string s,int max) { return s.Length>max?s.Substring(0,max-1)+"…":s; }
    }

    public class Move {
        public string From, To;
        public long Size, Modified;
        public bool Done;
        public bool Matches(string path) {
            var f=new FileInfo(path);
            return f.Exists && f.Length==Size && f.LastWriteTimeUtc.Ticks==Modified &&
                (f.Attributes & (FileAttributes.ReparsePoint|FileAttributes.System|FileAttributes.Hidden))==0;
        }
    }
    // Only top-level, recognized files. No overwrites, recursion, deletion or following links.
    static class Files {
        static readonly Dictionary<string,string> Groups = new Dictionary<string,string> {
            {"Imagens","jpg jpeg png gif bmp webp heic avif svg tiff"},
            {"Documentos","pdf txt doc docx xls xlsx odt ods ppt pptx csv rtf"},
            {"Vídeos","mp4 mkv webm avi mov m4v"},
            {"Áudios","mp3 ogg flac wav m4a aac"},
            {"Compactados","zip 7z rar tar gz"}
        };
        public static string Category(string name) {
            var ext=Path.GetExtension(name).TrimStart('.').ToLowerInvariant();
            return Groups.FirstOrDefault(g=>g.Value.Split(' ').Contains(ext)).Key;
        }
        static bool Safe(string dir) {
            for(var parent=new DirectoryInfo(dir);parent!=null;parent=parent.Parent)
                if(parent.Exists && (parent.Attributes&FileAttributes.ReparsePoint)!=0) return false;
            return true;
        }
        public static List<Move> Plan(string dir, Job job) {
            if(!Safe(dir)) throw new InvalidOperationException("Escolha uma pasta local sem links.");
            var plan=new List<Move>();
            foreach(var f in new DirectoryInfo(dir).EnumerateFiles()) {
                job.Check();
                var group=Category(f.Name);
                if(group==null || f.Name.StartsWith("~") || f.Name.StartsWith(".")) continue;
                var target=Path.Combine(dir,group);
                var to=Path.Combine(target,f.Name);
                var m=new Move{From=f.FullName,To=to,Size=f.Length,Modified=f.LastWriteTimeUtc.Ticks};
                if(Safe(target)&&!File.Exists(to)&&!Directory.Exists(to)&&!File.Exists(target)&&m.Matches(m.From)) plan.Add(m);
                if(plan.Count==500) break;
            }
            return plan;
        }
        public const string Journal="movimentos.dat";
        public static List<Move> Last() {return Settings.Load<List<Move>>(Journal).Where(m=>m.Done).ToList();}
        public static string Run(Job job,string dir,bool undo) {
            var plan=undo?Last():Plan(dir,job);
            if(plan.Count==0) return undo?"Nada para desfazer.":"Nenhum arquivo elegível sem conflito.";
            var lines=plan.Select(m=>Path.GetFileName(m.From)+"  →  "+(undo?Path.GetDirectoryName(m.From):Path.GetFileName(Path.GetDirectoryName(m.To))));
            var body=(undo?"Restaurar os arquivos inalterados nas pastas originais?":"Mover em "+dir+"?\nA lista substitui o último desfazer. Arquivos com o mesmo nome serão ignorados.")+"\n\n"+String.Join("\n",lines);
            if(!job.Confirm((undo?"Restaurar ":"Organizar ")+plan.Count+" arquivo(s)",body)) return "Nenhum arquivo movido.";
            int count=0, n=0;
            job.Check();
            if (!undo) Settings.Save(Journal,plan);
            try {
                foreach(var m in plan) {
                    job.Say(undo?"Restaurando arquivos":"Organizando arquivos",n++,plan.Count);
                    var a=undo?m.To:m.From; var b=undo?m.From:m.To;
                    try {
                        var parent=Path.GetDirectoryName(b);
                        if(!Safe(parent)||!Safe(Path.GetDirectoryName(a))||!m.Matches(a)||File.Exists(b)) continue;
                        job.Check();
                        if(!undo) Directory.CreateDirectory(parent);
                        job.Check();
                        File.Move(a,b);
                        m.Done=!undo;
                        count++;
                    } catch(IOException) {} catch(UnauthorizedAccessException) {}
                    if(n%16==0) Settings.Save(Journal,plan);
                }
            } finally { Settings.Save(Journal,plan); }
            return count+" de "+plan.Count+(undo?" restaurados.":" movidos.")+(count<n?" Conflitos ou alterações ignorados.":"");
        }
    }
}
