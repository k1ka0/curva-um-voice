# Curva Um Voice

Engenheiro de corrida local para Windows, por voz, em português: lê a telemetria do iRacing pela SDK oficial (memória compartilhada, somente leitura), calcula estratégia de combustível, fala por rádio, executa comandos de box/chat pelo broadcast oficial (confirmando pela telemetria), alerta, guarda histórico de voltas e analisa pilotagem. **Compatível com o iRacing®** (marca de terceiros, usada apenas para indicar compatibilidade).

Estado atual: **v1.2** (MVP-0 + v0.2 voz/comandos + v0.3 alertas/estratégia + v0.4 histórico/análise + v0.5 IA local + v1.0 produto/instalador + v1.1 Configuração + v1.2 janela Comandos válidos) — ver `docs/pendencias.md`.

## O que funciona

- **Telemetria**: leitura de `Local\IRSDKMemMapFileName` (somente leitura, nenhuma DLL no simulador) com descoberta dinâmica de variáveis e detecção do layout do cabeçalho (44/48); fonte simulada para desenvolvimento (`--demo`).
- **Engenheiro**: consumo por volta derivado do delta de `FuelLevel` (mediana das últimas 10 voltas limpas), com fallback para o consumo instantâneo (`FuelUsePerHour`) e para a **memória por carro+pista** (`memoria_combustivel.json`, média aparada de 20 voltas) — dá para calcular abastecimento já na volta 1. Autonomia, voltas restantes (`SessionLapsRemainEx`), necessário com margem, veredito.
- **Comandos de box por fala/texto** (broadcast oficial, piloto no carro):
  - "Coloca 30 litros" · "Bota 25 litros no box" · "Abastece até o fim" · "Tanque cheio" · "Tira o abastecimento"
  - "Troca os pneus" · "Troca só os pneus dianteiros" · "Troca o traseiro esquerdo" · "Não troca os pneus"
  - "Pneu de chuva" · "Composto seco" · "Ativa o reparo rápido" · "Tira o reparo rápido"
  - "Limpa o para-brisa" · "Tira a limpeza do para-brisa" · "Limpa tudo"
  - Depois de cada envio o assistente **não diz "feito"**: diz que enviou e aguarda a leitura de `PitSvFlags`/`PitSvFuel` confirmar (2 s de janela). "Confirmado pelo simulador" só quando a telemetria confirma.
- **Chat do iRacing por fala** — lê os atalhos `AutoChatStr1..15` do `app.ini`: "Avisa que vou entrar no pit" (Pitting In), "Vou sair do box" (Pitting Out), "Passa pela esquerda/direita", "Desculpa", "Valeu", "De nada", "Boa sorte", "Boa corrida", "Manda ok".
- **Perguntas operacionais**: "Quanto combustível tenho?" · "Quantas voltas consigo fazer?" · "Consigo terminar a corrida?" · "Quanto falta de combustível?" · "Qual minha melhor volta?" · "Qual a minha posição?" · "Qual circuito é esse?" · "O que está marcado no box?" · "Ajuda".
- **Voz**: síntese SAPI (Microsoft Maria Desktop, pt-BR) com **efeito de rádio de equipe** (passa-faixa 250 Hz–4,6 kHz + presença + saturação suave) e **bips de abertura/fechamento** de rádio de F1, tocados via NAudio. Reconhecimento por ditado SAPI (depende do pacote de Fala pt-BR — ver abaixo).
- **Painel**: status de conexão, combustível, sessão, estratégia, **box marcado + estado da confirmação** (confirmado / aguardando / sem confirmação / recusado) e voz.

## Gerar o pacote de instalação

