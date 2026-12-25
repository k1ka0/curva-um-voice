# Pendências — iRacing Assist AI

Itens não bloqueantes registrados durante o desenvolvimento. O que bloqueia o usuário é avisado na hora.

## Bloqueia funcionalidade (mas não o desenvolvimento)

- **P-01 — Reconhecimento de voz: motor trocado para Whisper local com escolha de microfone; falta o teste de fala do piloto.** Com o pacote de Fala pt-BR instalado o Windows 11 só registra o reconhecedor OneCore (o `System.Speech` fica vazio), e o `SpeechRecognizer` WinRT **não aceita escolher o microfone** (sempre o padrão). Por isso o app passou a capturar pelo NAudio (dispositivo escolhido em `InputDevice`) e transcrever com **Whisper local** (`Whisper.net` + `ggml-small-q5_1.bin` em `%LOCALAPPDATA%\iRacingAssistAI\models\`, VAD de 30 ms/corte em 650 ms de silêncio, prompt com o vocabulário de corrida, `WithNoContext`). O WinRT continua como fallback quando o modelo não existe. Estado verificado por automação: model load + transcrição de fala sintetizada em pt-BR (`WhisperSttTests`), listagem e resolução de dispositivos (`AudioDevicesTests`), segmentação VAD (`VadSegmenterTests`). **Falta**: falar no microfone real e conferir a transcrição de comandos de fala.
- **P-01b — Push-to-talk configurável: validado com tecla simulada; falta o botão do volante real.** `PushToTalkService` (Desktop): hook global de teclado com modificadores (combinação exata), polling de joystick `joyGetPosEx` a 60 Hz com limite de 32 botões do winmm (volantes que expõem mais botões exigiriam DirectInput), índice do aparelho re-resolvido pelo nome a cada ~2 s, supressão de auto-repetição após capturar a ligação. Verificado por automação: captura de tecla, segurar/soltar, toque curto alternando a janela. **Falta**: apertar um botão do volante de verdade. Se o volante tiver mais de 32 botões, o botão excedente não aparece — trocar para DirectInput/HID.
- **P-02 — Leitura e escrita no iRacing real não verificadas.** O caminho de memória foi validado contra memória sintética (`SdkMemoryTests`, layouts 44 e 48) e os comandos contra o simulador interno (`--demo`) e o teste de empacotamento. Falta abrir o iRacing, entrar na pista e rodar `INICIAR_IRACING.bat`, então testar: (a) leitura (combustível, volta, circuito, posição); (b) envio de comando de box e leitura de volta em `PitSvFlags` (log e faixa "BOX MARCADO"); (c) um atalho de chat; (d) comportamento com o iRacing como administrador (UIPI).
- **P-04 — (resolvido)** `RegisterHotKey` fixo em `Ctrl+Shift+E` foi substituído pelo push-to-talk configurável (P-01b).
- **P-19 — Índice do macro de chat.** Adotamos índice zero-based (0..14 → `AutoChatStr1..15`) com base no achado de campo do app de referência ("verificado em jogo"); o comentário do `irsdk_defines.h` fala em "1-15". Se no teste real "Avisa que vou entrar no pit" disparar o atalho errado, ajustar em `IRacingBroadcastSender.SendChatMacro`.
- **P-20 — Composto de pneu não tem confirmação.** `PitCommandMode.tc` (modo 12) é enviado, mas não há variável de telemetria que confirme o composto selecionado para o próximo pit (`PlayerTireCompound` é o composto atual). O app diz "não tem confirmação pela telemetria" em vez de afirmar que marcou.

## Próximas etapas (na ordem)

- **v0.3 — Alertas + SpeechScheduler + estratégia — FEITO (25/12).** `RaceAlertManager` (combustível 3/2/1/0 voltas, falta para terminar, consumo 15% acima da média; bandeiras amarela/azul/preta/vermelha/quadriculada/detritos/última volta; motor: reparo obrigatório/opcional, pressão de óleo crítica, motor apagado, temperaturas e pressão de combustível; clima: pista molhada/secando, chuva começou/parou; posição em corrida após 8 s estável), por borda com cooldown; `SpeechScheduler` (crítico imediato, importante fora de freada/curva, informativo no silêncio; pausa 2,5 s; TTL 25 s); `FuelEconomyPlanner` ("quanto preciso economizar?", níveis leve/média/forte/teto 10% → parar). Verificado por 280 testes e no modo demo (alerta de falta falado + faixa âmbar). **Falta da v0.3**: medir a **perda real no pit** (tempo na rua de box, parado, vazão L/s, tempo de troca de pneus, se pneus e combustível correm em paralelo) — só com uma parada real no iRacing; até lá o cálculo de pit continua sem esse dado.
- **v0.4 — Histórico e análise.** SQLite/relatórios, perfil de volta em 101 pontos por `LapDistPct` + setores oficiais (`SplitTimeInfo`), volta ideal, "onde estou perdendo tempo", deltas oficiais, importação de `.ibt`, relatório pós-corrida.
- **v0.5 — LLM local.** Ollama opcional, tool-calling apenas sobre as intenções já validadas, timeout curto, fallback determinístico.
- **v1.0 — Distribuição.** Instalador, diagnóstico, modo compacto, gráficos, nome de produto próprio (evitar a marca "iRacing" em distribuição).

## Dívidas técnicas / limitações conhecidas

- **P-05** — Palavra de ativação ("Engenheiro") e escuta contínua: adiadas. Whisper/SAPI ditado não são wake-word engines; só depois de medir custo de CPU com o iRacing rodando.
- **P-07 — (resolvido)** PTT por tecla ou botão do volante com `PushToTalkService` (hook de teclado + `joyGetPosEx` a 60 Hz, 32 botões). Volante do piloto tem 25 botões — dentro do limite.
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
