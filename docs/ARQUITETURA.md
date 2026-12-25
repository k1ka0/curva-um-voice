# Arquitetura — iRacing Assist AI

## Decisões que valem para todo o projeto

1. **Somente leitura da SDK oficial.** Memória compartilhada `Local\IRSDKMemMapFileName`, evento `Local\IRSDKDataValidEvent` (reservado), broadcast documentado para comandos. Sem injeção de DLL, sem escrever memória, sem engenharia reversa. O Sporting Code (8.1.1.2) proíbe automatizar volante, freio ou acelerador: o assistente nunca toca nisso.
2. **Determinístico primeiro, LLM depois.** Os comandos operacionais passam por `IntentParser` (regras, sem modelo). O LLM, quando entrar (v0.5), só vai classificar intenção e explicar — nunca executa ação e nunca inventa número: todo valor vem de `RaceEngineerState`.
3. **Voz do Windows (System.Speech).** Sem dependências externas de STT/TTS. Sintetizador SAPI com voz pt-BR; reconhecimento por ditado SAPI, que depende do pacote de Fala pt-BR. Toda a voz fica atrás de `ISpeechSynthesizer` / `ISpeechRecognizer`, então Whisper/Piper podem entrar depois sem tocar no resto.
4. **Quatro projetos, não dez.** `Core`, `Telemetry`, `Voice`, `Desktop`. Cada projeto a mais é DI, referência e build para manter; a modularidade está nas pastas e nos contratos.
5. **A janela é burra.** Cálculo, intenção e frase ficam em `Core`, testados sem WPF. `MainViewModel` só formata para exibição.
6. **Nada de número inventado.** Variável ausente na SDK → `null` → a tela mostra "—" e a frase diz que não tem o dado.

## Fluxo

```
iRacing (memória compartilhada)               SimulatedTelemetrySource (--demo)
             |                                            |
             +------------------> ITelemetrySource <------+
                                     |
                        TelemetryPoller (thread próprio, 10 Hz, BelowNormal)
                                     |
                          TelemetrySnapshot (record imutável)
                                     |
                    RaceEngineerService.Process  --> FuelTracker (consumo por volta)
                                     |            --> FuelPlanCalculator (autonomia, veredito)
                                 RaceEngineerState
                                     |
              +----------------------+----------------------+
              |                                             |
     MainViewModel (WPF, Dispatcher)              CommandRouter
              |                                    | IntentParser (texto -> intenção)
        painel Bound                              | EngineerSpeech (intenção + estado -> frase)
              |                                    |
              +--- botão "Ouvir" / Ctrl+Shift+E ---> ISpeechRecognizer (WindowsRecognizer)
                                                   |
                                              ISpeechSynthesizer (WindowsSynthesizer) -> alto-falante
```

### Comandos de box e chat (v0.2)

```
texto/fala -> IntentParser (perguntas) --casou--> EngineerSpeech -> resposta
                   | nao casou
                   v
           CarCommandParser (comandos de box/chat) --casou--> CarRequest
                   |
                   v
          PitCommandDispatcher.Execute(request)
            1. conectado?                       nao -> Rejected
            2. piloto no carro? (OnTrack|OnPitRoad) nao -> Rejected
            3. resolve o pedido com o estado (ex.: FuelToFinish usa mediana/margem)
            4. valida parametros
            5. ICarCommandSender.SendPitCommand / SendChatMacro
            6. (se verificavel) guarda a expectativa e espera ate 2 s
                   ^
                   | OnSnapshot(snapshot) a cada leitura
            7. PitSvFlags/PitSvFuel atendem? -> Confirmed  |  janela expirou -> NotConfirmed
```

- `ICarCommandSender`: live = `IRacingBroadcastSender` (broadcast oficial, `SendNotifyMessage`), demo = o proprio `SimulatedTelemetrySource` (aplica o comando no estado que o `Read()` devolve). `AppHost.SwitchableSender` encaminha para a fonte atual.
- A expectativa de confirmacao e derivada dos passos enviados: pneus -> bits 0x01–0x08, combustivel -> bit 0x10 + `PitSvFuel` dentro de 5%, esvaziar -> bits zerados, etc. Onde nao existe variavel de confirmacao (composto de pneu, chat), o feedback e `Sent` com "não tem confirmação pela telemetria".
- `ChatMacroLibrary` le `Documentos\iRacing\app.ini` (secao `[Autochat Messages]`) e acha o slot pela frase ("Pitting In", "Pass Left"...). Envia o indice zero-based.
- `ElevationGuard` (Telemetry): se `iracingsim64dx11.exe` esta elevado e o app nao, avisa na faixa do box (UIPI descarta o broadcast silenciosamente).