```
instalador\Empacotar.ps1   -> publica (Release, win-x64) e gera:
   dist\CurvaUmVoice-<versao>\              pasta pronta (app + Instalar.bat + LEIA-ME.txt)
   dist\CurvaUmVoice-<versao>.zip           o mesmo, compactado (~11 MB)
   dist\Instalador-CurvaUmVoice-<versao>.exe  SFX do WinRAR (se instalado): extrai em temp e roda Instalar.bat
```
O `Instalar.ps1` funciona nos dois modos: dentro do pacote usa a pasta `app\` (sem precisar de SDK) ou, no repositório, publica antes em `dist\CurvaUmVoice`. Ele verifica o **.NET 10 Desktop Runtime** e mostra o link se faltar. O `LEIA-ME.txt` do pacote traz instalação, uso no iRacing, onde ficam os dados, como apontar a IA e um roteiro de teste.

## Como rodar

**Instalado** (por usuário, sem admin):
```
instalador\Instalar.bat   -> publica (Release, win-x64), instala em %LOCALAPPDATA%\Programs\CurvaUmVoice,
                             cria atalhos (Desktop e Menu Iniciar) e a entrada em "Aplicativos instalados"
instalador\Desinstalar.bat -> remove o app e os atalhos; os dados do usuário continuam em %LOCALAPPDATA%\CurvaUmVoice
```
O instalador exige o .NET SDK 10 só na máquina que publica; o app publicado é framework-dependent (precisa do .NET Desktop Runtime 10 na máquina que roda).

**Do código** (Requer .NET SDK 10):
```
INICIAR_IRACING.bat      -> conecta no iRacing (abra o simulador e entre na pista)
INICIAR_DEMO.bat         -> modo demonstração, com dados simulados (faixa amarela na tela)
CurvaUmVoice.exe --demo --timescale=10   -> demo acelerada (uma volta de 93 s em ~9,3 s)
CurvaUmVoice.exe --diagnostico           -> gera relatorios\diagnostico-AAAAMMDD-HHmmss.txt e imprime na saída padrão
CurvaUmVoice.exe --import-ibt="arquivo.ibt" -> importa um arquivo .ibt (voltas, relatório e histórico)
```

No modo demo o simulador interno também aceita os comandos de box, então o ciclo enviar → confirmar funciona sem o jogo.

### Nome, dados e migração

- Produto: **Curva Um Voice** (executável `CurvaUmVoice.exe`, versão 1.0.0).
- Dados em `%LOCALAPPDATA%\CurvaUmVoice` (`configuracoes.json`, `history.db`, `memoria_combustivel.json`, `models\\`, `relatorios\\`, `logs\\`).
- Na primeira execução o app **copia** o que existia em `%LOCALAPPDATA%\iRacingAssistAI` (config, memória, histórico, modelo Whisper, relatórios) sem apagar o original.

### Comandos válidos

Botão **Comandos válidos** no rodapé: uma janela com **tudo o que dá para falar ou digitar**, em três grupos — *Perguntas ao engenheiro* (16 exemplos, um por intenção: combustível, autonomia, consumo, até o fim, onde perde tempo, volta ideal, recorde, histórico de consumo, tempos, relatório, sessão, posição, box, ajuda), *Comandos de box* (14: litros, até o fim, tanque cheio, tiras/cancela, pneus por roda, composto seco/chuva, reparo rápido, para-brisa, limpa tudo) e *Chat* (10 frases sociais com o texto do atalho `AutoChatStr` lido do seu `app.ini`, ex.: "Pitting In"), mais a seção *O que o app não faz*. Tem filtro por palavra ("pneu" → 6 de 40) e a contagem. A lista vem de `CommandCatalog` (Core), o mesmo código que interpreta as frases — um teste garante que **cada exemplo do catálogo cai no interpretador certo** e que nenhuma intenção ficou de fora.

### Configuração

Botão **Configuração** no rodapé: tudo o que o usuário pode mudar fica numa tela só (janela modal, aplica no **Salvar**, sem reiniciar):

- **Voz e microfone**: microfone, saída, voz SAPI, volume, velocidade da fala, efeito de rádio, bips, janela de escuta (s), PTT (Definir/Limpar — aplica na hora), modelo Whisper (troca em runtime se o reconhecedor for Whisper).
- **Estratégia e dados**: margem de combustível, histórico ligado/desligado, abrir pasta de dados/logs, gerar diagnóstico.
- **IA local ou externa**: ligar/desligar, provedor (OpenAI-compatível ou Ollama), endpoint, modelo (opcional), chave de API (opcional, mascarada), timeout (ms) e **Testar conexão** (mostra o modelo, a latência e a resposta a um "ok").
- Endpoints: local `http://localhost:8081/v1`; **outro PC na rede** `http://192.168.0.50:8081/v1` (llama-server com `--host 0.0.0.0`, porta liberada no firewall, `LlmTimeoutMs` 30000); externo `https://api.groq.com/openai/v1` / `https://openrouter.ai/api/v1` etc. (com chave). Em provedor externo a frase e o resumo da telemetria saem deste computador — a tela avisa.
- Com chave, o cliente manda `Authorization: Bearer`; `chat_template_kwargs` só vai para endpoint local/LAN (e é reenviado sem ele se o servidor responder 400).

