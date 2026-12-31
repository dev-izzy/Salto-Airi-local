# Salto 2.1.1 para Windows

Esta edição parte da versão Windows do Salto 2.0 encontrada no projeto local. O pacote inclui as alterações que ainda não estavam no último commit do projeto. As pastas dos clientes antigos em Python e Android continuam no original. O aplicativo funciona sem Freefall.

## Compilação

Use PowerShell na pasta **windows** com .NET Framework 4.8, compilador C# x64 e os metadados WinRT instalados com o Windows. A compilação incorpora a personagem e o painel como recursos do executável.

~~~powershell
.\compilar.ps1
.\compilar.ps1 -Testar -Compatibilidade
~~~

A primeira linha compila o aplicativo portátil e o instalador. A segunda também testa a inicialização, a instalação em diretório temporário, o agente e a interface gráfica. A suíte abre janelas de teste e pode mudar o foco entre elas. Evite interagir enquanto ela estiver rodando. A opção de compatibilidade faz os testes de imagem com PrintWindow em janelas criadas pela própria suíte. Para verificar o caminho da GPU onde houver permissão, use a opção -Testar sozinha.

A suíte padrão usa perfis temporários e respostas simuladas dos provedores. A opção separada -ValidarGemini é um teste online que usa a chave salva no perfil real e pode consumir créditos. Ela não faz parte da validação deste pacote.

## Mudanças na conexão em 2.1.1

O executável declara explicitamente o .NET Framework 4.8 para usar a negociação de TLS do Windows. A validação de certificados permanece ativa. A duração da chamada agora inclui tentativas que falham sem resposta. Os detalhes mostram o código HTTP quando o servidor respondeu. Em caso de erro, o pedido fica disponível para tentar novamente.

O botão Testar conexão consulta metadados do modelo por GET com o mesmo cliente HTTP do agente. O aplicativo consulta o modelo escolhido no Gemini e na OpenAI ou confere a lista local do Ollama. O teste não gera conteúdo. Não é um teste dos serviços de áudio.

As verificações em testes/ConexaoTeste.cs cobrem o runtime de destino, estados de rede, acesso aos modelos, pedidos sem conteúdo e erros simulados. Os testes desta versão não usaram uma chave real.

## Organização do código

- Salto.cs, Estado.cs e Painel.xaml coordenam a interface, os atalhos e o ciclo das tarefas.
- Pedidos.cs cria notas e executa sequências de abertura a partir da lista de aplicativos de Local.cs.
- Selecionar.cs mostra as janelas disponíveis. Janelas.cs valida as autorizações.
- ControleLocal.cs resolve instruções por nome de controle. Planejamento.cs usa os mesmos mecanismos de aprovação e verificação para o plano local e para decisões da IA.
- Janela.cs, Entrada.cs e Verificacao.cs acionam controles e verificam o estado disponível. Interrupcao.cs pausa ao detectar entrada manual durante ações.
- Inteligencia.cs monta os pedidos para Gemini, OpenAI e Ollama. Conversa.cs mantém o contexto curto e cria rascunhos sem capturar a tela.
- Visao.cs, CapturaGpu.cs e Ocr.cs tratam captura e leitura de imagens da janela autorizada.
- Voz.cs, Som.cs e AoVivo.cs cuidam do ditado, do áudio e da transcrição. A fala do modelo não gera ações.
- testes inclui cenários com janelas locais, um modelo simulado e testes do transporte HTTP. Veja o relatório de execução na raiz do pacote.

## O que a validação cobre

Foram usados controles reais de formulários de teste e o painel WPF, chamadas simuladas aos provedores e arquivos descartáveis para os fluxos de notas e organização. O teste de lançamento de apps em série usa um executor simulado. A validação de notas conferiu o TXT escrito no disco e simulou a abertura no editor.

A captura por GPU teve a permissão negada no ambiente de testes. O relatório da versão final usa a captura compatível apenas em janelas próprias. O padrão do aplicativo continua sendo GPU quando uma captura é solicitada. A voz com microfone real, as respostas externas com chaves reais, o Ollama com modelo instalado, gestos físicos em outros aplicativos e o comportamento em monitores com escalas diferentes não foram validados nesta entrega. Os tempos registrados são uma amostra local.
