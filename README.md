# iRacing Assist AI

Engenheiro de corrida virtual local para Windows: lê a telemetria do iRacing pela SDK oficial (memória compartilhada), calcula estratégia de combustível e responde por voz em português.

Estado atual: **MVP-0 (Fase 1 + Fase 2 + primeira voz)** — ver `docs/pendencias.md`.

## O que já funciona

- **Telemetria**: leitura da memória compartilhada `Local\IRSDKMemMapFileName` (somente leitura, nenhuma DLL no simulador) + fonte simulada para desenvolvimento sem o jogo.
- **Engenheiro**: consumo por volta derivado do delta de `FuelLevel` no cruzamento de linha; mediana das últimas 10 voltas válidas (voltas com pit/reabastecimento descartadas); autonomia; voltas restantes; combustível necessário com margem; veredito (suficiente / no limite / vai faltar).
- **Comandos por texto e por voz**: interpretador determinístico em pt-BR (sem LLM), respostas faladas pela voz SAPI do Windows.
  - "Quanto combustível tenho?" · "Quantas voltas consigo fazer?" · "Consigo terminar a corrida?" · "Quanto falta de combustível?" · "Qual minha melhor volta?" · "Qual a minha posição?" · "Qual circuito é esse?" · "Ajuda"
  - Comandos de pit stop e de controles do carro são reconhecidos e respondidos com honestidade: ainda não implementados / não existem na SDK.
- **Interface**: painel escuro com status de conexão, combustível, sessão, estratégia e voz.

## Como rodar

Requer .NET SDK 10 (já instalado nesta máquina).

```
INICIAR_IRACING.bat      -> conecta no iRacing (abra o simulador e entre na pista)
INICIAR_DEMO.bat         -> modo demonstração, com dados simulados (faixa amarela na tela)
```

Ou por linha de comando:

```
dotnet run --project src/iRacingAssist.Desktop -- --demo
dotnet run --project src/iRacingAssist.Desktop
```

### Voz (Windows SAPI)

- **Síntese**: voz Microsoft Maria Desktop (pt-BR) instalada neste Windows — funcionando.
- **Reconhecimento**: o ditado pt-BR do Windows depende do pacote de **Fala** do idioma pt-BR, que **não está instalado nesta máquina**. Sem ele, o painel avisa e o campo de texto faz o mesmo caminho. Instalação: Configurações → Hora e idioma → Idioma e região → Português (Brasil) → Opções de idioma → **Reconhecimento de fala**.
- **Hotkey de escuta**: `Ctrl+Shift+E` (ou botão "Ouvir"). A escuta para sozinha após 6 s.

### Dados locais

- Configuração: `%LOCALAPPDATA%\iRacingAssistAI\configuracoes.json`
- Log: `%LOCALAPPDATA%\iRacingAssistAI\logs\app-AAAAMMDD.log`

## Estrutura

```
src/iRacingAssist.Core       domínio, cálculos de combustível, intenções e respostas (sem dependências)
src/iRacingAssist.Telemetry  leitura da SDK, fonte simulada, poller
src/iRacingAssist.Voice      síntese e reconhecimento pela voz do Windows (System.Speech)
src/iRacingAssist.Desktop    aplicativo WPF (MVVM), injeção manual de dependências, Serilog
tests/iRacingAssist.Tests    xUnit (94 testes)
docs/                        documentação do projeto, matriz da SDK e pendências
```

## Testes

```
dotnet build iRacingAssistAI.slnx
dotnet test iRacingAssistAI.slnx --no-build
```

Cobrem: interpretador de comandos, cálculo de combustível (mediana, margem, corrida por voltas e por tempo), respostas faladas, simulador, configuração, leitura da memória compartilhada com os dois layouts de cabeçalho da SDK conhecidos, e geração de áudio WAV pela voz pt-BR.

## Limites conhecidos

- O caminho de leitura do iRacing foi validado contra uma memória sintética com o layout da SDK, **não** ainda numa sessão real (ver `docs/pendencias.md`, P-02).
- Ainda não há comandos de pit stop (próxima etapa), alertas automáticos, histórico, análise de pilotagem nem LLM.
- A SDK não oferece comando de farol/limpador; isso não será prometido.
