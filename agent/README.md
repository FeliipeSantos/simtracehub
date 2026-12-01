# SimTraceHub Agent

Programa para Windows que roda no PC do jogo, captura a telemetria dos simuladores e envia para a plataforma SimTraceHub.

- Um único `.exe` (.NET 10 autocontido, sem instalar runtime), com ícone na bandeja do Windows perto do relógio.
- Instalação por usuário: não pede administrador. Fica em `%LOCALAPPDATA%\Programs\SimTraceHub Agent`.
- Dados do agent (configuração, logs e fila) em `%LOCALAPPDATA%\SimTraceHub\Agent`.

## Jogos suportados

| Jogo | Como lê | Configuração no jogo |
|---|---|---|
| Automobilista 2 | Memória compartilhada `$pcars2$` (`SharedMemory.h` oficial, versão ≥ 9) | Opções → Sistema → Memória compartilhada = **Project CARS 2** |
| Assetto Corsa Competizione | Memória `acpmf_physics/graphics/static` (Kunos) | Nenhuma (sempre ativa) |
| Assetto Corsa | Mesma memória, layout do AC | Nenhuma |
| iRacing | iRacing SDK (`IRSDKMemMapFileName`) | Nenhuma |
| RaceRoom | Memória `$R3E` (`r3e.h` oficial, v3) | Nenhuma |
| F1 25 / 26 | UDP porta 20777 (especificação EA, formatos 2026, 2025 e 2024) | Configurações → Telemetria: UDP **Ligado**, Broadcast **Desligado**, IP **127.0.0.1**, porta **20777**, frequência **60 Hz** |
| Gran Turismo 7 (PS5/PS4) | UDP 33739/33740, interface não documentada (layout dos projetos zetetos/gt-telemetry, MacManley/gt7-udp e Bornhall/gt7telemetry) | Nenhuma no jogo; informe o IP do console na página do agent |

**Gran Turismo 7:** o agent pede a telemetria ao console pela rede local. O jogo não informa a pista: o agent a reconhece pelo caminho percorrido na primeira volta completa, comparando com 85 layouts de referência (`circuits.bin`, veja `THIRD_PARTY.md`). Até lá os dados ficam retidos; se a pista não for reconhecida, a sessão não é enviada. Um layout conhecido no sentido contrário ganha o sufixo `(Reverse)`. A distância na volta é medida pelas posições que o jogo envia. São lidos os formatos `C` e `~`; replays vêm com o indicador de pista desligado e não são gravados. O jogo não tem um campo de volta inválida: a volta é marcada assim quando as quatro rodas saem para grama, terra ou areia (formato `C`, em circuitos pavimentados) ou quando, sem limite de voltas, ela é mais rápida que a melhor volta aceita pelo jogo e ele não a registra. Áreas de escape asfaltadas não são distinguíveis. Pausar ou reiniciar a prova não abre outra sessão: o mesmo carro na mesma pista e no mesmo modo, em até 30 minutos, continua a anterior. O GT7 não envia setores: a pista é dividida em três partes iguais da linha de referência, e os tempos são o cronômetro da volta do próprio jogo (formato `C`) ao cruzar cada divisão; não são os setores mostrados na tela do jogo. O GT7 não envia clima, temperaturas do ambiente nem composto.

**F1 25 / 26 no PS5 ou Xbox:** o agent roda em um PC da mesma rede. Na página do agent, informe o IP do console. No jogo: UDP **Ligado**, Broadcast **Desligado**, IP do **PC**, a mesma porta e formato **2025** ou **2026**. PC e console são ligados separadamente; com os dois ligados, a página avisa e só é gravado o que começou a enviar primeiro, até ele parar por 3 s. O formato 2026 segue a especificação da EA ("Data Output from F1 25: 2026 Season Pack") e ainda não foi conferido com o jogo. O Firewall do Windows precisa permitir o SimTraceHub Agent na rede **privada**. Só são aceitos pacotes deste PC e do IP informado (um endereço privado); se o roteador trocar o IP do console, atualize o campo ou reserve o IP no roteador.

