# Curva Um Voice

Repositório: https://github.com/k1ka0/curva-um-voice · Download: [CurvaUmVoice-Setup.exe](https://github.com/k1ka0/curva-um-voice/releases/latest/download/CurvaUmVoice-Setup.exe) · **Me siga no Kick:** https://kick.com/k1ka0

Engenheiro de corrida local para Windows, por voz, em português: lê a telemetria do iRacing pela SDK oficial (memória compartilhada, somente leitura), calcula estratégia de combustível, fala por rádio, executa comandos de box/chat pelo broadcast oficial (confirmando pela telemetria), alerta, guarda histórico de voltas e analisa pilotagem. **Compatível com o iRacing®** (marca de terceiros, usada apenas para indicar compatibilidade).

Estado atual: **v2.8** (MVP-0 + v0.2 voz/comandos + v0.3 alertas/estratégia + v0.4 histórico/análise + v0.5 IA local + v1.0 produto/instalador + v1.1 Configuração + v1.2 Comandos válidos + v1.3 Relatórios por curva + v1.4 comandos do SDK para telemetria/texturas + v1.5 plano de corrida por stints + v1.6 aplicar o plano no box + v1.7 ícone + v1.8 chuva proativa, plano × economia, demo com clima/paradas + v1.9 pacote de corrida: spotter, relativos, incidentes, reparo + v2.0 voz: silêncio / só nas retas + v2.1 traçado da volta comparada sobre a base e delta acumulado + v2.2 coach por curva, metas, erros repetidos e "essa curva é meu jeito" + v2.3 IA conversacional sobre os nossos números + v2.4 legenda flutuante sobre o jogo + v2.5 voz neural local pt-BR (Piper via sherpa-onnx) + v2.6 instalador baixa as dependências: .NET 10 Desktop Runtime automático com conferência de SHA-512 e download opcional do Whisper/Piper; CurvaUmVoice-Setup.exe de nome fixo com SHA-256 + v2.7 posição da legenda configurável (8 presets + Personalizada arrastada + escolha do monitor) e link "Me siga no Kick" + v2.8 campos da legenda configuráveis: o piloto escolhe (por voz ou na Configuração) o que aparece no overlay — plano, resposta/alerta, combustível ao vivo, tempos, volta/posição, relativos, incidentes — com "legenda completa"/"legenda compacta") — ver `docs/pendencias.md`.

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
O `Instalar.ps1` funciona nos dois modos: dentro do pacote usa a pasta `app\` (sem precisar de SDK) ou, no repositório, publica antes em `dist\CurvaUmVoice`. **Dependências**: `instalador\Dependencias.ps1` — se faltar o **.NET 10 Desktop Runtime**, baixa o instalador oficial da Microsoft pelo manifesto `release-metadata/10.0/releases.json` do dotnet, **confere o SHA-512** e instala (`/install /passive`, UAC uma vez); depois pergunta (padrão Sim) se quer baixar o **modelo do Whisper (190 MB)** e a **voz neural Piper Faber (64 MB)**; `-SemDependencias` instala só o app, `-ComExtras` baixa os opcionais sem perguntar (entrada redirecionada = pula as perguntas). O empacotador também gera `dist\CurvaUmVoice-Setup.exe` (nome fixo para o link `releases/latest/download/CurvaUmVoice-Setup.exe`) e imprime o SHA-256. O `LEIA-ME.txt` do pacote traz instalação, uso no iRacing, onde ficam os dados, como apontar a IA e um roteiro de teste.

> **O modelo do Whisper (190 MB, `ggml-small-q5_1.bin`) não vai no pacote.** Sem ele o app cai no reconhecimento do Windows (funciona, mas não deixa escolher o microfone). Para usar o Whisper em outra máquina, copie o arquivo para `%LOCALAPPDATA%\CurvaUmVoice\models\` — nesta máquina ele já está lá.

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

No modo demo o simulador interno também aceita os comandos de box, então o ciclo enviar → confirmar funciona sem o jogo. A corrida da demo é longa (40 voltas de 93 s, 30 L iniciais, tanque de 46 L) com **5 outros carros** (um passa pela esquerda na volta 1, um começa ao lado direito, um lento à frente sai da pista nas voltas 2–3), **chuva entre as voltas 15 e 28** (pista 4 → 6, volta de ~1:48; secagem nas voltas 25–28) e **paradas simuladas**: quando há pedido de box e o combustível está no fim, o "piloto" entra no pit (26 s, carro a 60 km/h), abastece o pedido (sem pedido, enche o tanque), troca os pneus pedidos e zera o serviço — então o plano re-marca a parada seguinte; se o combustível acabar antes, ele para sozinho.

### Nome, dados e migração

- Produto: **Curva Um Voice** (executável `CurvaUmVoice.exe`, versão 1.0.0).
- Dados em `%LOCALAPPDATA%\CurvaUmVoice` (`configuracoes.json`, `history.db`, `memoria_combustivel.json`, `models\\`, `relatorios\\`, `logs\\`).
- Na primeira execução o app **copia** o que existia em `%LOCALAPPDATA%\iRacingAssistAI` (config, memória, histórico, modelo Whisper, relatórios) sem apagar o original.

### Relatórios pós-corrida por curva (v1.3)

Cada volta completa grava, além do perfil de 101 pontos e dos setores: um **traço denso** (cada quadro em pista, reduzido a ~500 pontos: tempo, distância, velocidade, freio, acelerador, volante, marcha, G lateral/longitudinal, Lat/Lon) e as **curvas detectadas** — tudo no `history.db` (tabelas `corner_stats` e `lap_traces`). O botão **Relatórios** (rodapé) abre a janela:

- **Lista de sessões** (mais recentes primeiro): evento, pista, carro, data/hora, voltas e melhor volta — as corridas ficam guardadas para você voltar depois de várias sessões.
- **Detalhe da sessão**: melhor volta, volta ideal (melhores setores), consumo médio; **volta base** (melhor) e **comparar com** (‹ ›) qualquer outra volta válida da sessão.
- **Traçado da pista** desenhado com a posição (Lat/Lon) da volta base, colorido pela velocidade (azul lento → vermelho rápido), com marca de largada e o número de cada curva.
- **Gráfico velocidade × distância**: volta base (cinza) × comparada (vermelho), com as barras de freio embaixo.
- **Tabela por curva** (detecção por freada: freio > 10% e velocidade mínima; saída = acelerador ≥ 97% com volante quase reto, até 12 s após o ápice): ponto da freada (m), tempo de freada, pico, entrada (fim da freada), ápice (mínima), saída, tempo do trecho, melhor trecho da sessão, Δ e observação ("freou 23 m mais cedo, ápice 9 km/h mais rápido…").
- **Onde melhorar**: curvas ordenadas por tempo perdido na volta comparada vs a base, com o motivo dominante (freada, ápice, saída, ponto de acelerador).
- **Salvar relatório (.md)** em `relatorios\relatorio-<pista>-AAAAMMDD-HHmmss.md` (cabeçalho com evento/carro/pista/data, melhores tempos por trecho, tabela da comparação e ranking).

Métricas inspiradas nas usadas por ferramentas de análise de telemetria (brake point, entry/apex/exit speed, throttle pickup, Δ por curva). Só leitura: nada disso altera o jogo. O `.ibt` importado usa o mesmo gravador — a análise por curva vale também para arquivos antigos. Limites: curva sem freada (flat-out) não é detectada; em alguns carros/traços duas curvas próximas podem sair como uma só; a comparação é entre voltas da mesma sessão.

### Plano de corrida por stints (v1.5)

Para corridas longas (1 h, 2 h, várias paradas): `RacePlanCalculator` usa o mesmo `FuelPlan` das respostas (consumo efetivo, voltas restantes — por voltas **ou por tempo** —, capacidade do tanque, margem) e simula a corrida volta a volta: enche o tanque nas paradas intermediárias e coloca **só o necessário** na última; a parada acontece quando o combustível deixaria de cobrir uma volta com a margem. Saída: nº de paradas, cada trecho (stint) em voltas e tempo, **janela em voltas** da próxima parada (uma antes/depois), quanto colocar, e o custo de parada configurável (padrão 30 s, usado no texto).

- **Na tela**: linha no cartão ESTRATÉGIA — "Plano: 2 paradas · próxima volta 40–42 · +44 L · tanque dá ~18 voltas".
- **Por voz**: "como está o plano?", "quantas paradas faltam?", "quando eu paro?", "quando devo parar?", "qual a estratégia?", "janela de parada", "quanto coloco no próximo pit?", "como eu termino a corrida?" → passo a passo falado ("Plano para as 42 voltas restantes (63 min): 2 paradas por combustível. A primeira entre as voltas 40 e 42: coloque 44 litros. A segunda entre as voltas 58 e 60: coloque 28 litros (só o necessário para terminar). Tanque cheio dá cerca de 18 voltas; margem de 0,5 volta. Cada parada custa uns 30 segundos.").
- **Oferta proativa**: com a corrida em andamento (≥ 2ª volta, na pista, fora do pit, plano disponível), **uma vez por sessão** o app pergunta — "Tenho um planejamento para esta corrida. Quer que eu fale?" — e abre uma janela curta de escuta; "sim/quero/pode…" → fala o plano; "não/agora não/depois" → "Tudo bem. É só perguntar: como está o plano, quando quiser."; se você falar outra coisa, a pergunta vai para o fluxo normal. Em **Configuração → Estratégia e dados**: "OFERECER PLANO NA CORRIDA" (Ligado/Desligado) e "TEMPO DE PARADA (S)" (0–120, passo 5).
- **Limites** (P-41): o plano é por combustível/tempo; não compara "parar para 3 litros" com "economizar 1 litro até o fim" (pode sugerir uma parada curta perto do fim); desgaste de pneu não entra; a janela é ±1 volta; o custo de parada é configurável, ainda não medido das suas paradas.

### Aplicar o plano no box (v1.6)

Com **Configuração → Estratégia e dados → APLICAR PLANO NO BOX = Ligado** (padrão desligado), aceitar o plano (responder "sim" à oferta, ou dizer "aplica o plano no box") deixa o box **já marcado**: `PlanAutoApplier` envia o combustível da próxima parada pelo broadcast oficial de pit (mesmo caminho validado/confirmado pela telemetria) e responde "Próxima parada já marcada: 44 litros." — depois de cada abastecimento (PitSv zerado e tanque cheio) ele recalcula e **re-marca a parada seguinte**: "Atualizei a próxima parada: 29 litros." Com **PNEUS NO PLANO AUTOMÁTICO = Ligado** marca também a troca dos 4 pneus em cada parada.

Regras: só age com o carro na pista e fora da rua de box; só envia quando o box diverge do plano (tolerância de 1,5 L ou 5% para não ficar re-marcando por 1 litro a cada volta); **comando manual do piloto pausa o automático** ("Pausei a aplicação automática do plano: você comandou o box na mão. Para reativar, diga: aplica o plano no box.") e ele só volta a marcar quando o piloto aceitar/pedir de novo; se o plano deixar de ter paradas, nada é marcado. A oferta do plano fica valendo por **2 minutos** após ser falada (a janela curta de escuta de 7 s é só o atalho para responder na hora; se o piloto responder "sim" pelo PTT depois, também vale). Se a aplicação automática estiver desligada, nada é marcado e a fala diz onde ligar.

### Chuva proativa e plano × economia (v1.8)

- **Alertas de chuva com impacto** (`RaceAlertManager.EvaluateWeather` agora recebe o estado): ao entrar na pista molhada (`TrackWetness` cruza para ≥ 3) a fala diz o que mudou e o que fazer — *"A pista está molhada. Sua volta caiu de 1:33 para 1:48 (15 s mais lenta). Com o tanque atual você faz cerca de 15 voltas. Sua parada prevista é entre as voltas 20 e 22 — marque pneu de chuva."* (guarda a referência de volta seca × molhada; sem plano disponível, diz `Se puder, coloque pneu de chuva no próximo pit.`). Quando seca (`TrackWetness` volta abaixo de 3): *"A pista está secando. Sua volta voltou para 1:34. Faltam N voltas; sua próxima parada é entre as voltas X e Y — pode voltar para pneu seco."* Os alertas de "Está chovendo." / "A chuva parou." continuam. Na rua de box (OnPitRoad) não há alerta de autonomia (evita "combustível para mais uma volta" durante a parada).
- **Plano × economia** (`RacePlan.SaveAlternative`): quando a última parada é curta (déficit ≤ 1,5 volta de combustível e economia por volta ≤ 15% do consumo), o plano traz a alternativa — *"Alternativa: não parar e economizar 0,2 litros por volta (8%) na última volta."* (ou `Alternativa: pular a última parada e economizar … nas N voltas finais.`) e a linha curta ganha `· ou economize 0,2 L/volta`.
- **Demo com clima e paradas**: ver acima (corrida de 40 voltas, chuva nas voltas 15–28, paradas simuladas de 26 s com abastecimento/troca de pneus e re-marcação do box).

### Pacote de corrida (v1.9): spotter, relativos, incidentes e reparo

Dados novos da telemetria oficial (`TelemetrySnapshot` + `IRacingSdkSource`): arrays `CarIdxLapDistPct`, `CarIdxLastLapTime`, `CarIdxPosition`, `CarIdxClassPosition`, `CarIdxTrackSurface`, `CarIdxOnPitRoad`, `CarIdxF2Time`, `CarLeftRight`, nomes/números/classes do YAML (`SessionInfo.DriverInfo.Drivers`), `PlayerCarMyIncidentCount`, `IncidentLimit` (YAML `WeekendInfo.WeekendOptions.IncidentLimit`, número ou "unlimited"), `PitRepairLeft`, `PitOptRepairLeft`, `PlayerCarTowTime`.

- **Relativos** (`Core/Race/RaceField.cs`): carro da frente/atrás (mesma classe quando o carro tem classe), distância em metros (Δ de `LapDistPct` × comprimento da pista), gap em segundos (`CarIdxF2Time`; sem ele, estimado por distância ÷ velocidade), líder, líder da classe e gap para o líder.
- **Spotter** (`Core/Race/Spotter.cs`, ligado por padrão; **Configuração → Estratégia e dados → SPOTTER POR VOZ**): carro à esquerda/direita/dos dois lados/dois carros (`CarLeftRight`, severidade *Critical*, cooldown 2,5 s) e "Tudo limpo." ao liberar; **perigo à frente** em até 350 m — carro fora da pista (`TrackSurface=0`), carro parado (< 10 km/h) ou carro lento (< 45 km/h, com o piloto mais rápido), com a velocidade do outro carro estimada pela variação de `LapDistPct` entre leituras e cooldown por carro de 12 s. Não fala com o carro no box nem na rua de box. No jogo, se o spotter nativo do iRacing também estiver ligado, os dois vão falar — desligue o nativo se preferir o nosso.
- **Incidentes e reparo** (`RaceAlertManager`): a 50% do limite → aviso; com 1–2 incidentes de folga → *Critical* ("mais um e você é punido"); ao atingir → aviso; `PitRepairLeft`/`PitOptRepairLeft` → "No box: reparo obrigatório de 24 segundos e reparo opcional de 9 segundos." (avisa de novo se o dano aumentar); `PlayerCarTowTime` → "Guincho a caminho: N segundos.".
- **Perguntas novas** (6; **50 comandos** no total): "tem carro do meu lado?", "quem está na minha frente?", "quem está atrás de mim?", "quanto estou do líder?", "quantos incidentes eu tenho?", "quanto tempo de reparo?" — respondidas de forma curta e direta ("João Silva, carro 12 está 120 metros à frente. Cerca de 0,6 segundos.").
- **Tela**: o cartão POSIÇÃO ganhou a linha "Frente: 0,8 s (115 m) · Atrás: 1,2 s (86 m) · Incidentes: 4/17".
- **Demo**: 5 carros sintéticos (João Silva #12 rápido que passa pela esquerda na volta 1 e dá uma volta no fim; Bruno Costa #3 à frente; Marcos Lima #7 ao lado direito no início; Ana Souza #21 lenta à frente que sai da pista nas voltas 2–3; Pedro Rocha #9 atrás), posições e gaps calculados, `CarLeftRight` simulado e incidentes 0/17.

### Voz: silêncio e "só nas retas" (v2.0)

O piloto decide **como** o engenheiro fala (comandos do grupo *Voz* nos Comandos válidos; 63 comandos):
- **"silêncio" / "para de falar" / "cala a boca" / "fica quieto" / "não fala mais" / "desliga a voz"** → o engenheiro para de falar por conta própria; **avisos críticos de segurança continuam** se "AVISOS CRÍTICOS NO SILÊNCIO" estiver ligado (padrão; Configuração → Estratégia e dados). Resposta: "Silêncio ativado. Só avisos críticos de segurança."
- **"fala só nas retas" / "só nas retas" / "fala somente nas retas"** → avisos importantes/informativos esperam o carro estar em **linha reta** (volante ≤ 0,06 rad + acelerador ≥ 0,85 + ≥ 100 km/h por 1 s; histerese: 0,11 rad / 0,60 / 100 km/h para continuar); **críticos falam na hora** (carro ao lado, carro parado à frente, combustível acabando…). Não vale na rua de box/garagem/fora da pista. Resposta: "Certo: falo só nas retas, e avisos críticos falam na hora."
- **"volta a falar" / "pode falar" / "fala normal" / "fala de novo" / "desmuta"** → volta ao normal ("Voz normal de volta.").
- **Tela**: etiqueta amarela no cartão VOZ — **SILENCIADO** ou **SÓ EM RETAS**.
- **Respostas diretas** (você perguntando): no modo normal falam na hora. No **silêncio** ou no **"só nas retas"**, o app avalia o trecho da pista (`CalmSpeechGate`): se estiver num trecho calmo (freio < 0,15, carga lateral < 9 e volante ≤ 0,20 rad — ou na reta/box/fora da pista), responde na hora; se estiver em freada/curva forte, o **texto aparece na tela na hora** e a fala é **adiada** para a próxima reta/trecho calmo (no máximo 8 s; resposta nova substitui a anterior). A resposta crítica de segurança nunca é segurada.
- **Detalhe de convivência**: com a oferta do plano em aberto (2 min), "silêncio"/"fala só nas retas"/"volta a falar" são tratados como comando de voz e não como resposta ao plano; "pode falar" ali continua valendo como "sim" para ouvir o plano.

### Traçado sobreposto e delta acumulado (v2.1)

Na janela **Relatórios**, o painel do traçado agora desenha **duas voltas sobrepostas**: a **volta base** em cinza fina e a **volta comparada** colorida pelo **estado do pedal** — **verde** onde acelera (acelerador ≥ 0,80), **vermelho** onde freia (freio > 0,10), **âmbar** onde está com acelerador parcial ou sem pedal (coast) —, com os números de curva e a bolinha de largada da base. As setas ‹ › "VOLTA BASE" e "COMPARAR COM" continuam escolhendo as voltas (a base é a mais rápida por padrão; a comparada é a última volta válida).

Nova faixa **DELTA ACUMULADO**: `LapTraceComparer` alinha as duas voltas por distância em 200 baldes (interpola tempo/velocidade e classifica o pedal de cada uma) e traça o **delta acumulado** (comparada − base) ao longo da volta — linha **vermelha** quando o delta sobe (perdendo), **verde** quando cai (ganhando), zero no meio, faixas de ±0,05 s, linhas de distância a cada 25% e marcador pontilhado no pior trecho; no canto, "Total +0,49 s · pior trecho +0,29 s em 99%". A seção **ONDE MELHORAR** ganhou no topo o resumo do comparador ("Volta comparada +0,49 s em relação à base; maior perda no trecho de 99% da volta (+0,29 s); maior ganho em 1% da volta (−0,26 s).") antes da lista por curva; o relatório salvo em `.md` ganhou a seção "Delta por distância".

### Voz neural local pt-BR — Piper via sherpa-onnx (v2.5)

A voz padrão do Windows (SAPI "Maria") é robótica; agora há uma **voz neural local** de verdade:
- **Motor**: [sherpa-onnx](https://github.com/k2-fsa/sherpa-onnx) (NuGet `org.k2fsa.sherpa.onnx`, **MIT**, pinado em **1.13.8** — a linha 2.x deixou de usar o `espeak-ng-data` dos modelos Piper/VITS e exigiria fonemizador externo), rodando em **CPU** (sem GPU, sem nuvem, offline depois do download).
- **Vozes pt-BR** (`PiperVoices`, todas masculinas — o Piper pt_BR não tem voz feminina): **Faber** (medium, a recomendada), **Cadu** (medium), **Jeff** (medium) e **Edresson** (low, mais leve). Cada pacote tem ~64 MB e é baixado **uma vez** direto do GitHub do sherpa-onnx.
- **Configuração → VOZ E MICROFONE → MOTOR DE VOZ**: alterna `Windows (SAPI)` ↔ `Piper — voz neural local`. A linha **VOZ NEURAL (PIPER)** escolhe a voz (‹ ›) e mostra o estado (`instalada em models\tts` ou `não baixada`); o botão **Baixar voz Piper (64 MB)** baixa com progresso ("Baixando Faber: 37%…"), extrai com o `tar.exe` do Windows e valida os arquivos (`.onnx`, `tokens.txt`, `espeak-ng-data`). Tudo fica em `%LOCALAPPDATA%\CurvaUmVoice\models\tts` (nada vem no instalador).
- **Config**: `TtsEngine` (`"sapi"` padrão / `"piper"`) e `PiperVoice` (`faber` padrão). Com `piper` escolhido e a voz não baixada, o app **cai automaticamente na voz do Windows** e avisa no log (`Voz Piper indisponível… usando a voz do Windows`); ao salvar depois de baixar, troca na hora (`Voz trocada: motor=piper | Voz neural local: Faber (Piper)`).
- **Mesmo rádio de sempre**: o Piper entrega PCM (~22 kHz) a um `SpeechOutput` compartilhado com o SAPI — fila, efeito de rádio, bips, volume e saída de voz são os mesmos. A "Velocidade da fala" (–10…+10) vira a velocidade do Piper (0,4× a 1,6×).
- **Testes**: 570 (5 novos em `PiperVoiceTests`: catálogo/URLs das 4 vozes, fallback de id desconhecido, descoberta dos arquivos do modelo, sintetizador sem voz baixada não quebra, padrão da configuração).

### Coach por curva, metas e erros repetidos (v2.2)

- **"O que eu faço na curva 4?" / "Como estou na curva 12?"** (`CornerCoach`, número lido da frase — dígito ou por extenso: "curva doze", "curva vinte e dois"): compara a sua última volta com curvas com a **sua melhor volta da sessão** (`CornerAnalyzer`) e responde com números reais: *"Na curva 1 você perde 0,18 s em relação à sua melhor volta (1:30.00): freou 16 m mais cedo, ápice 4 km/h mais lento. Tente frear cerca de 10 metros mais tarde."* — uma dica priorizada (freada → saída → ápice → tempo), ou *"Curva 2: está bem — praticamente igual à sua melhor volta."*
- **"Qual a minha meta?"** (`GoalTracker`): meta = **volta ideal por setores** (soma dos melhores setores — nunca acima do seu melhor tempo); diz quanto falta e as curvas onde ainda dá para ganhar: *"Sua meta é a volta ideal por setores: 1:32.356. Sua melhor volta é 1:33.054 (volta 4) — faltam 0,70 s. Onde ainda dá para ganhar: curva 2 (0,52 s), curva 4 (0,04 s)."* Sem setores, a meta é a própria melhor volta.
- **Coach automático no treino/teste** (`PracticeCoach`; **Configuração → COACH AUTOMÁTICO NO TREINO**, padrão ligado): se você repete o mesmo erro numa curva nas **duas últimas voltas** (freada ≥ 12 m mais cedo, ápice ≥ 4 km/h ou saída ≥ 4 km/h mais lentos, com perda > 0,03 s nas duas), avisa **uma vez** por curva/tipo: *"Você vem errando a freada da curva 1: nas duas últimas voltas freou cerca de 16 metros antes da sua melhor volta e perdeu 0,18 s por volta. Tente frear mais tarde nessa curva."* Fala pelo scheduler (respeita "silêncio" e "só nas retas") e **não fala sozinho em corrida/classificação** — ali só quando você perguntar.
- **"Essa curva é meu jeito"**: **"para de corrigir a curva 4"** / **"não corrige a curva 4"** / **"essa curva é do meu jeito"** (sem número, o app pergunta qual) → o coach para de corrigir/avisar essa curva e ela sai das sugestões; **"volta a corrigir a curva 4"** / **"pode corrigir a curva 4"** reativa; **"limpa as curvas"** libera todas. Fica gravado por pista no SQLite (`coach_preferences`) e vale nas próximas sessões.
- **Comandos válidos**: 63 comandos (25 perguntas, 14 de box, 3 SDK, 6 de app [plano + legenda + campos da legenda], 3 de voz, 2 do coach, 10 de chat).

### IA conversacional sobre os nossos números (v2.3)

Com a IA ligada (llama-server local ou provedor com a sua chave), perguntas **fora do vocabulário** podem ser respondidas pela IA — mas só com os **nossos** números:
- **`FactSheet`** (Core) monta um resumo determinístico do estado em pt-BR: sessão/pista/carro/volta, posição, combustível (litros, consumo por volta, autonomia, voltas restantes, preciso/falta), **plano** (paradas, janela, litros), **relativos** (frente/atrás com nome, número, gap e metros; líder), incidentes, clima (umidade, chuva, temperaturas), box marcado, melhor/última/volta ideal e as 3 curvas com maior perda (delta + observação). Esse texto vira o "Contexto (os ÚNICOS números que você pode usar)" enviado ao modelo.
- **Contrato do prompt**: novo campo `"answer"` — só para perguntas sobre os dados que nenhuma intenção cobre ("quanto falta para o fim?", "qual meu melhor setor?", "como está a pista?"), no máximo 2 frases, português, sem markdown; o modelo deve **copiar os números exatamente como estão no Contexto** ("NUNCA calcule, some, arredonde nem invente"); se precisar de número que não está lá, deixa vazio; se houver ação, deixa vazio.
- **Validação pós-resposta** (`FactSheet.Validate`): todo número da resposta tem de existir no resumo (tolerância de 0,011 para formatos como 18,2 × 18,20; tempos `1:33.054` convertidos em segundos). Se a IA inventar, arredondar ou calcular, a resposta é **descartada** e o app fala *"Não tenho esse dado com segurança — só respondo com os números da telemetria. Você pode perguntar por combustível, plano, voltas, posição, incidentes, curvas ou sua meta."* O log registra "IA respondeu com número que não está no resumo; resposta descartada."
- Perguntas do vocabulário continuam respondidas pelo **determinístico** (a IA só entra quando o interpretador não entende). Respostas da IA passam pelo porteiro de trecho calmo ("silêncio"/"só nas retas"). Continua local ou provedor com a sua chave; o aviso de privacidade das configurações continua valendo.

### Legenda flutuante sobre o jogo — overlay (v2.4)

A última peça do plano v2: uma **legenda transparente sempre no topo** (`OverlayWindow`, WPF `AllowsTransparency` + `Topmost`) para ler com o jogo em primeiro plano:
- **Ligar/desligar por voz**: **"mostra a legenda"** (também "liga a legenda", "mostra o overlay") e **"esconde a legenda"** ("tira a legenda", "desliga a legenda") — respostas "Legenda ligada." / "Legenda desligada.". A escolha fica guardada em `configuracoes.json` (`OverlayVisible`) e a legenda volta a abrir na próxima execução.
- **Conteúdo**: linha 1 (destaque) = a linha do plano (`Plano: 2 paradas · próxima volta 10–12 · +43 L · tanque dá ~18 voltas`); linha 2 (âmbar) = última resposta ou alerta falado; linha 3 (cinza) = status — sessão/volta, posição e `Frente · Atrás · Incidentes`.
- **Comportamento**: não aparece na barra de tarefas nem no ALT+TAB (`WS_EX_TOOLWINDOW`), **não rouba o foco do jogo** (`WS_EX_NOACTIVATE`) e não é ativada ao aparecer (`ShowActivated=False`); nasce no centro-inferior da área de trabalho (acima da barra) e **pode ser arrastada com o mouse** para onde você quiser (a partir daí fica onde você deixou). No modo janela cheia sem borda do iRacing ela aparece por cima; em "fullscreen exclusivo" (raro no iRacing) fica atrás — use o modo janela/borderless.
- **Não toca no simulador**: nenhuma tecla, nenhum arquivo; é só uma janela por cima. `ClickThrough` existe no controle (estilo `WS_EX_TRANSPARENT`) para quando a legenda ficar no meio da visão, ainda sem comando de voz/configuração (ver P-50).

**Posição da legenda (v2.7)**: em **Configuração → LEGENDA (OVERLAY)** — **POSIÇÃO DA LEGENDA** (‹ ›): Inferior centro (padrão), Inferior esquerda/direita, Superior centro/esquerda/direita, Meio esquerda/direita e **Personalizada (arrastada)**; **TELA DA LEGENDA** (‹ ›): qualquer monitor da máquina (lista do Windows, principal primeiro, com a resolução). **Arrastar a legenda com o mouse** grava a posição na hora como Personalizada (`OverlayPosition=Custom`, `OverlayX/OverlayY` no `configuracoes.json`) e ela volta exatamente ali na próxima execução. Trocar preset/tela na Configuração reposiciona na hora ao **Salvar** (não precisa reiniciar).

**Campos da legenda (v2.8)**: o piloto escolhe **o que aparece** no overlay, na **Configuração → LEGENDA (OVERLAY) → CAMPOS DA LEGENDA** (Ligado/Desligado por campo) ou por voz — e o app responde e mostra na hora:
- Campos: **Plano** (linha de destaque), **Última resposta/alerta** (âmbar — toda resposta falada ou alerta também aparece ali), **Combustível** ao vivo (`Combustível: 18,2 L · +7 voltas pelo consumo médio · faltam 28 voltas`), **Tempos** (`Melhor 1:33.054 · Última 1:33.42`), **Volta e posição** (`Corrida · Volta 12 de 40 · 3º de 6`), **Relativos** (`Frente: 0,8 s (120 m) · Atrás: 1,4 s`), **Incidentes** (`Incidentes: 4/17`). Padrão: plano, resposta, combustível, volta/posição, relativos e incidentes (tempos desligado).
- **Por voz**: *"mostra combustível na legenda"*, *"mostra os tempos na legenda"*, *"mostra os relativos na legenda"* (também plano, resposta, posição, incidentes, autonomia/litros), *"tira incidentes da legenda"* / *"legenda sem incidentes"*, *"**legenda completa**"* (tudo) e *"**legenda compacta**"* (só plano + última resposta). Respostas: *"Certo: tempos na legenda."*, *"Certo: tirei incidentes da legenda."* — e a legenda atualiza na hora; fica guardado em `OverlayFields` no `configuracoes.json`.
- Linhas vazias somem sozinhas (se o campo está desligado ou sem dado, a linha não ocupa espaço) e a legenda centraliza/reposiciona conforme o preset escolhido.

### Comandos válidos

Botão **Comandos válidos** no rodapé: uma janela com **tudo o que dá para falar ou digitar**, em sete grupos — *Perguntas ao engenheiro* (25 exemplos, um por intenção: combustível, autonomia, consumo, até o fim, onde perde tempo, volta ideal, recorde, histórico de consumo, tempos, relatório, sessão, posição, box, ajuda), *Comandos de box* (14: litros, até o fim, tanque cheio, tiras/cancela, pneus por roda, composto seco/chuva, reparo rápido, para-brisa, limpa tudo) *Comandos do simulador (SDK)* (3: "começa a gravar a telemetria", "para de gravar a telemetria" — TelemCommand, gravam o `.ibt` — e "recarrega as texturas" — ReloadTextures), *Plano e legenda (app)* (6: "aplica o plano no box", "mostra a legenda", "esconde a legenda", "mostra combustível na legenda", "tira incidentes da legenda", "legenda compacta"), *Voz* (3: silêncio, fala só nas retas, volta a falar), *Coach (app)* (2: "para de corrigir a curva 4", "volta a corrigir a curva 4") e *Chat* (10 frases sociais com o texto do atalho `AutoChatStr` lido do seu `app.ini`, ex.: "Pitting In"), mais a seção *O que o app não faz*. Tem filtro por palavra ("pneu" → 6 de 63) e a contagem (63 comandos). A lista vem de `CommandCatalog` (Core), o mesmo código que interpreta as frases — um teste garante que **cada exemplo do catálogo cai no interpretador certo** e que nenhuma intenção ficou de fora.

### Configuração

Botão **Configuração** no rodapé: tudo o que o usuário pode mudar fica numa tela só (janela modal, aplica no **Salvar**, sem reiniciar):

- **Voz e microfone**: microfone, saída, voz SAPI, volume, velocidade da fala, efeito de rádio, bips, janela de escuta (s), PTT (Definir/Limpar — aplica na hora), modelo Whisper (troca em runtime se o reconhecedor for Whisper).
- **Estratégia e dados**: margem de combustível, tempo de parada (plano), oferecer plano na corrida, **aplicar plano no box** (marca a próxima parada sozinho), **pneus no plano automático**, spotter por voz, avisos críticos no silêncio, **coach automático no treino**, histórico ligado/desligado, abrir pasta de dados/logs, gerar diagnóstico.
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
- **Demo acelerada** (para ver alertas, chuva e paradas sem esperar): `CurvaUmVoice.exe --demo --timescale=10` → uma volta de 93 s em ~9,3 s (corrida inteira em ~6 min); `--timescale=60` corre a corrida de 40 voltas em ~1 min.

### IA local (v0.5) — opcional

Arquitetura híbrida (docs/010): o **determinístico responde primeiro** (intenções, cálculos, comandos de box, contexto de conversa). A **IA local só entra quando o determinístico não entendeu** a frase, e nunca executa nada: ela devolve um JSON com intenções nomeadas ou frases do vocabulário dos comandos, que passam pelo mesmo validador e pelo mesmo dispatcher do app.

- **Ativar** em **Configuração → IA** (ou no `configuracoes.json`): `"LlmEnabled": true` (padrão `false`), `"LlmProvider": "openai"` (API estilo OpenAI: `POST {LlmEndpoint}/chat/completions` — llama-server, LM Studio, vLLM) ou `"ollama"` (`POST {LlmEndpoint}/api/chat`), `"LlmEndpoint": "http://localhost:8081/v1"` (llama-server) ou `"http://localhost:11434"` (Ollama), `"LlmModel": ""` (vazio = primeiro modelo que o servidor listar), `"LlmTimeoutMs": 4000`.
- **Contrato**: o modelo responde `{"actions":[{"intent":"<INTENÇÃO>","phrase":"<frase>"}],"reply":""}`; só valem intenções da lista do app (ou `CarCommand`/`ChatCommand` com uma frase que o `CarCommandParser` aceite); `reply` só é usado para conversa e é **descartado se tiver números** (a IA não pode inventar telemetria). Até 3 ações por frase; timeout curto; qualquer erro/timeout/resposta inválida cai na resposta determinística.
- **Contexto**: cada chamada leva um resumo da telemetria (pista, carro, volta, combustível, consumo, autonomia, voltas restantes, posição, melhor/última volta) e o modelo não deve inventar números além daqueles.
- **Memória de conversa (determinística)**: perguntas encadeadas — "quanto estou gastando?" → "e para terminar?" responde quanto falta; "e quantas voltas?" responde a autonomia. Frase nova: "quanto estou gastando?" responde o consumo médio por volta e a base do cálculo.
- **Frase composta (determinística)**: "coloca 30 litros no box e não troca os pneus" executa as duas partes (até 3), só depois de confirmar que todas passam no parser.
- **Status na interface**: pílula "IA local: …" ao lado do status de conexão (tooltip com provedor/endpoint/modelo/timeout).
- **Modelos de raciocínio** (Qwen3/Ornith etc. com `--reasoning on`): o cliente manda `chat_template_kwargs: {"enable_thinking": false}` (Ollama: `"think": false`) para o JSON sair direto em `content`; se ainda assim vier vazio, tenta ler `reasoning_content`. Medido com `Ornith-1.5-9B-Q6_K` em llama-server (8081, GPU): 165–335 ms por chamada.
- **Escolha do modelo** (mesmo prompt do app, medido em 25/12): 9B em GPU (Ornith-1.5-9B-Q6_K) 165–335 ms; 9B q4 em CPU (deepseek 9B) 1,5–3,0 s; 4B Q3 1,0–1,9 s, mas erra mais o formato (frase composta vira "poe trinta", sem "litros", e é descartada pelo validador). Para jogar em casa: 9B na GPU se sobrar VRAM, ou `-ngl 0 -c 2048 -t 6 -rea off` em CPU (0 GB de VRAM, ~2 s). Em outro PC na LAN (ex.: Xeon): `--host 0.0.0.0`, porta 8081 liberada no firewall, Endpoint `http://IP:8081/v1`, `LlmTimeoutMs` 30000. Provedor externo (Groq/OpenRouter): Endpoint + Modelo + Chave de API, timeout 8000 — a tela avisa que a frase e o resumo da telemetria saem do computador.

