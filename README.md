# iRacing Assist AI

Engenheiro de corrida virtual local para Windows: lê a telemetria do iRacing pela SDK oficial (memória compartilhada), calcula estratégia de combustível, responde por voz em português e executa comandos de box/chat pelo broadcast oficial, confirmando pela telemetria.

Estado atual: **MVP-0 + v0.2 (comandos de box e chat, memória de consumo, voz com efeito de rádio)** — ver `docs/pendencias.md`.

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

## Como rodar

Requer .NET SDK 10.

```
INICIAR_IRACING.bat      -> conecta no iRacing (abra o simulador e entre na pista)
INICIAR_DEMO.bat         -> modo demonstração, com dados simulados (faixa amarela na tela)
```

No modo demo o simulador interno também aceita os comandos de box, então o ciclo enviar → confirmar funciona sem o jogo.

### Voz (Windows)

- **Síntese**: Microsoft Maria Desktop (pt-BR) pelo SAPI, com efeito de rádio e bips (ligáveis em `configuracoes.json`: `RadioEffect`, `RadioBeeps`).
- **Reconhecimento**: o app usa a API moderna do Windows (`Windows.Media.SpeechRecognition`, WinRT) — o `System.Speech` (SAPI desktop) **não recebe reconhecedor pt-BR** nem com o pacote de Fala instalado. Requisitos no Windows (já atendidos nesta máquina):
  1. Configurações → Hora e idioma → Idioma e região → Português (Brasil) → Opções de idioma → **Reconhecimento de fala** instalado;
  2. Configurações → Privacidade e segurança → **Fala** → **Reconhecimento de fala online** ligado (o reconhecedor não inicia sem esse aceite; código de erro 0x80045509);
  3. Configurações → Privacidade e segurança → **Microfone** → "Permitir que aplicativos da área de trabalho acessem o microfone" ligado.
- **Uso**: `Ctrl+Shift+E` ou botão **Ouvir** → a escuta dura 6 s (o silêncio encerra antes, sem erro). Fale "quanto combustível tenho?" ou "coloca 30 litros". Sem os requisitos, o painel explica o que falta e o campo de texto faz o mesmo caminho.
- Se o Windows não reconhecer a fala, o app mostra a mensagem; o log em `%LOCALAPPDATA%\iRacingAssistAI\logs` registra o que aconteceu.

### Dados locais

- Configuração: `%LOCALAPPDATA%\iRacingAssistAI\configuracoes.json`
- Memória de consumo: `%LOCALAPPDATA%\iRacingAssistAI\memoria_combustivel.json`
- Log: `%LOCALAPPDATA%\iRacingAssistAI\logs\app-AAAAMMDD.log`

## Estrutura

```
src/iRacingAssist.Core       domínio, combustível, intenções, comandos de box/chat e dispatcher (sem dependências)
src/iRacingAssist.Telemetry  leitura da SDK, fonte simulada, poller, broadcast (P/Invoke) e ElevationGuard
src/iRacingAssist.Voice      voz SAPI, DSP do rádio (biquads), bips, reprodução NAudio
src/iRacingAssist.Desktop    aplicativo WPF (MVVM), instanciação manual, Serilog
tests/iRacingAssist.Tests    xUnit (213 testes)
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