### Memória de consumo (carro + pista)

`FuelMemoryStore`: JSON em `%LOCALAPPDATA%\iRacingAssistAI\memoria_combustivel.json`, chave `carro@pista` normalizada, ultimas 20 amostras, media aparada (10% de cada ponta com 6+ amostras). O `RaceEngineerService` grava cada volta limpa medida, zera o `FuelTracker` quando muda carro/pista e usa a memoria como estimativa ja na volta 1. Prioridade do consumo: medido (mediana) > instantaneo (`FuelUsePerHour`) > memoria.

### Rádio (voz com efeito)

`WindowsSynthesizer` sintetiza a SAPI para um `MemoryStream` em PCM 16 kHz mono (`SetOutputToAudioStream`), converte para float, aplica `RadioEffect` (BQ passa-faixa 250–4600 Hz, presenca 1,7–3,3 kHz, `tanh(1,45)`, chiado 0,004, pico 0,9), envolve com `RadioBeeps.Open/Close` (1680 Hz/62 ms e 1340 Hz/52 ms, com estalos de squelch) e toca com `NAudio.Wave.WaveOut` numa thread de trabalho; nova fala cancela a anterior (geracao). Config: `RadioEffect`, `RadioBeeps`.

## Projetos

### iRacingAssist.Core (net10.0)
- `Telemetry/TelemetrySnapshot` — leitura instantânea, todos os campos anuláveis. `FlagNames` traduz as bandeiras (`irsdk_Flags`).
- `Strategy/FuelTracker` — observa `(FuelLiters, Lap, OnPitRoad)`; mede o consumo no cruzamento de linha; descarta volta com reabastecimento, pit ou consumo < 0,05 L; janela das últimas 10 voltas; mediana, média, máximo.
- `Strategy/FuelPlanCalculator` — autonomia (`floor(fuel / mediana)`), voltas restantes (por voltas, por total−volta atual, ou por tempo/volta estimada), combustível necessário `(voltas + margem) × mediana`, veredito `Enough / Marginal / NotEnough / Unknown`.
- `Engineer/RaceEngineerService` — mantém o `FuelTracker` e publica `RaceEngineerState`.
- `Commands/IntentParser` — normaliza (minúsculas, sem acento, sem pontuação) e casa frases em ordem de prioridade. Comandos de pit e de controles do carro caem em intenções próprias, respondidas como não disponíveis.
- `Commands/EngineerSpeech` — frases em pt-BR com números no formato brasileiro (`18,5 litros`, `1:33.104`). Nega quando não há dado.
- `Formatting/RaceFormat` — formatação pt-BR; `Config/AppConfig` — JSON em `%LOCALAPPDATA%\iRacingAssistAI`.

### iRacingAssist.Telemetry (net10.0-windows)
- `IRacingSdkSource` — abre a memória compartilhada, lê o cabeçalho, **descobre o layout** (`irsdk_header` clássico com `varBuf` em 44, ou estendido com `curBufTickCount` + `curBuf` em 48), lê os `varHeader` por nome (nunca por offset fixo), recarrega o YAML `SessionInfo` quando `sessionInfoUpdate` muda, copia a linha do buffer atual e monta o snapshot. Reconexão: nova tentativa a cada 2 s quando a memória não existe.
- `SessionYaml` — POCOs com `YamlDotNet` e `IgnoreUnmatchedProperties`; campos ausentes não quebram.
- `SimulatedTelemetrySource` — corrida longa em Interlagos (40 voltas, 93 s/volta, 2,4 L/volta, 30 L iniciais, tanque 46 L), chuva nas voltas 15–28 (pista 4/6/3, volta mais lenta) e paradas de box simuladas (26 s, abastece o pedido — sem pedido enche o tanque — troca pneus e zera o serviço); relógio injetável para testes determinísticos. **Sempre** `Mode = Demo`.
- `TelemetryPoller` — thread `BelowNormal`, intervalo 100 ms, publica o snapshot; exceção vira evento `Failed` e o app continua.

