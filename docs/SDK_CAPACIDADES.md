# Matriz de capacidades da SDK — iRacing

Vocabulário: **SUPORTADO**, **PARCIALMENTE_SUPORTADO**, **NÃO_SUPORTADO**, **NÃO_VERIFICADO**, **BLOQUEADO_POR_CONFORMIDADE**.
"Implementado" indica que o app já usa; "Status SDK" é sobre a SDK.

Fontes: `irsdk_defines.h` (constantes, enums, layouts), `pyirsdk` (fonte do broadcast e do enum de pit), e o aplicativo de referência iRacing AI Radio (ver `ANALISE_REFERENCIA_Iracing_AI_Radio.md`), que exercita o broadcast há várias versões.

> Validação: o leitor de memória é validado contra memória compartilhada **sintética** com os dois layouts de cabeçalho (`tests/SdkMemoryTests.cs`); o caminho de **escrita** é validado contra o simulador interno (`--demo`) e pelo teste de empacotamento (`Broadcast_PackDoComandoDeCombustivel`). **Sessão real do iRacing: NÃO_VERIFICADO** (P-02).

## Leitura de telemetria

| Funcionalidade | Variável / comando | Acesso | Disponibilidade | Restrições | Status SDK | Implementado |
|---|---|---|---|---|---|---|
| Nível de combustível | `FuelLevel`, `FuelLevelPct` | leitura | todos | — | SUPORTADO | sim |
| Consumo instantâneo | `FuelUsePerHour` | leitura | todos | usado como estimativa até a 1ª volta fechar | SUPORTADO | sim (fallback) |
| Capacidade do tanque | `DriverInfo.DriverCarFuelMaxLtr` (YAML) | leitura | todos | — | SUPORTADO | sim (tanque cheio) |
| Velocidade | `Speed` (m/s → km/h) | leitura | todos | — | SUPORTADO | sim |
| Motor | `RPM`, `Gear`, `Throttle`, `Brake` | leitura | todos | — | SUPORTADO | lido |
| Volta | `Lap`, `LapDistPct` | leitura | todos | — | SUPORTADO | sim |
| Tempos de volta | `LapCurrentLapTime`, `LapLastLapTime`, `LapBestLapTime` | leitura | todos | 0 enquanto não há volta | SUPORTADO | sim |
| Tempo/voltas restantes | `SessionTime`, `SessionTimeRemain`, `SessionLapsRemain`, `SessionLapsRemainEx` | leitura | depende da sessão | `SessionLapsRemainEx` devolve 32767 quando não há limite de voltas | SUPORTADO | sim |
| Bandeiras | `SessionFlags` | leitura | todos | — | SUPORTADO | sim |
| Posição | `PlayerCarPosition`, `PlayerCarClassPosition` | leitura | sessões com classificação | 0 fora de classificação | SUPORTADO | sim |
| Estado do carro | `IsOnTrack`, `OnPitRoad`, `IsInGarage` | leitura | todos | é o que autoriza comandos de box (piloto no carro) | SUPORTADO | sim |
| Serviços de pit marcados | `PitSvFlags`, `PitSvFuel` | leitura | todos | é a **única** confirmação de comando de box | SUPORTADO | sim (confirmação) |
| Reparo / fast repair | `FastRepairAvailable`, `PitRepairLeft`, `PitOptRepairLeft` | leitura | todos | — | SUPORTADO | `FastRepairAvailable` lido; tempos na v0.3 |
| Composto atual | `PlayerTireCompound` | leitura | todos | não confirma o composto selecionado para o próximo pit | SUPORTADO | lido |
| Avisos de motor/reparo | `EngineWarnings` (bits 0x80 reparo obrigatório, 0x100 reparo opcional) | leitura | todos | — | SUPORTADO | lido (alertas na v0.3) |
| Temperaturas / clima | `TrackTemp`, `AirTemp`, `TrackWetness`, `Precipitation`, `WeatherDeclaredWet` | leitura | todos | — | SUPORTADO | temperaturas lidas; clima na v0.3 |
| Desgaste de pneu | `LFwearM`, `RFwearM`, `LRwearM`, `RRwearM` | leitura | atualizado no pit | não é pressão | SUPORTADO | não (v0.3) |
| Carro ao lado | `CarLeftRight` | leitura | todos | — | SUPORTADO | não (v0.3) |
| Sessão / pista / carro | `SessionInfo` YAML (`WeekendInfo.TrackDisplayName`, `TrackLength`; `SessionInfo.Sessions[]`; `DriverInfo.DriverCarIdx`, `Drivers[].CarScreenName`, `DriverCarFuelMaxLtr`) | leitura | todos | campos opcionais | SUPORTADO | sim |
| Setores oficiais | `SessionInfo.SplitTimeInfo.Sectors[].SectorStartPct` | leitura | pistas com setores | — | SUPORTADO | não (v0.4, análise de volta) |
| Deltas de volta | `LapDeltaToBestLap`, `LapDeltaToOptimalLap`, `LapDeltaToSessionBestLap` | leitura | todos | — | NÃO_VERIFICADO (não lido ainda) | não (v0.4) |
| Descoberta de variáveis | `varHeader` (tipo, offset, count, nome) por nome | leitura | todos | nunca usar offset fixo | SUPORTADO | sim |
| Arquivos `.ibt` | disco (diskSubHeader + registros) | leitura | após gravar sessão | — | NÃO_VERIFICADO | não (v0.4) |

## Escrita (broadcast oficial)