### Modo compacto, diagnóstico e gráfico

- Botão **Compacto** no rodapé: janela pequena (470×190), sempre visível, com combustível grande, autonomia, voltas restantes, posição, última/melhor volta e a faixa de alerta; **Expandir** volta ao tamanho normal.
- Botão **Diagnóstico**: salva um relatório do ambiente (versão, iRacing e elevação, memória compartilhada, app.ini, síntese/reconhecimento, modelo Whisper, consentimento de fala, dispositivos, joysticks, dados/histórico, IA local) em `relatorios\\`.
- **Gráfico de telemetria** (cartão TELEMETRIA): velocidade por distância da volta (101 pontos) — última volta (vermelho) contra a melhor válida (cinza), com a diferença de tempo; aparece depois da primeira volta completa.

### Voz

- **Saída**: voz SAPI do Windows (Microsoft Maria Desktop, pt-BR) com efeito de rádio e bips, tocada pelo NAudio no dispositivo escolhido em **SAÍDA** (‹ › no painel; `""` = padrão do Windows).
- **Entrada**: captura própria pelo NAudio no microfone escolhido em **MICROFONE** (‹ ›) e transcrição com **Whisper local** (Whisper.net, modelo `ggml-small-q5_1.bin` em `%LOCALAPPDATA%\iRacingAssistAI\models\`), com VAD que corta a frase no silêncio. O Whisper **não depende** de pacote de Fala nem do consentimento de fala do Windows.
  - Sem o modelo, o app cai para o reconhecedor do Windows (WinRT), que **só usa o microfone padrão** e exige o pacote de Fala pt-BR + "Reconhecimento de fala online" ligados.
- **Push-to-talk (PTT)**: linha **PTT** no painel. Botão **Definir** → pressione a tecla (com modificadores, ex.: Ctrl+Shift+E) ou o botão do volante/joystick; **Limpar** remove (aí só o botão Ouvir funciona). Semântica: **segurar = falar, soltar = parar**; toque curto (< 350 ms) alterna a escuta pela janela normal de 12 s, e outro toque encerra. Padrão de fábrica: `Ctrl+Shift+E`. Teclas por hook global (`WH_KEYBOARD_LL`); botões de volante por polling `joyGetPosEx` a 60 Hz (até 32 botões; acima disso precisaria de DirectInput). A ligação fica em `PttBinding` no `configuracoes.json`.
- **Uso**: PTT (acima) ou botão **Ouvir (12 s)**; pode falar e pausar, cada frase reconhecida vira pergunta/comando. "quanto combustível tenho?", "coloca 30 litros".
- Baixar o modelo do Whisper (se precisar reinstalar):
  `curl -L -o "%LOCALAPPDATA%\iRacingAssistAI\models\ggml-small-q5_1.bin" https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-small-q5_1.bin` (~190 MB; `ggml-base-q5_1.bin`, ~57 MB, também funciona se colocado na pasta e ajustado `WhisperModel` em `configuracoes.json`).

### Alertas automáticos

O engenheiro fala por iniciativa própria quando algo relevante acontece (`RaceAlertManager` + `SpeechScheduler`, docs/011):

- **Combustível**: não dá para terminar sem parar; autonomia entrando em 3, 2 e 1 voltas (1 e 0 são críticos); consumo da última volta 15% acima da média.
- **Bandeiras**: amarela, azul, preta (crítica), vermelha (crítica), quadriculada (crítica), detritos, última volta (bandeira branca ou 1 volta restante).
- **Motor**: reparo obrigatório (0x80), reparo opcional (0x100), pressão de óleo baixa (crítica), motor apagado (crítica), temperatura de água/óleo, pressão de combustível.
- **Clima**: pista molhada (TrackWetness ≥ 3), secando, começou/parou de chover.
- **Posição** (só em corrida): mudança que se mantém por 8 s.

Prioridades: **crítico** fala na hora; **importante** espera o piloto sair de freada/curva (> 35% de freio ou > 1,4 g lateral); **informativo** só fala com tudo calmo e no máximo a cada 10 s. Pausa mínima de 2,5 s entre falas; alerta com mais de 25 s perde a validade. Cada regra dispara na transição (borda) com cooldown próprio — nada repete a cada leitura. O último alerta aparece em faixa âmbar no rodapé por 14 s.

Perguntas novas: **"quanto preciso economizar?"** → plano de economia (leve até 3%, média até 6%, forte até 10%; acima disso recomenda parar no box).

### Histórico e análise (v0.4)

- **Gravação**: cada volta fechada vira um registro no SQLite (`%LOCALAPPDATA%\iRacingAssistAI\history.db`, tabelas `sessions`, `laps`, `lap_points`): tempo oficial, validade (não passou pela rua de box e foi gravada desde o início da volta), combustível usado, tempos de setor (limites de `SplitTimeInfo.Sectors`) e o **perfil de 101 pontos** por `LapDistPct` (velocidade, acelerador, freio, marcha, tempo na volta). Config `HistoryEnabled` (padrão `true`).
- **Perguntas novas**: "onde estou perdendo tempo?" (compara a última volta com a melhor válida: setor pior, ponto do traçado com maior perda de velocidade, metros de freada antecipada, atraso para voltar ao acelerador), "qual minha volta ideal?" (soma dos melhores setores), "qual minha melhor volta nesse circuito?" (histórico guardado), "qual meu consumo médio com esse carro?" (histórico guardado + setor onde costuma perder), "relatório da corrida". O interpretador antigo segue respondendo "qual minha melhor volta" (da sessão) — as perguntas de histórico exigem "nesse circuito", "guardada", "com esse carro" etc.
- **Relatório pós-sessão**: ao ver a bandeira quadriculada (ou pelo "relatório da corrida"), grava `%LOCALAPPDATA%\iRacingAssistAI\relatorios\relatorio-AAAAMMDD-HHmmss.md` (resumo, melhor volta, volta ideal, consumo, tabela de voltas com setores) e fala o resumo pelo rádio.
- **Importar `.ibt`**: `iRacingAssist.Desktop.exe --import-ibt="C:\caminho\arquivo.ibt"` — lê o arquivo (somente leitura, mapeado em memória), reconstrói as voltas, grava no histórico, salva o relatório em markdown e imprime o resumo (validado em arquivos reais de F4/Adelaide, BMW M2/Oulton e Ray/Oschersleben).
- **Demo acelerada** (para ver alertas e voltas sem esperar): `iRacingAssist.Desktop.exe --demo --timescale=10` → uma volta de 93 s em ~9,3 s.

### IA local (v0.5) — opcional

Arquitetura híbrida (docs/010): o **determinístico responde primeiro** (intenções, cálculos, comandos de box, contexto de conversa). A **IA local só entra quando o determinístico não entendeu** a frase, e nunca executa nada: ela devolve um JSON com intenções nomeadas ou frases do vocabulário dos comandos, que passam pelo mesmo validador e pelo mesmo dispatcher do app.

- **Ativar** em `configuracoes.json`: `"LlmEnabled": true` (padrão `false`), `"LlmProvider": "openai"` (API estilo OpenAI: `POST {LlmEndpoint}/chat/completions` — llama-server, LM Studio, vLLM) ou `"ollama"` (`POST {LlmEndpoint}/api/chat`), `"LlmEndpoint": "http://localhost:8081/v1"` (llama-server) ou `"http://localhost:11434"` (Ollama), `"LlmModel": ""` (vazio = primeiro modelo que o servidor listar), `"LlmTimeoutMs": 4000`.
- **Contrato**: o modelo responde `{"actions":[{"intent":"<INTENÇÃO>","phrase":"<frase>"}],"reply":""}`; só valem intenções da lista do app (ou `CarCommand`/`ChatCommand` com uma frase que o `CarCommandParser` aceite); `reply` só é usado para conversa e é **descartado se tiver números** (a IA não pode inventar telemetria). Até 3 ações por frase; timeout curto; qualquer erro/timeout/resposta inválida cai na resposta determinística.
- **Contexto**: cada chamada leva um resumo da telemetria (pista, carro, volta, combustível, consumo, autonomia, voltas restantes, posição, melhor/última volta) e o modelo não deve inventar números além daqueles.
- **Memória de conversa (determinística)**: perguntas encadeadas — "quanto estou gastando?" → "e para terminar?" responde quanto falta; "e quantas voltas?" responde a autonomia. Frase nova: "quanto estou gastando?" responde o consumo médio por volta e a base do cálculo.
- **Frase composta (determinística)**: "coloca 30 litros no box e não troca os pneus" executa as duas partes (até 3), só depois de confirmar que todas passam no parser.
- **Status na interface**: pílula "IA local: …" ao lado do status de conexão (tooltip com provedor/endpoint/modelo/timeout).
- **Modelos de raciocínio** (Qwen3/Ornith etc. com `--reasoning on`): o cliente manda `chat_template_kwargs: {"enable_thinking": false}` (Ollama: `"think": false`) para o JSON sair direto em `content`; se ainda assim vier vazio, tenta ler `reasoning_content`. Medido com `Ornith-1.5-9B-Q6_K` em llama-server (8081, GPU): 165–335 ms por chamada.

### Dados locais

- Configuração: `%LOCALAPPDATA%\iRacingAssistAI\configuracoes.json`
- Memória de consumo: `%LOCALAPPDATA%\iRacingAssistAI\memoria_combustivel.json`
- Log: `%LOCALAPPDATA%\iRacingAssistAI\logs\app-AAAAMMDD.log`

## Estrutura

```
src/iRacingAssist.Core       domínio, combustível, intenções, comandos, alertas, análise, caminhos do produto (sem dependências)
src/iRacingAssist.Telemetry  leitura da SDK e de .ibt, fonte simulada, poller, broadcast (P/Invoke), ElevationGuard
src/iRacingAssist.Voice      voz SAPI, Whisper local (Whisper.net + VAD NAudio), DSP do rádio, bips
src/iRacingAssist.History    histórico em SQLite (sessões, voltas, perfis de 101 pontos)
src/iRacingAssist.AI         IA local opcional (OpenAI-compatível/Ollama) — só como reserva do determinístico
src/iRacingAssist.Desktop    aplicativo WPF (MVVM), instanciação manual, Serilog, CLI (diagnóstico, .ibt)
tests/iRacingAssist.Tests    xUnit (348 testes)
instalador/                  Instalar.bat / Desinstalar.bat (por usuário)
docs/                        arquitetura, matriz da SDK, pendências, análise da referência (iRacing AI Radio)
```

## Testes

```
dotnet build iRacingAssistAI.slnx
dotnet test iRacingAssistAI.slnx --no-build
```

Cobrem: interpretador de perguntas e de comandos de box/chat, cálculo de combustível (mediana, margem, corrida por voltas e tempo, memória, consumo instantâneo), dispatcher (validação, piloto no carro, envio, confirmação, timeout, recusa), chat macros do `app.ini`, memória por carro+pista, simulador (incluindo estado de box), leitura da memória compartilhada da SDK, empacotamento do broadcast, DSP/bips do rádio e geração de áudio pela voz pt-BR.

## Limites conhecidos (ver `docs/pendencias.md`)

- Caminho de leitura e de **escrita** validados contra memória sintética e simulador interno, **não** ainda numa sessão real do iRacing.
- Comandos de box só são aceitos pelo iRacing com o piloto dentro do carro; se o iRacing estiver elevado (admin) e o app não, o Windows (UIPI) descarta o broadcast — o app detecta e avisa.
- Sem alertas automáticos, histórico/análise de pilotagem, LLM local, instalador e PTT por botão do volante (próximas etapas).
- A SDK não oferece comando de farol/limpador; isso não é prometido.
