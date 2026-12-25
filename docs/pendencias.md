# Pendências — iRacing Assist AI

Itens não bloqueantes registrados durante o desenvolvimento. O que bloqueia o usuário é avisado na hora.

## Bloqueia funcionalidade (mas não o desenvolvimento)

- **P-01 — Reconhecimento de voz: pacote instalado e consentimento ativado; falta o teste de fala do piloto.** Nesta máquina o pacote de Fala pt-BR foi instalado pelo usuário (reconhecedor OneCore "pt-BR Embedded DNN v11.1") e o consentimento "Reconhecimento de fala online" foi ativado (`HKCU\...\Speech_OneCore\Settings\OnlineSpeechPrivacy\HasAccepted = 1`). O `System.Speech.Recognition.InstalledRecognizers()` **continua vazio** mesmo com o pacote instalado — no Windows 11 o pacote entrega o reconhecedor para a API WinRT (`Windows.Media.SpeechRecognition`), que é o que o app usa desde esta etapa (`WinRtRecognizer`; projetos Voice/Desktop/Tests com TFM `net10.0-windows10.0.19041.0`). Estado verificado por automação: o botão **Ouvir** inicia a sessão contínua sem erro (log "Reconhecimento pronto (Windows, pt-BR)"). **Falta**: falar de verdade e conferir (a) se a frase é reconhecida em pt-BR, (b) se a pergunta vira resposta e (c) se um comando de box é enviado. Erros conhecidos e já tratados: `0x80045509` ("speech privacy policy was not accepted") → mensagem pedindo o toggle de Fala; microfone bloqueado → mensagem pedindo o toggle de Microfone; `TimeoutExceeded` no fim da sessão (silêncio) é fim normal, não erro.
- **P-02 — Leitura e escrita no iRacing real não verificadas.** O caminho de memória foi validado contra memória sintética (`SdkMemoryTests`, layouts 44 e 48) e os comandos contra o simulador interno (`--demo`) e o teste de empacotamento. Falta abrir o iRacing, entrar na pista e rodar `INICIAR_IRACING.bat`, então testar: (a) leitura (combustível, volta, circuito, posição); (b) envio de comando de box e leitura de volta em `PitSvFlags` (log e faixa "BOX MARCADO"); (c) um atalho de chat; (d) comportamento com o iRacing como administrador (UIPI).
- **P-04 — Hotkey `Ctrl+Shift+E`** registrada via `RegisterHotKey`; não foi possível automatizar o teste com o jogo em foco. Testar manualmente.
- **P-19 — Índice do macro de chat.** Adotamos índice zero-based (0..14 → `AutoChatStr1..15`) com base no achado de campo do app de referência ("verificado em jogo"); o comentário do `irsdk_defines.h` fala em "1-15". Se no teste real "Avisa que vou entrar no pit" disparar o atalho errado, ajustar em `IRacingBroadcastSender.SendChatMacro`.
- **P-20 — Composto de pneu não tem confirmação.** `PitCommandMode.tc` (modo 12) é enviado, mas não há variável de telemetria que confirme o composto selecionado para o próximo pit (`PlayerTireCompound` é o composto atual). O app diz "não tem confirmação pela telemetria" em vez de afirmar que marcou.

## Próximas etapas (na ordem)

- **v0.3 — Alertas + SpeechScheduler + estratégia.**
  - Alertas com níveis e cooldown a partir da referência: combustível em 3 / 2 / 1 voltas, entrada no pit (com o resumo do que está marcado), bandeiras (amarela, azul, branca, quadriculada), clima (`TrackWetness`, `Precipitation`), `EngineWarnings` (reparo obrigatório 0x80 / opcional 0x100), dano.
  - `SpeechScheduler`: segurar fala de baixa prioridade quando `Brake`/`LatAccel` estão altos (frenagem/curva).
  - Economia de combustível: alvo em L/volta, níveis leve/média/forte, teto de 10% ("precisa parar" acima disso).
  - Perda real no pit (medir uma parada: tempo na rua de box, parado, vazão L/s, tempo de troca de 2/4 pneus, se pneus e combustível correm em paralelo).
