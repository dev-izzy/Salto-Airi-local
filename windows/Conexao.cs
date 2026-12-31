using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Json = System.Collections.Generic.Dictionary<string,object>;

// Explicit targeting is needed because the standalone Framework compiler has no project file.
// Use Windows' TLS defaults and keep the platform's certificate checks.
[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
[assembly:System.Reflection.AssemblyFileVersion("2.1.1.0")]
[assembly:System.Reflection.AssemblyVersion("2.1.1.0")]
[assembly:System.Reflection.AssemblyProduct("Salto • Airi")]
namespace Salto {
    static class Conexao {
        // Only return messages from a fixed vocabulary. Never echo authorization headers,
        // exception messages, account details, request data or raw server responses.
        internal static string Failure(Exception error,int p){
            string who=Settings.Names[p]+" • ";
            for(var ex=error;ex!=null;ex=ex.InnerException){
                if(ex is OperationCanceledException||ex is TimeoutException)
                    return who+"Tempo esgotado. Tente de novo com um pedido curto.";
                var net=ex as WebException;
                if(net!=null){
                    switch(net.Status){
                    case WebExceptionStatus.NameResolutionFailure:
                        return who+"Falha de DNS. O Windows não localizou o endereço do serviço. Confira a conexão de rede.";
                    case WebExceptionStatus.ProxyNameResolutionFailure:
                        return who+"O Windows não localizou o servidor proxy. Verifique a configuração da rede.";
                    case WebExceptionStatus.TrustFailure:
                        return who+"O certificado do servidor não foi validado. Confira a data e a hora do Windows.";
                    case WebExceptionStatus.SecureChannelFailure:
                        return who+"Falha ao estabelecer uma conexão TLS. Confira a data, a hora e as atualizações do Windows.";
                    case WebExceptionStatus.Timeout:
                        return who+"Tempo esgotado. Verifique a rede e tente de novo.";
                    case WebExceptionStatus.ConnectFailure:
                        if(p==2)return who+"Inicie o Ollama neste PC e confira a porta 11434.";
                        break;
                    case WebExceptionStatus.ConnectionClosed:
                    case WebExceptionStatus.KeepAliveFailure:
                    case WebExceptionStatus.ReceiveFailure:
                    case WebExceptionStatus.SendFailure:
                        return who+"A conexão foi interrompida durante a transferência. Tente novamente.";
                    }
                }
                var socket=ex as SocketException;
                if(socket!=null){
                    if(socket.SocketErrorCode==SocketError.HostNotFound||socket.SocketErrorCode==SocketError.TryAgain)
                        return who+"Falha de DNS ao localizar o serviço. Confira a rede.";
                    if(socket.SocketErrorCode==SocketError.TimedOut)return who+"Tempo esgotado na conexão.";
                    if(socket.SocketErrorCode==SocketError.ConnectionRefused)return who+(p==2?"Abra o Ollama e confira a porta 11434.":"Conexão recusada pelo serviço ou pela rede.");
                    if(socket.SocketErrorCode==SocketError.NetworkUnreachable||socket.SocketErrorCode==SocketError.HostUnreachable)
                        return who+"Não há uma rota de rede até o serviço.";
                }
                if(ex is System.Security.Authentication.AuthenticationException)
                    return who+"Falha na autenticação TLS. Confira a data, a hora e as atualizações do Windows.";
            }
            return who+(p==2?"O Ollama não respondeu. Confira o serviço local na porta 11434.":"Não recebi resposta HTTP. Abra Ajustes e use Testar conexão.");
        }
        public static string Http(int code,int provider,string body,bool image){
            string who=Settings.Names[provider]+" • HTTP "+code+" • ";
            if(code==401||code==400&&Regex.IsMatch(body??"", @"(?i)API_KEY_INVALID|invalid_api_key|api key not valid|API_KEY_EXPIRED"))
                return who+"Chave recusada. Confira a chave do provedor escolhido em Ajustes.";
            if(code==403)return who+"Permissão recusada. Confira se o projeto tem acesso à API e ao modelo.";
            if(code==407)return who+"O proxy da rede exige autenticação.";
            if(code==429)return who+"Limite de uso atingido. Confira a cota e tente novamente mais tarde.";
            if(code==404)return who+(provider==2?"Modelo não encontrado. Confira se ele está instalado no Ollama.":"Modelo não encontrado ou indisponível para essa conta. Confira o nome e o acesso.");
            if(code==400&&image)return who+"Pedido com imagem recusado. Confira se o modelo tem visão ou desative o envio de imagem.";
            if(code==400||code==422)return who+"Pedido inválido. Confira o nome do modelo e se ele aceita respostas JSON.";
            if(code==402)return who+"O serviço informou um problema de faturamento. Confira a conta da API.";
            if(code==408||code==504)return who+"O serviço demorou demais para responder. Tente novamente.";
            if(code>=500)return who+"O serviço apresentou um erro temporário. Tente de novo em alguns minutos.";
            if(code>=300&&code<400)return who+"O servidor redirecionou a consulta. Verifique se a rede exige login.";
            return who+"Pedido recusado. Confira o modelo e o acesso.";
        }
    }

    partial class Brain {
        bool Groq{get{return settings.Keys[0].Trim().StartsWith("gsk_");}}
        string Base{get{return Groq?"https://api.groq.com/openai/v1":"https://integrate.api.nvidia.com/v1";}}
        string[] Fallback{get{return Groq?GroqModels:NvidiaModels;}}
        static readonly string[] GroqModels={"openai/gpt-oss-120b","qwen/qwen3.8-27b","openai/gpt-oss-20b"};
        static readonly string[] NvidiaModels={"z-ai/glm-5.3-flash","minimaxai/minimax-m3.1-flash","moonshotai/kimi-k3.1-pro"};
        internal string CheckModel(){
            int p=settings.Provider;
            if(settings.Offline&&p!=2)throw new InvalidOperationException("O modo Offline está ativo. Use Ollama ou desmarque Offline para acessar a API selecionada.");
            string key=settings.Keys[p].Trim();
            if(p<2&&String.IsNullOrWhiteSpace(key))throw new InvalidOperationException("Insira a chave de "+Settings.Names[p]+" no campo de chave da API.");
            if(p<2&&(Regex.IsMatch(key,@"[^\x21-\x7E]")||key.StartsWith("Bearer ",StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Cole apenas a chave da API, sem espaços nem o prefixo Bearer.");
            if(p==0&&(Groq||!Fallback.Contains(settings.Models[0])))settings.Models[0]=Fallback[0];
            var model=settings.Models[p].Trim();
            if(!Regex.IsMatch(model,@"^[a-zA-Z0-9][\w./:-]{0,95}$")||Text.Private(model)||p<2&&model==key)
                throw new InvalidOperationException("Confira o campo Modelo. Use somente o identificador do modelo.");
            return model;
        }
        void Auth(HttpRequestMessage req){
            int p=settings.Provider;
            if(p<2)req.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",settings.Keys[p].Trim());
        }
        internal HttpRequestMessage ModelInfo(){
            string m=CheckModel();
            int p=settings.Provider;
            string url=p==0?Base+"/models":p==1?"https://api.openai.com/v1/models/"+m:"http://127.0.0.1:11434/api/tags";
            var req=new HttpRequestMessage(HttpMethod.Get,url);
            Auth(req);return req;
        }
        internal static bool MatchesModel(int p,string model,string body){
            try{
                var root=(Json)new JavaScriptSerializer().DeserializeObject(body);
                if(p==0)return ((object[])root["data"]).Cast<Json>().Any(r=>(string)r["id"]==model);
                if(p==9)return (string)root["name"]=="models/"+model && (!root.ContainsKey("supportedGenerationMethods")||((object[])root["supportedGenerationMethods"]).Contains("generateContent"));
                if(p==1)return (string)root["id"]==model;
                foreach(Json row in (object[])root["models"]){
                    string name=(string)row["name"];
                    if(name==model||name==model+":latest")return true;
                }
            }catch(Exception){return false;}
            return false;
        }
        // Metadata only, using the same HTTP client as regular tasks. No prompt, image or microphone.
        public async Task<string> TestConnection(CancellationToken token){
            int p=settings.Provider;
            var watch=Stopwatch.StartNew();
            using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(token)){
                deadline.CancelAfter(14000);
                using(var req=ModelInfo())
                using(var result=await client.SendAsync(req,deadline.Token).ConfigureAwait(false)){
                    string body=await result.Content.ReadAsStringAsync().ConfigureAwait(false);
                    if(!result.IsSuccessStatusCode)throw new InvalidOperationException(Conexao.Http((int)result.StatusCode,p,body,false));
                    if(!MatchesModel(p,settings.Models[p].Trim(),body))
                        throw new InvalidOperationException(p==2?"Ollama conectado. O modelo escolhido não aparece na lista de modelos instalados.":"O serviço respondeu, mas não reconheci o modelo solicitado para texto. Confira o identificador.");
                    return Settings.Names[p]+" conectado • "+watch.ElapsedMilliseconds+" ms. Modelo localizado. Para testar uma resposta, salve e use Conversar.";
                }
            }
        }
        async Task<HttpResponseMessage> SendMeasured(HttpRequestMessage req,Job j,CancellationToken token){
            token.ThrowIfCancellationRequested();
            j.Stats.Calls++;j.Stats.Status=0;
            var timer=Stopwatch.StartNew();
            try{
                string sent=req.Content==null?null:await req.Content.ReadAsStringAsync().ConfigureAwait(false);
                var result=await client.SendAsync(req,token).ConfigureAwait(false);
                for(int i=0;settings.Provider==0&&sent!=null&&i<Fallback.Length;i++){
                    int c=(int)result.StatusCode;
                    if(c!=404&&c!=410&&c!=429)break;
                    var next=new HttpRequestMessage(HttpMethod.Post,req.RequestUri);Auth(next);
                    next.Content=new StringContent(sent.Replace("\""+settings.Models[0]+"\"","\""+Fallback[i]+"\""),System.Text.Encoding.UTF8,"application/json");
                    result.Dispose();result=await client.SendAsync(next,token).ConfigureAwait(false);
                }
                j.Stats.Status=(int)result.StatusCode;
                return result;
            }finally{j.Stats.ApiMs+=Math.Max(1,timer.ElapsedMilliseconds);}
        }
    }
}