### iRacingAssist.Voice (net10.0-windows, System.Speech 10.0.0)
- `WindowsSynthesizer` — escolhe a voz pt-BR instalada (ou a preferida da configuração), `SpeakAsync` com cancelamento da fala anterior, volume e velocidade.
- `WindowsRecognizer` — ditado `DictationGrammar` em pt-BR; `IsAvailable` falso e mensagem clara quando o pacote de Fala não existe.
- `SpeechSupport` — sondagem do que a máquina tem (vozes e reconhecedores), sem lançar exceção.

### iRacingAssist.History (net10.0, Microsoft.Data.Sqlite 11)
- `LapHistoryStore`: banco `history.db` (sessions / laps / lap_points), resumo por carro+pista (melhor volta, consumo médio, setor onde costuma perder) e consulta de voltas válidas.
- Gravado na thread do poller (fora da UI): `AppHost.TrackHistory` → `LapRecorder.Observe` → `SaveLap` quando a volta fecha.

### iRacingAssist.AI (net10.0, sem dependências)
- `LlmPrompt`: prompt do sistema (lista fechada de intenções + vocabulário de comandos) e parser do JSON do modelo com filtros (intenção fora da lista cai, `CarCommand` sem frase cai, `reply` com número cai, máximo de ações).
- `OpenAiCompatibleLlmClient` / `OllamaLlmClient`: HTTP com timeout curto; nunca lançam exceção (retornam null).
- `AiAssistant`: determinístico primeiro (`CommandRouter.Route`); se não entendeu, chama a IA, revalida cada ação no `CommandRouter` (comandos passam pelo `CarCommandParser` + `PitCommandDispatcher`) e junta as respostas.

### iRacingAssist.Desktop (net10.0-windows, WPF)
- `Services/AppHost` — composição manual (config, Serilog, serviço, router, voz, poller) e troca da fonte em tempo de execução (demonstração ↔ iRacing).
- `ViewModels/MainViewModel` — estado da tela; recebe o snapshot e formata; comanda escuta, pergunta digitada, teste de voz e alternância de modo.
- `MainWindow` — tema escuro, barra de título escura (DWM), hotkey global `Ctrl+Shift+E` (`RegisterHotKey`), Enter no campo de texto.
- `Theme/WindowTheme` — `DwmSetWindowAttribute` 20/35.

### Análise de pilotagem (v0.4, em Core/Analysis)
- `LapRecorder`: perfil de 101 pontos + setores oficiais; volta só é válida se gravada desde o início e sem rua de box; ressincroniza o tempo quando a SDK ainda devolve o tempo da volta anterior logo após cruzar a linha.
- `DrivingPerformanceAnalyzer`: comparação volta a volta (setores, ponto de maior perda de velocidade, freada antecipada em metros, atraso de aceleração em segundos), volta ideal, setor habitual pior.
- `SessionReport`: resumo falado + markdown.
- `IbtFile`/`IbtImporter` (Telemetry): leitura de `.ibt` mapeado em memória (header 112 B, diskSubHeader 32 B, varHeaders 144 B, YAML, quadros de `bufLen`).

## Produto e caminhos (v1.0)
- Nome do produto: **Curva Um Voice** — exe `CurvaUmVoice.exe` (AssemblyName), versão 1.0.0; a linha "compatível com iRacing®" é só indicação de compatibilidade.
- `AppPaths` (Core/Config): `%LOCALAPPDATA%\CurvaUmVoice` com `configuracoes.json`, `history.db`, `memoria_combustivel.json`, `models\`, `relatorios\`, `logs\`; `Migrate` copia os dados da pasta antiga `iRacingAssistAI` na primeira execução.
- Janela: tamanho normal 1240×1010 e **modo compacto** 470×190 sempre visível; `MainWindow` aplica o estado de tamanho/posição vindo do ViewModel (sem binding em Window.Width, que se mostrou instável).
- `DiagnosticReport`: diagnóstico do ambiente (botão e `--diagnostico`).

## Conformidade

- Termos do iRacing: `https://www.iracing.com/legal/` (ToU/EULA) e o artigo de suporte "Third-Party Development: Please Review the iRacing Terms". O iRacing não pré-aprova apps; a responsabilidade é do autor.
- Sporting Code 8.1.1.2 ("Automated Driving Inputs") — nada de volante, freio, acelerador, embreagem ou câmbio.
- Pit commands do broadcast só funcionam com o piloto dentro do carro (comentário oficial em `irsdk_defines.h`).