### Dados locais

- Configuração: `%LOCALAPPDATA%\iRacingAssistAI\configuracoes.json`
- Memória de consumo: `%LOCALAPPDATA%\iRacingAssistAI\memoria_combustivel.json`
- Log: `%LOCALAPPDATA%\iRacingAssistAI\logs\app-AAAAMMDD.log`

## Teste em pista (roteiro rápido)

1. Abra o iRacing e **entre na pista** (treino/prática/corrida). Depois abra o **Curva Um Voice** pelo atalho — ele conecta sozinho. Se o iRacing estiver rodando como administrador, abra o app como administrador também (UIPI bloqueia o broadcast entre níveis).
2. Fale pelo **PTT** (padrão Ctrl+Shift+E ou o botão/tecla que você definiu — hoje está "Seta para cima"): segure e fale; toque curto alterna. O texto aparece em "ÚLTIMO COMANDO" e a resposta sai na voz.
3. O que olhar (para relatar bugs):
   - a janela conecta e mostra pista/carro/volta/combustível?
   - comandos de box: `coloca 20 litros no box`, `troca os pneus`, `não troca os pneus`, `limpa tudo` → a faixa **BOX MARCADO** confirma pela telemetria? (os comandos só valem com o piloto dentro do carro)
   - chat: `vou entrar no pit`, `obrigado` (`manda ok`) → a mensagem sai no chat do iRacing?
   - alertas: combustível faltando para o fim, bandeira, motor, clima → aparecem e falam na hora certa (sem falar em curva/freio)?
   - modo **Compacto** segue os números? `quanto de combustível tenho?`, `dá para terminar?`, `onde estou perdendo tempo?`, `como foi minha corrida?`
   - o cartão **TELEMETRIA** (gráfico de velocidade) aparece depois da 1ª volta completa?
