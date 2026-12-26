# Plano v2 — fechar lacunas com o CoachRubio (e além), dentro das regras

Comparação feita em 25/12/2026 com o site do CoachRubio e o Sporting Code (V.2026.12.08).
Resumo: nada do CoachRubio é proibido; a única coisa fora do SDK oficial é **trocar as janelas
do simulador por voz** (teclas sintéticas — não vamos implementar). Este plano cobre só o que
sai das interfaces documentadas (leitura do memory map + broadcast oficial), segue 100% local
(sem conta/CPF/nuvem nossa) e mantém a regra da IA: **número só sai do nosso cálculo**.

## Guardrails (valem para toda fase)

- Apenas leitura do SDK oficial + broadcast oficial. **Nada de SendInput/teclas, DLL, memória escrita.**
- Nada de nuvem/conta: IA é local (llama-server) ou provedor com a chave do usuário.
- IA só redige/traduz; números sempre do código determinístico; fallback determinístico.
- Cada versão: testes (unit + integração com fonte simulada), demo quando faz sentido, README +
  `docs/pendencias.md` + instalador; UI conferida por screenshot.
- Não falar em cima de curva/freada; avisos de segurança têm prioridade.

## v1.9 — Pacote de corrida (spotter + relativos + incidentes + reparo) — **ENTREGUE**

**SDK a acrescentar no `TelemetrySnapshot`** (via `IRacingSdkSource`, com demo correspondente):
`CarIdxLapDistPct[]`, `CarIdxLap[]`, `CarIdxPosition[]`, `CarIdxClassPosition[]`,
`CarIdxLastLapTime[]`, `CarIdxTrackSurface[]`, `CarIdxOnPitRoad[]`, `CarIdxF2Time[]` (ou
`CarIdxEstTime`), `PlayerCarIdx`, `PlayerCarMyIncidentCount`, limite de incidentes da sessão
(campo do YAML — conferir nome exato), `PitRepairLeft`, `PitOptRepairLeft`, `PlayerCarTowTime`,
`OnTrack`/`IsOnTrack` dos outros; nomes dos pilotos/números/classes do YAML (`DriverInfo.Drivers`,
`ResultsPositions`).

**Core**
- `Race/Spotter.cs`: estado dos carros vizinhos — ao lado (esquerda/direita/dos dois lados),
  à frente lento/parado/acidente (por `CarIdxTrackSurface` ≠ na pista e distância curta à frente),
  com histerese e cooldown (não repetir o mesmo aviso); só com o carro na pista.
- `Race/RelativeService.cs`: carro da frente/atrás (número/nome/classe), distância em metros
  (Δpct × comprimento), gap em segundos (F2Time ou Δdist/vel), líder e líder da classe.
- Alertas (`RaceAlertManager`): incidentes (metade do limite → aviso; a 1 ou 2 do limite → crítico),
  reparo após batida ("reparo obrigatório 25 s / opcional 10 s; tow 15 s"), bandeira + carro lento à frente.
  Severidade: Safety/Critical, com prioridade sobre papo.
- Perguntas novas (determinísticas, entram em Comandos válidos): "tem carro do meu lado?",
  "onde está o carro da frente?", "qual a distância para o de trás?", "quanto para o líder?",
  "quem é o líder?", "quantos incidentes eu tenho?", "quanto tempo de reparo?", "qual a minha posição?".
- Demo: 5 carros sintéticos (um anda lento/para às vezes, um no pit), com voltas e posições
  coerentes, para exercitar spotter/relativos sem o jogo.
- UI: cartão de posição ganha frente/trás e "INCIDENTES x/limite".
- Testes: spotter (lado, frente lento, histerese/cooldown, pit), relativos (distância/gap/ordem),
  incidentes/reparo, parser das perguntas, demo com carros.

## v2.0 — Voz: silêncio, "só nas retas" e prioridades — **ENTREGUE**

- Comandos novos (grupo *Voz* nos Comandos válidos): "silêncio" / "para de falar" / "cala a boca"
  (mudo; só avisos de segurança e críticos continuam), "volta a falar" / "pode falar",
  "fala só nas retas" (só responde/avisa quando o carro está em linha reta) e "fala normal".
- `SpeechMode` { Normal, Mute, StraightsOnly } no host/VM; `SpeechScheduler` respeita o modo e faz
  críticos/safety furarem fila mesmo no mudo; anúncio curto ao mudar ("Silêncio ativado, só avisos de segurança.").
- Reta = `SteeringRad` baixo + `Throttle` alto por N segundos (configurável; padrão 1,0 s) e fora do pit;
  quem espera volta para a fila (sem descartar).
- UI: indicador no cartão de voz (SILENCIADO / SÓ EM RETAS).
- Configuração: "avisos críticos mesmo em silêncio" (padrão Ligado).
- Testes: parser, scheduler por modo, detecção de reta (com histerese), mute não engole crítico.

