using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;
using Json = System.Collections.Generic.Dictionary<string,object>;

namespace Salto {
    enum Phase { IDLE, LISTENING, THINKING, PLANNING, EXECUTING, VERIFYING, WAITING_USER, PAUSED, COMPLETED, ERROR }
    partial class Job {
        public Action<Phase> Changed;
        public Action InterruptMedia;
        public string LastAction="";
        public string VoiceDraft;
        public Phase State {get;private set;}
        public readonly Metrics Stats=new Metrics();
        public void Set(Phase p) {
            State=p;
            if(Changed!=null) Changed(p);
        }
        public void Dispose(){gate.Dispose();source.Dispose();}
        public static string Correct(string previous,string update) {
            return Text.Short(previous,900)+"\nCorreção mais recente do usuário: "+Text.Short(update,1600);
        }
    }
    class Metrics {
        public long ApiMs,CaptureMs,DecisionMs,Tokens;
        public int Status,Calls,Frames,GpuFrames,OcrRuns;
        public void Usage(string body,int provider) {
            try {
                var j=(Json)new JavaScriptSerializer().DeserializeObject(body);
                if(provider==2) Tokens+=Convert.ToInt64(j["eval_count"])+Convert.ToInt64(j["prompt_eval_count"]);
                else Tokens+=Convert.ToInt64(((Json)j[provider==0?"usageMetadata":"usage"])[provider==0?"totalTokenCount":"total_tokens"]);
            } catch(Exception) {} // Some providers omit usage.
        }
        public override string ToString(){
            using(var p=Process.GetCurrentProcess())
                return String.Format("RAM do processo {0:F1} MiB • HTTP {1} tentativa(s), {2} ms{9} • tokens informados {3} • imagens {4} ({7} GPU), {5} ms • OCR {8} • última decisão até ação {6} ms (inclui aprovação)",
                    p.WorkingSet64/1048576.0,Calls,ApiMs,Tokens==0?"—":Tokens.ToString(),Frames,CaptureMs,DecisionMs,GpuFrames,OcrRuns,Calls==0?"":Status==0?" (sem resposta HTTP)":" (HTTP "+Status+")");
        }
    }
    class Steps {
        readonly List<string> trail=new List<string>();
        public bool Accept(string value) {
            trail.Add(value);
            for(int n=1;n<=trail.Count/3;n++){
                int start=trail.Count-3*n;
                if(trail.Skip(start).Take(2*n).SequenceEqual(trail.Skip(start+n))) return false;
            }
            return true;
        }
    }
}
