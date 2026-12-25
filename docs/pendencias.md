# Pendências — iRacing Assist AI

Itens não bloqueantes registrados durante o desenvolvimento. O que bloqueia o usuário é avisado na hora.

## Bloqueia funcionalidade (mas não o desenvolvimento)

- **P-01 — Pacote de Fala pt-BR do Windows não instalado.** `SpeechRecognitionEngine.InstalledRecognizers()` retorna vazio nesta máquina; só existe a voz de síntese Microsoft Maria Desktop. Sem o pacote, `WindowsRecognizer.IsAvailable = false` e o painel usa o campo de texto. Instalar em: Configurações → Hora e idioma → Idioma e região → Português (Brasil) → Opções de idioma → **Reconhecimento de fala** (requer admin + internet). Depois disso o app passa a ouvir sem mudança de código.
- **P-02 — Leitura no iRacing real não verificada.** O caminho de memória foi validado contra memória sintética (`SdkMemoryTests`, layouts 44 e 48). Falta abrir o iRacing, entrar na pista e rodar `INICIAR_IRACING.bat`: conferir no log `Fonte de telemetria: IRacing`, qual `HeaderLayout` foi detectado, e se combustível/volta/circuito/posição aparecem corretos. Se o layout do cabeçalho mudar de novo, o log diz "Layout do cabecalho da SDK nao reconhecido".
- **P-03 — Codificação do broadcast de pit command.** Antes da v0.2, confirmar em `irsdk.h`/`pyirsdk` a ordem dos campos de wParam/lParam (`broadcast_type | var1<<16` × `msg<<16 | var1`, e `var2 | var3<<16`). Implementação fica atrás de `IRacingCommandDispatcher`, com confirmação por `PitSvFlags`/`PitSvFuel`.
- **P-04 — Hotkey `Ctrl+Shift+E`** registrada via `RegisterHotKey`; não foi possível automatizar o teste com o jogo em foco. Testar manualmente (o app avisa no painel enquanto escuta).
- **P-08 — Semântica de `SessionLapsRemain`** em corrida: verificar se conta a volta atual. O cálculo de "voltas restantes" usa esse valor direto; se contar diferente, ajustar em `FuelPlanCalculator.RemainingLaps`.

## Próximas etapas (na ordem)

- **v0.2 — Comandos de pit stop.** Dispatcher seguro (validar → consultar matriz → exigir "piloto no carro" → executar → confirmar pela telemetria), pneus por eixo, combustível, limpar seleção, reparo rápido. PTT por botão de volante (DirectInput) — P-07.
- **v0.3 — Alertas + SpeechScheduler.** Prioridades (crítico/importante/informativo) e segurar fala de baixa prioridade quando `Brake`/aceleração lateral estão altos (frenagem/curva) — P-06.
- **v0.4 — Histórico e análise.** SQLite, importação de `.ibt`, ring buffer por `LapDistPct` para "onde estou perdendo tempo", deltas oficiais (`LapDeltaToOptimalLap` etc.) — P-10.
- **v0.5 — LLM local.** Ollama opcional, tool-calling apenas com intenções já validadas, timeout curto, fallback determinístico — P-11.
- **v1.0 — Distribuição.** Instalador, diagnóstico, modo compacto, gráficos, nome de produto próprio (evitar a marca "iRacing" em distribuição) — P-12, P-14.

## Dívidas técnicas / limitações conhecidas

- **P-05** — Palavra de ativação ("Engenheiro") e escuta contínua: adiadas. Whisper/SAPI ditado não são wake-word engines; só depois de medir custo de CPU com o iRacing rodando.
- **P-09** — Sem gravação de sessão (`.jsonl`) para replay/regressão.
- **P-13** — Demonstração: consumo fixo (2,4 L/volta), tanque de 46 L para o percentual, 12 voltas de 93 s.
- **P-15** — Reconexão testada só em modo sintético; validar troca treino → corrida no sim real. `IRacingSdkSource` reabre a memória a cada 2 s quando ela some.
- **P-16** — Logs do app: `%LOCALAPPDATA%\iRacingAssistAI\logs\app-AAAAMMDD.log`; configuração em `...\configuracoes.json` (gravada a cada início).
- **P-17** — O reconhecedor SAPI é por ditado livre: o ajuste fino de vocabulário (nomes de curva, números) fica para quando o pacote de Fala estiver instalado.