O agent só **lê** dados que os próprios jogos publicam para ferramentas externas. Ele não injeta nada no jogo, não toca nos arquivos do jogo e roda com prioridade baixa. A leitura acontece a 60 Hz e copia apenas alguns bytes por leitura.

### O que é capturado

- **Canais:** velocidade, acelerador, freio, RPM, marcha, distância na volta, posição (x/y/z) e temperatura dos pneus.
- **Volante:** fica em graus quando o jogo informa o ângulo (iRacing, RaceRoom). Nos outros jogos vai em `extra.steerInput`, de -1 a 1.
- **Voltas:** o tempo e a validade vêm do próprio jogo. Os setores também, quando o jogo os publica.

| Jogo | Pista e carro (códigos) | Sessão | Volta inválida |
|---|---|---|---|
| AMS2 | ✓ | ✓ | ✓ |
| ACC | ✓ | ✓ | ✓ |
| AC | ✓ | ✓ | quatro pneus fora da pista |
| iRacing | ✓ (do YAML da sessão) | ✓ | pontos de incidente na volta |
| RaceRoom | pista ✓; carro como `model-<id>` | ✓ | ✓ |
| F1 25 / 26 | `track-<id>` / `team-<id>` | ✓ | ✓ |
| GT7 | pista reconhecida pelo traçado; carro como `car-<id>` | prova de tempo e corrida | parcial (veja acima) |

Os nomes de exibição de pistas e carros podem ser ajustados depois no catálogo da plataforma.

## Uso

1. Extraia `SimTraceHubAgentSetup-<versão>.zip` e execute o instalador que está dentro.
2. Na primeira execução, entre com o e-mail e a senha da plataforma. O agent registra este PC como dispositivo e guarda **apenas a chave do dispositivo**, criptografada com DPAPI para o seu usuário do Windows. A senha não é salva, e os tokens da sessão de login são revogados logo em seguida.
3. Abra um jogo e vá para a pista. O ícone fica verde enquanto o agent grava.
4. Clique duas vezes no ícone para abrir **Status e diagnóstico**: jogo, pista, volta, pedais em tempo real, taxa de captura e situação da fila.

### Funcionamento offline

Cada lote é gravado em disco **antes** de ser enviado. Sem internet, ou com a plataforma fora do ar, os lotes ficam na fila (`queue\pending`) e são reenviados com backoff de 2 s até 5 min.

O reenvio usa o mesmo `batchId`, então a plataforma nunca duplica dados. Lotes recusados (400/409) vão para `queue\rejected` junto com o motivo. Uma resposta 401 (dispositivo revogado) desconecta o agent até você entrar de novo; os lotes continuam na fila. Parado, o agent confirma a cada 10 s que continua conectado, então perceber a desconexão não depende de jogar.

### Endereço da plataforma

O agent entra em `https://simtracehub.com/` (site e API no mesmo domínio). Um PC já conectado continua na plataforma em que entrou até você desconectar. Para desenvolver contra a plataforma local, defina `SIMTRACEHUB_API_URL=http://localhost:5080/` antes de abrir o agent sem estar conectado. Fora deste computador e da rede local, o endereço precisa ser **HTTPS**.

## Desenvolvimento

Não é preciso ter o .NET instalado: o build roda no container do SDK.

```bash
# testes (unitários; o e2e só roda com AGENT_E2E_API)
docker run --rm -v "$PWD:/src" -w /work mcr.microsoft.com/dotnet/sdk:10.0 sh -c 'cp -r /src/. /work && dotnet test tests/SimTraceHub.Agent.Tests'

# e2e contra a API do docker compose
docker run --rm --network simtracehub_default -e AGENT_E2E_API=http://api:8080/ -v "$PWD:/src" -w /work \
  mcr.microsoft.com/dotnet/sdk:10.0 sh -c 'cp -r /src/. /work && dotnet test tests/SimTraceHub.Agent.Tests --filter EndToEnd'

# exe (win-x64, arquivo único) e instalador
docker run --rm -v "$PWD:/src" -w /work mcr.microsoft.com/dotnet/sdk:10.0 sh -c \
  'cp -r /src/. /work && dotnet publish src/SimTraceHub.Agent -c Release -o /out && mkdir -p /src/dist && cp /out/SimTraceHubAgent.exe /src/dist/'
docker run --rm -v "$PWD:/src" -w /src/installer debian:stable-slim sh -c \
  'apt-get update -qq && apt-get install -y -qq nsis zip && makensis -DVERSION=0.6.0 -DSRC=../dist SimTraceHubAgent.nsi && cd ../dist && mkdir -p ../release && rm -f ../release/*.zip && zip ../release/SimTraceHubAgentSetup-0.6.0.zip SimTraceHubAgentSetup-0.6.0.exe'
```