Mecanismo: `RegisterWindowMessage("IRSDK_BROADCASTMSG")` + `SendNotifyMessage(HWND_BROADCAST, msgId, wParam, lParam)` com `wParam = tipo | (var1 << 16)` e `lParam = var2 | (var3 << 16)` (conferido no fonte do `pyirsdk`).

| Funcionalidade | Comando | Acesso | Disponibilidade | Restrições | Confirmação | Status SDK | Implementado |
|---|---|---|---|---|---|---|---|
| Limpar tudo | `pit_command` (9), modo 0 | escrita | **só com o piloto no carro** | fire-and-forget; ignorado fora do carro/replay | `PitSvFlags` == 0 | PARCIALMENTE_SUPORTADO | sim |
| Para-brisa (tear-off) | modo 1 / desmarcar modo 9 | escrita | idem | idem | bit 0x20 | PARCIALMENTE_SUPORTADO | sim |
| Adicionar combustível | modo 2, param = litros (0 = manter) | escrita | idem | idem | bit 0x10 + `PitSvFuel` ≈ valor | PARCIALMENTE_SUPORTADO | sim (exato, até o fim, tanque cheio) |
| Trocar pneus | modos 3–6 (LF, RF, LR, RR), param = kPa (0 = manter) | escrita | idem | enviar `clear_tires` (7) antes, um comando por canto | bits 0x01–0x08 | PARCIALMENTE_SUPORTADO | sim |
| Limpar seleção de pneus | modo 7 | escrita | idem | idem | bits de pneu zerados | PARCIALMENTE_SUPORTADO | sim |
| Reparo rápido | modo 8 / desmarcar modo 10 | escrita | idem | idem | bit 0x40 | PARCIALMENTE_SUPORTADO | sim |
| Desmarcar combustível | modo 11 | escrita | idem | idem | bit 0x10 zerado | PARCIALMENTE_SUPORTADO | sim |
| Composto de pneu | modo 12 (`tc`), param = 0 seco / 1 chuva | escrita | idem | idem | **sem variável de confirmação** — estado "não verificável" | PARCIALMENTE_SUPORTADO | sim |
| Atalho de chat | `chat_command` (8), modo 0 (macro), var2 = índice **zero-based** 0..14 → `AutoChatStr1..15` | escrita | idem | sem confirmação pela telemetria | — | PARCIALMENTE_SUPORTADO | sim |
| Elevação (UIPI) | — | — | — | iRacing como administrador + app sem elevação = broadcast descartado pelo Windows | — | — | detectado e avisado (`ElevationGuard`) |
| Chat: abrir/janela/reply/cancelar | `chat_command` modos 1–3 | escrita | — | não necessário | — | NÃO_VERIFICADO | não |

## Não suportado pela SDK (não prometer)

| Funcionalidade | Motivo | Status |
|---|---|---|
| Farol (ligar/desligar) | sem comando documentado no broadcast | NÃO_SUPORTADO |
| Limpador de para-brisa contínuo | só existe tear-off (`pit_command` modo 1) | NÃO_SUPORTADO |
| Limitador de velocidade / ajustes eletrônicos / embreagem / câmbio | sem comando documentado no broadcast; controle direto é proibido | NÃO_SUPORTADO |
| Esterçamento, freio, acelerador, embreagem automáticos | Sporting Code 8.1.1.2 | BLOQUEADO_POR_CONFORMIDADE |
| Escrever memória, injetar DLL, alterar arquivos do simulador, manipular rede | ToU/EULA e regra 1 do projeto | BLOQUEADO_POR_CONFORMIDADE |

## Conformidade na prática (o que o app usa do SDK)

O Curva Um Voice usa exatamente as mesmas duas portas que os apps de telemetria/engenheiro usados no dia a dia das corridas oficiais (Crew Chief, Digital Race Engineer, SimHub, Kapps, Racelab, iOverlay, Garage 61 — nenhum deles é "pré-aprovado" pela iRacing):

1. **Leitura da telemetria pública local** — `Local\IRSDKMemMapFileName`, somente leitura, pelo `irsdk_header`/`irsdk_varHeader` documentados. Nenhuma escrita na memória do simulador.
2. **Broadcast oficial** (`SendNotifyMessage` para `IRSDK_BROADCASTMSG`, registrado pelo próprio simulador):
   - `pit_command` (modos 1–13 do enum oficial) para marcar/desmarcar combustível, pneus, composto, reparo rápido, para-brisa e limpeza;
   - `chat_command` / macro `ChatMacroCommand` para disparar os atalhos `AutoChatStr1..15` que o piloto já tem no `app.ini` (o próprio iRacing mostra esses atalhos na lista de mensagens).

Fora do SDK, o app apenas **lê** (nunca grava) o `Documents\iRacing\app.ini` para descobrir os macro de chat configurados, e grava os seus próprios dados em `%LOCALAPPDATA%\CurvaUmVoice`. O hook de teclado do push-to-talk é passivo (só observa a tecla/botão escolhido; não envia nada para o jogo). Nenhuma DLL é carregada no processo do simulador, nenhum arquivo do jogo é alterado e nenhum controle de pilotagem (direção, freio, acelerador, embreagem, câmbio) é acionado — que é o que o Sporting Code 8.1.1.2 e o ToU proíbem.

O que a regra do projeto (`docs/002.md`/`003.md`) chama de "exclusivamente interfaces documentadas e permitidas pelo iRacing" é, portanto, exatamente esse conjunto: leitura da memória compartilhada da SDK + broadcast oficial de pit/chat. O app não depende de nada além disso.
