# Matriz de capacidades da SDK — iRacing

Vocabulário: **SUPORTADO**, **PARCIALMENTE_SUPORTADO**, **NÃO_SUPORTADO**, **NÃO_VERIFICADO**, **BLOQUEADO_POR_CONFORMIDADE**.
"Implementado" indica que o app já usa; "Status" é sobre a SDK.

Fontes: `irsdk_defines.h` (constantes, enums, layouts) e lista comunitária de variáveis do irsdk.

> Validação: o leitor de memória foi validado contra uma memória compartilhada **sintética** com os dois layouts de cabeçalho conhecidos (`tests/SdkMemoryTests.cs`) e os helpers de parse (`SessionYaml`, `SessionLaps`, `TrackLength`). **Sessão real do iRacing: NÃO_VERIFICADO** (P-02 em `pendencias.md`).

## Leitura de telemetria

| Funcionalidade | Variável / comando | Acesso | Disponibilidade | Restrições | Confirmação | Status SDK | Implementado |
|---|---|---|---|---|---|---|---|
| Nível de combustível | `FuelLevel` (float, L), `FuelLevelPct` (float) | leitura | todos os carros | — | leitura direta | SUPORTADO | sim |
| Velocidade | `Speed` (float, m/s → ×3,6 km/h) | leitura | todos | — | leitura direta | SUPORTADO | sim |
| Motor | `RPM`, `Gear`, `Throttle`, `Brake` | leitura | todos | — | leitura direta | SUPORTADO | lido; RPM/marcha não exibidos |
| Volta | `Lap` (int), `LapDistPct` (float) | leitura | todos | — | leitura direta | SUPORTADO | sim |
| Tempos de volta | `LapCurrentLapTime`, `LapLastLapTime`, `LapBestLapTime` (float, s) | leitura | todos | 0 enquanto não há volta | leitura direta | SUPORTADO | sim |
| Tempo restante | `SessionTime`, `SessionTimeRemain`, `SessionLapsRemain` (int) | leitura | depende do tipo de sessão | semântica de `SessionLapsRemain` (conta a volta atual?) a confirmar — P-08 | leitura direta | PARCIALMENTE_SUPORTADO (varia por sessão) | sim |
| Bandeiras | `SessionFlags` (bitfield) | leitura | todos | — | leitura direta | SUPORTADO | sim |
| Posição | `PlayerCarPosition`, `PlayerCarClassPosition` (int) | leitura | sessões com classificação | 0 fora de classificação | leitura direta | SUPORTADO | sim |
| Estado do carro | `IsOnTrack`, `OnPitRoad`, `IsInGarage` (bool) | leitura | todos | — | leitura direta | SUPORTADO | lido (usado no cálculo) |
| Serviços de pit selecionados | `PitSvFlags` (int), `PitSvFuel` (float) | leitura | todos | — | é a confirmação de comandos de pit | SUPORTADO | lido; usado na v0.2 |
| Temperaturas | `TrackTemp`, `AirTemp` (float, °C) | leitura | todos | — | leitura direta | SUPORTADO | lido; não exibido |
| Sessão / pista / carro | `SessionInfo` YAML: `WeekendInfo.TrackDisplayName`, `TrackLength`; `SessionInfo.Sessions[].SessionType/SessionLaps/SessionTime`; `DriverInfo.DriverCarIdx`, `Drivers[].CarScreenName` | leitura | todos | YAML muda por carro/sessão; campos opcionais | `sessionInfoUpdate` | SUPORTADO | sim |
| Descoberta de variáveis | `varHeader` (tipo, offset, count, nome) por nome | leitura | todos | nunca usar offset fixo | — | SUPORTADO | sim |
| Deltas de volta | `LapDeltaToBestLap`, `LapDeltaToOptimalLap`, `LapDeltaToSessionBestLap` | leitura | todos | — | leitura direta | NÃO_VERIFICADO (não lido ainda) | não (v0.4) |
| Arquivos `.ibt` | formato em disco (diskSubHeader + registros) | leitura | após gravar sessão | depende de arquivo gerado pelo sim | — | NÃO_VERIFICADO | não (v0.4) |

## Escrita (broadcast)

| Funcionalidade | Comando | Acesso | Disponibilidade | Restrições | Confirmação | Status SDK | Implementado |
|---|---|---|---|---|---|---|---|
| Limpar todos os checkboxes de pit | `irsdk_BroadcastPitCommand` = `(9)`, modo 0 `Clear` | escrita | **só com o piloto dentro do carro** | sem retorno (fire-and-forget); ignorado fora do carro/replay | reler `PitSvFlags` | PARCIALMENTE_SUPORTADO | não (v0.2) |
| Limpar para-brisa (tear-off) | PitCommand modo 1 `WS` | escrita | idem | idem | `PitSvFlags` bit 0x20 | PARCIALMENTE_SUPORTADO | não |
| Adicionar combustível | PitCommand modo 2 `Fuel`, param = litros (0 = manter) | escrita | idem | idem | `PitSvFuel` + `PitSvFlags` 0x10 | PARCIALMENTE_SUPORTADO | não (v0.2) |
| Trocar pneus (LF/RF/LR/RR) | PitCommand modos 3–6, param = pressão em kPa (0 = manter) | escrita | idem | idem | `PitSvFlags` bits 0x01–0x08 | PARCIALMENTE_SUPORTADO | não (v0.2) |
| Limpar seleção de pneus | PitCommand modo 7 `ClearTires` | escrita | idem | idem | `PitSvFlags` | PARCIALMENTE_SUPORTADO | não |
| Reparo rápido | PitCommand modo 8 `FastRepair` | escrita | idem | idem | `PitSvFlags` 0x40 | PARCIALMENTE_SUPORTADO | não |
| Limpar WS / reparo / combustível | PitCommand modos 9, 10, 11 | escrita | idem | idem | reler `PitSvFlags` | PARCIALMENTE_SUPORTADO | não |
| Codificação da mensagem | `RegisterWindowMessage("IRSDK_BROADCASTMSG")`; wParam/lParam | — | — | encoding exato (ordem dos campos) **a confirmar na fonte do irsdk.h/pyirsdk** antes de codificar — P-03 | — | NÃO_VERIFICADO | não |
| Chat / macros | `irsdk_BroadcastChatComand` (8) | escrita | — | não necessário no MVP | — | NÃO_VERIFICADO | não |

## Não suportado pela SDK (não prometer)

| Funcionalidade | Motivo | Status |
|---|---|---|
| Farol (ligar/desligar) | sem comando documentado no broadcast | NÃO_SUPORTADO |
| Limpador de para-brisa contínuo | só existe tear-off (PitCommand.WS) | NÃO_SUPORTADO |
| Limitador de velocidade / ajustes eletrônicos / controle de embreagem / câmbio | sem comando documentado no broadcast; controle direto é proibido | NÃO_SUPORTADO |
| Esterçamento, freio, acelerador, embreagem automáticos | Sporting Code 8.1.1.2 | BLOQUEADO_POR_CONFORMIDADE |
| Escrever memória, injetar DLL, alterar arquivos do simulador, manipular rede | ToU/EULA e regra 1 do projeto | BLOQUEADO_POR_CONFORMIDADE |