O `.zip` fica em `agent/release/` e vai para o git: é dele que o site serve o download, então um `git pull` no servidor já traz a versão nova. Faça commit só de versões prontas para publicar (cada uma fica no histórico do repositório).

### Simulador de desenvolvimento

`tools/SimTraceHub.Agent.DevSim` publica telemetria **sintética** nos formatos do AMS2 (memória compartilhada) e do F1 25 (UDP). Serve para testar o agent sem os jogos. Os dados vão identificados como pista "DevSim Oval" e carro "DevSim Car".

```powershell
$env:SIMTRACEHUB_DEVSIM = "1"   # o agent aceita a memória do AMS2 sem o processo do jogo
.\SimTraceHubAgent.exe
.\SimTraceHubDevSim.exe ams2 3 30   # 3 voltas de ~30 s
.\SimTraceHubDevSim.exe f1 3 30
```

## Estrutura

```text
src/SimTraceHub.Agent.Core/   leitores dos jogos, gravador de sessão, fila em disco, upload (testável em qualquer SO)
  Sources/Ams2|Kunos|IRacing|R3E|F1   um leitor por jogo → TelemetryFrame normalizado
  Recording/SessionRecorder           sessões, voltas (tempo do jogo), lotes por volta/10 s/3000 amostras
  Sync/BatchQueue|Uploader|PlatformClient
src/SimTraceHub.Agent/        app Windows (bandeja, login, diagnóstico, início automático)
tests/SimTraceHub.Agent.Tests/
tools/                        DevSim e gerador de ícone
installer/                    script NSIS
```

## Canais por jogo

Além dos básicos (velocidade, pedais, marcha, RPM, volante, posição e temperatura dos pneus):

| Canal | AMS2 | AC | ACC | iRacing | RaceRoom | F1 25 / 26 | GT7 |
|---|---|---|---|---|---|---|---|
| Força G lateral e longitudinal | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | |
| Giro do carro (yaw) | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| ABS / controle de tração atuando | ABS | ✓ | ✓ | ABS | ✓ | | TC |
| Rotação das rodas | ✓ | ✓ | ✓ | | ✓ | ✓ | ✓ |
| Temperatura dos freios | ✓ | ✓ | ✓ | | ✓ | ✓ | |
| Pressão dos pneus | ✓ | ✓ | ✓ | | ✓ | ✓ | |
| Desgaste dos pneus | ✓ | ✓ | | | | ✓ | |
| Combustível | ✓ | ✓ | ✓ | ✓ | ✓ | kg | ✓ |

Um valor que o jogo não preenche não é enviado. Esses canais seguem os layouts publicados e ainda não foram conferidos com os jogos.

## Limitações conhecidas

- **Nenhum jogo real foi testado ainda.** Os layouts seguem as especificações oficiais e foram validados com dados sintéticos, mas a conferência final precisa ser feita no PC de jogo. Use a tela de diagnóstico para isso.
- O executável e o instalador **não têm assinatura digital**, então o Windows SmartScreen pode alertar. Para distribuir, é preciso um certificado de assinatura de código.
- iRacing e AC não publicam se a volta é inválida nem os tempos de setor da forma usada aqui.
- No F1 25, a última volta da sessão fica sem tempo se o jogo parar de enviar pacotes antes de publicá-lo.