- **v0.4 — Histórico e análise.** SQLite/relatórios, perfil de volta em 101 pontos por `LapDistPct` + setores oficiais (`SplitTimeInfo`), volta ideal, "onde estou perdendo tempo", deltas oficiais, importação de `.ibt`, relatório pós-corrida.
- **v0.5 — LLM local.** Ollama opcional, tool-calling apenas sobre as intenções já validadas, timeout curto, fallback determinístico.
- **v1.0 — Distribuição.** Instalador, diagnóstico, modo compacto, gráficos, nome de produto próprio (evitar a marca "iRacing" em distribuição).

## Dívidas técnicas / limitações conhecidas

- **P-05** — Palavra de ativação ("Engenheiro") e escuta contínua: adiadas. Whisper/SAPI ditado não são wake-word engines; só depois de medir custo de CPU com o iRacing rodando.
- **P-07** — PTT por botão do volante (segurar = falar): hoje é hotkey/alternância + campo de texto. A referência faz polling de joystick (60 Hz); em C# dá-se por `joyGetPosEx` (limite de 32 botões) ou DirectInput — decidir na etapa de voz.
- **P-09** — Sem gravação de sessão (`.jsonl`) para replay/regressão.
- **P-13** — Demonstração: consumo fixo (2,4 L/volta), tanque de 46 L, 12 voltas de 93 s; estado de box simulado em memória.
- **P-15** — Reconexão testada só em modo sintético; validar troca treino → corrida no sim real.
- **P-16** — Logs em `%LOCALAPPDATA%\iRacingAssistAI\logs\app-AAAAMMDD.log`; configuração em `...\configuracoes.json` (gravada a cada início: `RadioEffect`, `RadioBeeps`, `MarginLaps`, `SpeechVolume`...); memória de consumo em `...\memoria_combustivel.json`.
- **P-17** — O reconhecedor SAPI é ditado livre: ajuste de vocabulário para comandos de box ("trinta litros", "pneu dianteiro esquerdo") fica para quando o pacote de Fala estiver instalado. Números falados por extenso ("trinta litros") não são interpretados: só dígitos ("30 litros").
- **P-18** — Efeito de rádio: filtro passa-faixa 250–4600 Hz, presença 1,7–3,3 kHz (+0,22), saturação `tanh(1,45)`, chiado 0,004, pico normalizado em 0,9; bips 1680 Hz/62 ms (abertura) e 1340 Hz/52 ms (fechamento) com estalos de squelch. Receita adaptada do iRacing AI Radio; **ouvido do piloto é a única verificação** de timbre e volume (teste `RadioDspTests` só mede durações, frequência e atenuação fora da faixa).
- **P-21** — `Avisa que vou entrar no pit` e demais frases de chat dependem de o atalho existir no `app.ini`; nesta máquina existem os 15 padrão (`Pitting In` no slot 1, etc.).

## Resolvidos nesta etapa

- **P-03 (era: codificação do broadcast)** — confirmada no fonte do `pyirsdk`: `wParam = tipo | (var1 << 16)`, `lParam = var2 | (var3 << 16)`, `SendNotifyMessageW(HWND_BROADCAST, RegisterWindowMessage("IRSDK_BROADCASTMSG"))`. Testado em `Broadcast_PackDoComandoDeCombustivel`.
- **P-08 (era: semântica de `SessionLapsRemain`)** — adotado `SessionLapsRemainEx` (32767 = sessão sem limite de voltas), com fallback para `SessionLapsRemain`, total−volta e tempo/volta.
- **P-22 (era: "comandos de pit na próxima etapa")** — implementado: combustível exato, até o fim, tanque cheio, cancelar; pneus (4, eixo, canto, limpar); composto seco/chuva; reparo rápido; para-brisa; limpar tudo; chat por atalho.
- **P-23 (era: bips de pit/entrada)** — não confundir com os bips de rádio: a referência tem bips de abertura/fechamento do PTT, implementados.
