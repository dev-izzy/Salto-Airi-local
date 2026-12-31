using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.Versioning;
using System.Threading;
using System.Threading.Tasks;
namespace Salto {
    partial class Testes {
        static void NetworkChecks(){
            Check(ServicePointManager.SecurityProtocol==SecurityProtocolType.SystemDefault,"Negociar TLS pelos padroes de rede do Windows");
            var app=Assembly.ReflectionOnlyLoadFrom(System.IO.Path.GetFullPath("Salto.exe"));
            var target=app.GetCustomAttributesData().First(a=>a.AttributeType.FullName==typeof(TargetFrameworkAttribute).FullName);
            Check((string)target.ConstructorArguments[0].Value==".NETFramework,Version=v4.8","Executavel distribuido aponta para .NET Framework 4.8");
            var types=new[]{WebExceptionStatus.SecureChannelFailure,WebExceptionStatus.NameResolutionFailure,WebExceptionStatus.TrustFailure,WebExceptionStatus.Timeout,WebExceptionStatus.ProxyNameResolutionFailure};
            string[] hints={"TLS","DNS","certificado","Tempo","proxy"};
            for(int i=0;i<types.Length;i++){
                var error=new HttpRequestException("nao-mostrar",new WebException("nao-mostrar",types[i]));
                var msg=Conexao.Failure(error,0);
                Check(msg.Contains(hints[i])&&!msg.Contains("nao-mostrar"),"Falha identificada sem expor resposta "+types[i]);
            }
            Check(Conexao.Http(400,0,"API_KEY_INVALID conta_privada",false).Contains("Chave")&&!Conexao.Http(400,0,"API_KEY_INVALID conta_privada",false).Contains("conta_privada"),"Recusa de chave sem reproduzir corpo");
            Check(Conexao.Http(429,1,"",false).Contains("Limite")&&Conexao.Http(403,1,"",false).Contains("Permissão"),"Cota distinta de permissao");
            string[] body={"{\"name\":\"models/teste\",\"supportedGenerationMethods\":[\"generateContent\"]}","{\"id\":\"teste\"}","{\"models\":[{\"name\":\"teste:latest\"}]}"};
            for(int p=0;p<3;p++){
                var cfg=new Settings{Provider=p,Memory="memoria-nao-incluir",IncludeImage=true};
                cfg.Models[p]="teste";cfg.Keys[p]=p==2?"":"credencial-ficticia";
                var b=new Brain(cfg,new HttpClient(new Stub{Content=body[p]}));
                using(var req=b.ModelInfo()){
                    Check(req.Method==HttpMethod.Get&&req.Content==null&&!req.RequestUri.ToString().Contains("credencial")&&!req.RequestUri.ToString().Contains("memoria")&&
                      (p==0?req.Headers.Contains("x-goog-api-key"):p==1?req.Headers.Authorization.Scheme=="Bearer":req.RequestUri.IsLoopback&&!req.Headers.Contains("Authorization")),
                      "Consulta apenas metadados de "+Settings.Names[p]);
                }
                Check(b.TestConnection(CancellationToken.None).GetAwaiter().GetResult().Contains("Modelo localizado"),"Modelo localizado com simulador "+Settings.Names[p]);
                Check(!Brain.MatchesModel(p,"outro",body[p]),"Detectar modelo diferente "+Settings.Names[p]);
                if(p<2){
                    cfg.Offline=true;
                    Fails(()=>b.ModelInfo(),"Offline impede consulta "+Settings.Names[p]);
                    cfg.Offline=false;cfg.Keys[p]="";
                    Fails(()=>b.ModelInfo(),"Sem chave impede consulta "+Settings.Names[p]);
                }
            }
            var job=Mock();
            var offline=new Brain(new Settings{Provider=2},new HttpClient(new Stub{Offline=true}));
            try{offline.Think("teste",job).GetAwaiter().GetResult();}catch(HttpRequestException){}
            Check(job.Stats.Calls==1&&job.Stats.ApiMs>0&&job.Stats.ToString().Contains("sem resposta HTTP"),"Registrar tentativa e duracao mesmo sem resposta");
            var rejected=new Brain(new Settings{Provider=2},new HttpClient(new Stub{Status=429,Content="{}"}));
            Fails(()=>rejected.Think("teste",job).GetAwaiter().GetResult(),"Propagar limite de chamadas");
            Check(job.Stats.Status==429&&job.Stats.ToString().Contains("HTTP 429"),"Distinguir resposta HTTP de erro de transporte");
        }
    }
}