4. Se algo falhar, guarde e mande: o log `%LOCALAPPDATA%\CurvaUmVoice\logs\app-AAAAMMDD.log`, o relatório do botão **Diagnóstico** (em `relatorios\diagnostico-*.txt`) e o texto que apareceu em "ÚLTIMO COMANDO"/no cartão de voz.
5. Sem IA: o app funciona só com o catálogo (botão **Comandos válidos**). Com IA ligada (`Configuração > USAR IA`), o servidor precisa estar no ar — se cair, o comportamento é o mesmo de desligada, com até `LlmTimeoutMs` de espera antes do "Não entendi". Se for usar IA no teste, suba o `llama-server` e confira em `Testar conexão`.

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

## Próximas versões (plano v2)

Depois de comparar o Curva Um Voice com o CoachRubio (site + Sporting Code), o plano das próximas
versões está em [`docs/PLANO_V2.md`](docs/PLANO_V2.md): **v1.9** pacote de corrida (spotter,
relativos, incidentes, reparo, demo com outros carros), **v2.0** voz (silêncio, "só nas retas"),
**v2.1** traçado da sua volta sobre a ideal nos Relatórios, **v2.2** coach por curva por voz +
erros repetidos + metas, **v2.3** IA conversacional sobre os nossos números, **v2.4** overlay.
Fora do plano por regra: trocar janelas do simulador por teclas sintéticas (fora do SDK) e
nuvem/CPF/saldo.

