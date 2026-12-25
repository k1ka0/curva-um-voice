# Análise da referência: iRacing AI Radio v3.2.0 (Python)

Fonte analisada: `C:\Users\Admin\Downloads\iRacing_AI_Radio_v3.2.0\iRacing_AI_Radio` (Python, ~11 mil linhas, autor Ivan Alkmim Neto, sem arquivo de licença no pacote).
Uso no nosso projeto: **só ideias, receitas e achados de campo** — nada de código copiado; tudo reimplementado em C# com testes próprios. Sem licença explícita, copiar código não seria correto.

## O que o aplicativo é

- **Python 3.12**, `pyirsdk` (leitura da memória compartilhada + broadcast), **Google Gemini** (áudio nativo + function calling, ou seja, STT e raciocínio na nuvem), `edge-tts`/OneCore para falar, `pygame` para botões do volante, `customtkinter` na interface.
- **Sob demanda**: só fala quando o piloto segura o PTT (ou aperta um "botão rápido"); alertas proativos existem mas são opcionais.
- 12 ferramentas de LLM (`set_pit_fuel`, `auto_fuel_to_finish`, `fill_tank`, `clear_pit_fuel`, `set_pit_tires`, `clear_pit_tires`, `set_tire_compound`, `set_fast_repair`, `set_windshield`, `clear_all_pit`, `send_chat_macro`, `get_session_debrief`), com confirmação imediata determinística ("Copiado. ...") para não pagar uma segunda ida ao modelo.

## O que agregamos (implementado agora)

| Ideia da referência | Como ficou no nosso projeto |
|---|---|
| Comandos de box via broadcast: combustível, pneus por canto, composto, reparo rápido, para-brisa, limpar tudo | `CarCommandParser` + `PitCommandDispatcher` (Core) + `IRacingBroadcastSender` (Telemetry). 16 comandos de fala/escrita em pt-BR |
| Codificação do broadcast | Confirmada na fonte do `pyirsdk`: `wParam = tipo \| (var1 << 16)`, `lParam = var2 \| (var3 << 16)`, `SendNotifyMessage(HWND_BROADCAST, RegisterWindowMessage("IRSDK_BROADCASTMSG"))`. Testado em `Broadcast_PackDoComandoDeCombustivel` |
| Atalhos de chat do iRacing (`AutoChatStr1..15`) disparados por voz | `ChatMacroLibrary` lê `Documentos\iRacing\app.ini`, acha o slot pela frase ("Pitting In", "Pitting Out", "Pass Left"...), envia índice zero-based. 15 atalhos detectados nesta máquina |
| Memória de consumo por carro+pista entre sessões | `FuelMemoryStore` (JSON em `%LOCALAPPDATA%\iRacingAssistAI\memoria_combustivel.json`), média aparada das últimas 20 voltas — permite calcular abastecimento na volta 1 |
| `FuelUsePerHour` como estimativa antes da 1ª volta | `FuelPlanCalculator.InstantRatePerLap`: L/h ÷ 3600 × melhor volta |
| `SessionLapsRemainEx` (32767 = sem limite) | Adotado em `RemainingLaps`; resolve a dúvida P-08 sobre `SessionLapsRemain` |
| Pneu de chuva/seco = `PitCommandMode.tc` (modo 12) | Implementado; sem confirmação pela telemetria (marcado como "não verificável") |
| Bips de rádio F1 + filtro de "pit wall" | `RadioBeeps` (1680 Hz/62 ms + estalo na abertura; 1340 Hz/52 ms + squelch no fechamento) e `RadioEffect` (passa-faixa 250–4600 Hz, presença 1,7–3,3 kHz, saturação suave, chiado discreto) aplicados à voz SAPI via NAudio |
| UIPI: iRacing como administrador bloqueia o broadcast de um app sem elevação | `ElevationGuard` (lê o token do `iracingsim64dx11.exe`) + aviso na faixa do box |
| Aviso de que a confirmação é da telemetria, não do envio | Estados `Sent / Confirmed / NotConfirmed / Rejected` por `PitSvFlags`/`PitSvFuel`, com janela de 2 s |

## O que ficou para as próximas etapas (com base na referência)

- **Perfil de volta e mini-setores** (`LapProfiler`): amostras (LapDistPct, SessionTime) → perfil de 101 pontos → setores oficiais via `SplitTimeInfo.Sectors[].SectorStartPct` → "onde estou perdendo tempo" + volta ideal. É exatamente o desenho que queremos na v0.4; o código deles é uma boa referência de algoritmo (interpolação, detecção de volta limpa, descarte de voltas com pit).
- **Perda real no pit** (`PitLossTracker`) e **tempo de pit por amostragem** (vazão de combustível L/s medida, tempo de troca de 2/4 pneus, pneus em paralelo com o abastecimento) — alimenta a estratégia v0.3.
- **Alertas proativos** com níveis e cooldown (combustível em 3/2/1 voltas, entrada no pit com resumo do que está marcado, bandeiras, clima, avisos de motor, reparo obrigatório/opcional via `EngineWarnings` 0x80/0x100) — v0.3, junto com o `SpeechScheduler`.
- **Economia de combustível** (alvo em L/volta, níveis leve/média/forte, teto de 10% para considerar "parar é obrigatório") — v0.3.
- **PTT por botão do volante** (eles usam polling de joystick do pygame a 60 Hz, segurar = falar) — nosso `Push-to-talk` ainda é hotkey/alternância; fica para a etapa de voz.
- **Relatório pós-corrida em TXT/CSV** e **botões rápidos** (respostas instantâneas sem IA) — bons candidatos para v0.4.
- **Telemetria mais rica**: `CarLeftRight` (carro ao lado), `PlayerTrackSurface`, `LFwearM/RFwearM/LRwearM/RRwearM` (desgaste no pit), `TrackWetness`, `Precipitation`, `WeatherDeclaredWet`, `dcBrakeBias`, `dcTractionControl`, `dcABS`, `PitRepairLeft`, `PitOptRepairLeft`, `FastRepairAvailable`, `LapDeltaToBestLap` — já estão mapeados na matriz.

## O que não vamos copiar/praticar

- **LLM na nuvem** (Gemini) com áudio nativo: fere a regra de execução local. Nossa IA, quando entrar (v0.5), é um modelo local via Ollama com tool-calling só sobre as intenções já validadas — e as perguntas operacionais continuam determinísticas.
- **Dependência de `edge-tts`** (online) para falar: mantemos a voz SAPI do Windows.
- **Alertas sem `SpeechScheduler`**: eles disparam alertas quando um limiar muda; num rádio útil o alerta precisa respeitar frenagem/curva (nosso plano da v0.3).
- **Escrever no `app.ini`** para editar os atalhos de chat: por agora só lemos; escrita no arquivo do simulador é área sensível.
