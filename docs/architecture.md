# Arquitetura

## Visão geral

```text
 SimTraceHub Agent ──(HTTPS, Device key, lotes gzip)──┐
                                                         ▼
 Navegador ──► Next.js (páginas + BFF) ──(JWT)──► ASP.NET Core API ──► PostgreSQL + TimescaleDB
                 cookies httpOnly                       │    ▲                  ▲
                                                        │    │                  │
                                                        ▼    │      SimTraceHub.Worker (pós-processamento)
                                                  Object storage (S3/R2/local): payload bruto dos lotes
```

**Monólito modular.** Um único deploy de API, um Worker separado e um banco. Os módulos têm fronteiras claras e podem virar serviços separados no futuro, se o volume justificar.

## Exposição da API

A API é consumida só pelo **SimTraceHub Agent** e pelo **BFF do Next.js**, sem clientes de terceiros.
- **Desenvolvimento:** a API escuta apenas em `127.0.0.1`.
- **Produção** (`infrastructure/nginx/simtracehub.conf`): site e API usam o mesmo domínio (`simtracehub.com`), e em `/api/` ele expõe somente o que o agent usa: login e logout para o vínculo, `devices/register`, `devices/current`, `devices/current/revoke` e `ingestion/batches`. Todo o resto (dados do usuário, analytics) responde `404` de fora e é acessado pelo frontend pela rede interna.
- **Swagger e OpenAPI:** ficam desligados fora de Development (`OpenApi:Enabled`).

## SimTraceHub Agent

Veja [agent/README.md](../agent/README.md). Resumo da arquitetura:
- **Leitores por jogo:** AMS2, ACC, AC, iRacing, RaceRoom e F1 25 / 26, baseados nas especificações oficiais, e Gran Turismo 7 (interface não documentada). Cada um converte o formato do jogo para um `TelemetryFrame` normalizado.
- **SessionRecorder:** detecta sessões e voltas, fecha cada volta com o tempo publicado pelo jogo e corta os lotes do contrato v1.
- **Fila em disco:** o lote é gravado antes do envio.
- **Uploader:** idempotente pelo `batchId`, com backoff, pausa em 401 e quarentena para 400/409.
- **Execução:** app de bandeja na sessão do usuário. Não pode ser um serviço do Windows, porque a memória compartilhada dos jogos existe só na sessão do usuário. Só a chave do dispositivo fica guardada, protegida com DPAPI.

## Camadas do backend

| Projeto | Responsabilidade | Depende de |
|---|---|---|
| `Domain` | Entidades, invariantes e regras (por exemplo: rotação de refresh token, limites de plano, janela da sessão) | nada |
| `Application` | Casos de uso por módulo, contratos (DTOs), validação e interfaces de infraestrutura (`IAppDbContext`, `ITelemetryWriter`, `IObjectStorage`…) | Domain, abstrações do EF Core |
| `Infrastructure` | EF Core/Npgsql, migrations, SQL específico (COPY, `ON CONFLICT`, `SKIP LOCKED`), JWT, PBKDF2, S3/local | Application |
| `Api` | HTTP: controllers, autenticação, autorização, rate limiting, ProblemDetails, correlation id, OpenAPI | Infrastructure |
| `Worker` | Host em segundo plano que processa os lotes persistidos | Infrastructure |

A Application referencia apenas as abstrações do EF Core (`DbSet`, LINQ) para compor consultas. O provedor PostgreSQL e todo SQL específico ficam na Infrastructure.

## Módulos

| Módulo | O que faz |
|---|---|
| **Identity** | Cadastro, login, refresh com rotação, logout, perfil, troca de senha |
| **Devices** | Registro de instalações do Desktop, chave própria por dispositivo, revogação e último acesso |
| **Ingestion** | Recebe lotes com validação, idempotência, integridade (SHA-256), versionamento de schema e cópia bruta no storage |
| **Sessions** | Sessões e voltas. Catálogo de simulador, pista e carro criado sob demanda a partir de códigos |
| **Telemetry** | Leitura das séries temporais por volta ou janela de tempo, com downsampling |
| **Analytics** | Dashboard (totais, atividade de 100 dias, recordes) e indicadores por sessão |
| **Comparison** | Alinha 2 a 4 voltas por distância (ou tempo normalizado) e calcula deltas por setor |
| **Subscriptions** | Plano e limites (Free/Pro, sem gateway de pagamento). Limite de dispositivos já aplicado |
| **Processing** | Worker: calcula `LapResults` e os agregados da sessão a partir da telemetria |

## Decisões principais