## v2.1 — Relatórios: traçado da sua volta sobre a ideal — **ENTREGUE**

- `Analysis/LapTraceComparer.cs`: alinhar duas voltas por distância (ex.: 200 baldes), delta de
  tempo acumulado/parcial, estado do pedal por ponto (verde = acelerando, vermelho = freando,
  âmbar = parcial/coast), velocidade mínima por curva de cada uma.
- Relatórios: novo controle `TraceComparisonChart` — mapa da pista com as duas linhas (A vs B),
  coloração por estado de pedal, legenda, setas ←/→ para trocar a volta B (ideal = melhor teórica
  por setores ou melhor volta; escolha do usuário), gráfico de delta acumulado.
- Texto "onde melhorar" passa a citar voltas comparadas ("na curva 4 você perde 0,18 s para a sua melhor").
- Testes de baldeização, cores, delta e escolha de volta; UI por screenshot.

## v2.2 — Coach por curva por voz + erros repetidos + metas + "meu jeito" — **ENTREGUE**

- `Coaching/CornerCoach.cs`: por curva, comparação com a melhor volta do piloto — ponto de freada (m),
  velocidade mínima, velocidade de saída, delta de tempo; frase determinística e curta: "Na curva 4
  você freia 12 m antes da sua melhor volta e perde 0,18 s: tente frear 5 m mais tarde."
- Pergunta: "o que eu faço na curva 4?", "como estou na curva 12?", "onde estou freando antes?" →
  resposta com **uma** dica priorizada (maior ganho), não um relatório inteiro.
- `Coaching/PracticeCoach.cs`: erro repetido = mesma curva e mesmo tipo de erro em ≥ 2 voltas
  seguidas dentro de uma janela → aviso uma vez ("Você vem errando a freada da curva 5; está
  perdendo 0,2 s"). Só em treino/teste (em corrida só sob pergunta).
- `Coaching/GoalTracker.cs`: meta = volta teórica por setores (ou melhor + delta pequeno) e progresso
  ("faltam 0,25 s para a sua meta na curva 1"); "metas" nunca prometem acima do seu próprio melhor.
- "Essa curva é meu jeito": "para de corrigir a curva X" / "essa curva é do meu jeito" → preferência
  persistida em tabela nova (`coach_preferences` no SQLite) e o coach silencia a curva até o piloto
  pedir para voltar.
- Testes: frases por cenário, priorização, erro repetido com janela, persistência da preferência.

## v2.3 — IA conversacional sobre os nossos números (opcional) — **ENTREGUE**

- Hoje a IA só traduz comando → intenção. Passar a aceitar pergunta livre usando um **resumo
  determinístico** do estado (combustível, plano, posição, relativos, incidentes, curvas, melhor
  volta, setores) com instrução rígida: "use só os números do resumo".
- Validação pós-resposta: se a resposta contiver número ausente no resumo, descarta e cai no
  determinístico ("não tenho esse dado").
- Continua local ou provedor com a chave do usuário (aviso de privacidade já existe).

## v2.4 — Overlay (legenda sobre o jogo) — opcional, permitido — **ENTREGUE**

- Janela WPF transparente, topmost, sem foco (opcional click-through): linha do plano + última
  resposta/alertas; posição e conteúdo configuráveis; comandos "mostra a legenda"/"esconde a legenda".
- Não usa teclas no jogo; não toca em arquivos do simulador.
- Checagem só de estado/VM + screenshot com uma janela qualquer atrás.

## Fora deste ciclo

- **Trocar janelas do simulador por voz** (teclas sintéticas): fora do SDK; não fazemos.
- **Setup advisor**: permitido (é conselho), mas o SDK **não expõe os valores do setup** (só nome/
  "modificado"); um relatório de ajustes seria genérico por sintoma. Fica para um projeto à parte,
  em série de setup aberto, com o piloto informando o sintoma.
- Nuvem/CPF/saldo/voz neural online: contraria a regra de offline e privacidade.

## Ordem e entregáveis

| Versão | Conteúdo | Tamanho | Entregável |
|---|---|---|---|
| v1.9 | Spotter, relativos, incidentes, reparo, demo com carros | Médio | código + testes + demo + 8 perguntas novas + UI |
| v2.0 | Silêncio / só nas retas | Pequeno | comandos + modo + indicador |
| v2.1 | Traçado volta × ideal | Pequeno/médio | controle novo nos Relatórios |
| v2.2 | Coach por curva, erros repetidos, metas, "meu jeito" | Médio/grande | perguntas + avisos de treino + preferências |
| v2.3 | IA sobre os números (validação) | Médio | contrato do LLM + testes |
| v2.4 | Overlay | Médio | janela nova + comandos |

Cada versão fecha com: `dotnet test` 100%, empacotar (`Empacotar.ps1`), instalar e conferir na demo,
README + pendencias atualizados, commit próprio.