## Ícone

`python tools/make_icon.py` (PIL) desenha o ícone em 1024 px e gera `src/iRacingAssist.Desktop/Assets/curvaumvoice.ico` (16, 20, 24, 32, 40, 48, 64, 128, 256 px) e `Assets/logomark.png` (usado no cabeçalho da janela). O `.ico` vai como `ApplicationIcon` (janela, barra de tarefas, atalhos e "Aplicativos instalados") e `/Assets/logomark.png` é recurso WPF. Prévia em `dist/icone-preview.png`.

## Testes

```
dotnet build iRacingAssistAI.slnx
dotnet test iRacingAssistAI.slnx --no-build
```

Cobrem: interpretador de perguntas e de comandos de box/chat, cálculo de combustível (mediana, margem, corrida por voltas e tempo, memória, consumo instantâneo), dispatcher (validação, piloto no carro, envio, confirmação, timeout, recusa), chat macros do `app.ini`, memória por carro+pista, simulador (incluindo estado de box), leitura da memória compartilhada da SDK, empacotamento do broadcast, DSP/bips do rádio e geração de áudio pela voz pt-BR.

## Limites conhecidos (ver `docs/pendencias.md`)

- Caminho de leitura e de **escrita** validados contra memória sintética e simulador interno, **não** ainda numa sessão real do iRacing.
- Comandos de box só são aceitos pelo iRacing com o piloto dentro do carro; se o iRacing estiver elevado (admin) e o app não, o Windows (UIPI) descarta o broadcast — o app detecta e avisa.
- Composto de pneu (seco/chuva) não tem confirmação pela telemetria — o app avisa ao trocar.
- IA é opcional e só entra quando o determinístico não entende; erro de chave (401), cota (429) ou servidor fora cai no "Não entendi" (a mensagem exata aparece no teste de conexão).
- Instalador por usuário (HKCU), framework-dependent, sem assinatura de código (SmartScreen aparece); o `CurvaUmVoice-Setup.exe`/SFX só é gerado na máquina que tem WinRAR; desde a v2.6 o instalador baixa o .NET 10 Desktop Runtime e oferece o download do modelo Whisper e da voz Piper (nada disso vai no pacote).
- A SDK não oferece comando de farol/limpador; isso não é prometido.

## Licença

MIT — ver [LICENSE](LICENSE). Vozes Piper pt-BR e o runtime sherpa-onnx são MIT/Apache (modelos do release oficial do sherpa-onnx).