### Autenticação
- **Usuário web:** JWT de acesso (15 min, HMAC-SHA256) e refresh token opaco (30 dias). O refresh é guardado só como SHA-256 e rotacionado a cada uso.
- **Reuso de refresh token já rotacionado:** revoga a família inteira (detecção de roubo).
- **Grace period de 20 s** (`Auth:RefreshReuseGraceSeconds`): renovações paralelas legítimas, como várias abas ou chamadas simultâneas do BFF, não derrubam a sessão. O mesmo mecanismo existe no Auth0 e no Okta.
- **Troca de senha e logout** revogam os refresh tokens.
- **Dispositivo:** chave `sth_dev_<prefixo>_<segredo>`. O prefixo é público e serve para busca; o servidor guarda só o SHA-256 e compara em tempo constante. **O dono dos dados vem sempre da chave, nunca do payload.**
- **Senhas:** PBKDF2 (hasher do ASP.NET Core Identity) com rehash automático. O login de e-mail inexistente gasta tempo equivalente, para evitar enumeração de contas.

### Frontend e BFF
- Os tokens ficam em **cookies httpOnly** gravados pelos route handlers do Next (`/bff/*`). O JavaScript do navegador nunca vê tokens.
- O refresh cookie tem `SameSite=Strict` e `path=/bff`. Requisições que alteram dados exigem o cabeçalho `X-Requested-With` e um `Origin` do mesmo site (proteção contra CSRF).
- O `proxy.ts` (novo nome do middleware no Next 16) só faz o redirecionamento otimista para `/login`. A autorização real acontece na API a cada chamada.
- Com `cacheComponents` ativo, as páginas são shells estáticos e os dados carregam no cliente, com estados de carregamento, erro e vazio.

### Ingestão
1. A API valida estrutura e faixas e confere o SHA-256 opcional (`X-Content-SHA256`).
2. **Idempotência:** índice único em (dispositivo, `batchId`). Reenviar o mesmo lote devolve o recibo original com `duplicate=true`. Reutilizar o `batchId` com outro conteúdo retorna `409`. Uma corrida entre envios simultâneos é resolvida relendo o lote vencedor.
3. Tudo numa transação: sessão (upsert por `clientSessionId`), voltas, amostras via **COPY binário** para uma tabela temporária e depois `INSERT … ON CONFLICT DO NOTHING` (amostras sobrepostas não duplicam), e por fim o registro do lote. **Resposta de sucesso significa que os dados foram gravados.**
4. Depois do commit, o payload bruto (gzip) vai para o object storage. Isso é opcional e não bloqueia o recibo.
5. O Worker processa o lote de forma assíncrona.

### Processamento assíncrono
O próprio banco funciona como fila: o Worker reivindica lotes com `UPDATE … WHERE id IN (SELECT … FOR UPDATE SKIP LOCKED)`. Assim, várias réplicas funcionam sem broker. Falhas são tentadas de novo até 5 vezes, e lotes travados por mais de 10 minutos voltam para a fila. `POST /ingestion/batches/{id}/reprocess` reenfileira um lote. O processamento é idempotente.

### Observabilidade
- Logs JSON estruturados com `CorrelationId` em todas as entradas da requisição. O `X-Correlation-ID` é aceito ou gerado e devolvido na resposta e no ProblemDetails.
- Métricas via `System.Diagnostics.Metrics` (meter `SimTraceHub.Ingestion`): lotes aceitos, duplicados e rejeitados, e amostras inseridas. Podem ser lidas com `dotnet-counters`.
- Health checks: `/health/live` (processo) e `/health/ready` (banco).

### Segurança: resumo
Hash de senha · tokens com expiração · rotação e revogação de refresh · autorização por usuário em toda consulta (testada) · validação de payload e limite de tamanho descomprimido (proteção contra zip bomb) · rate limiting em autenticação (por IP) e ingestão (por dispositivo) · segredos só por variável de ambiente · ProblemDetails sem stack trace · tokens e senhas nunca vão para os logs · cabeçalhos de segurança no frontend · containers rodando sem root.

## Pendências e decisões em aberto

| Tema | Situação |
|---|---|
| Formato nativo de cada simulador | Fora do escopo: o Desktop converte para o contrato genérico v1. Novos canais entram em `extra` |
| Limites e preços dos planos | Valores provisórios em `PlanCatalog`. Só o limite de dispositivos é aplicado |
| Retenção por plano | Prevista (`TelemetryRetentionDays`). Falta um job de retenção por usuário (hoje há apenas compressão após 7 dias) |
| Comparação entre pilotos | Exige um modelo de compartilhamento (voltas públicas ou equipes). Hoje só compara as voltas do próprio usuário |
| Gateway de pagamento | Não implementado (por decisão) |
| Redis | Previsto no compose (profile `redis`), sem uso ainda. Candidato a cache do dashboard e a rate limit distribuído |
| Proxy reverso em produção | Usar o exemplo em `infrastructure/nginx`. Restringir `KnownProxies` do ForwardedHeaders aos IPs do proxy |
| Exportação de métricas | Adicionar um exportador OpenTelemetry/Prometheus quando houver stack de monitoramento |
| Coach IA, leaderboards, equipes | Ideias futuras, fora desta etapa |
| E-mail (verificação e recuperação de senha) | Não implementado. Precisa de um provedor de e-mail |
