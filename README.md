# SimTraceHub Cloud

Plataforma de telemetria e análise de desempenho para sim racing. Recebe dados do **SimTraceHub Agent** (app para Windows instalado no PC do jogo, em [`agent/`](agent/README.md)), armazena, processa e apresenta sessões, voltas, indicadores e comparações.

> Repositório privado. Não publique o código-fonte.

## Stack

| Camada | Tecnologia |
|---|---|
| Frontend | Next.js 16 (App Router), React 19, TypeScript, Tailwind CSS 4 |
| Backend | .NET 10, ASP.NET Core Web API, EF Core 10, OpenAPI + Swagger UI |
| Banco | PostgreSQL 17 + TimescaleDB (hypertable para telemetria) |
| Arquivos | Interface S3 (Amazon S3 / Cloudflare R2); disco local em desenvolvimento |
| Infra | Docker Compose, Redis opcional (profile `redis`), Nginx de exemplo |

## Início rápido

Pré-requisito: Docker Desktop. O SDK do .NET e o Node só são necessários para desenvolver fora dos containers.

```bash
cp .env.example .env        # troque POSTGRES_PASSWORD e JWT_SIGNING_KEY
docker compose up -d --build
```

| Serviço | URL |
|---|---|
| Web | http://localhost:3000 |
| API | http://localhost:5080 |
| Swagger UI (só em Development) | http://localhost:5080/swagger |
| OpenAPI JSON | http://localhost:5080/openapi/v1.json |
| Health | http://localhost:5080/health/ready |

As migrations são aplicadas na subida da API quando `DB_MIGRATE_ON_STARTUP=true` (padrão em desenvolvimento).

## Testes

```bash
docker compose --profile test run --rm backend-tests      # unitários + integração (banco descartável)
python infrastructure/scripts/smoke_test.py               # ponta a ponta contra a stack em execução
cd frontend && npm run lint && npx tsc --noEmit && npm run build
```

Para ter dados de teste na interface (sintéticos e identificados como `smoke-test`/`test-oval`), registre um dispositivo em **Dispositivos** e rode:

```bash
python infrastructure/scripts/send_test_batches.py --key <chave-do-dispositivo>
```

## Estrutura

```text
backend/
  SimTraceHub.Domain/          entidades e regras de negócio (sem dependências)
  SimTraceHub.Application/     casos de uso por módulo (Identity, Devices, Ingestion, Sessions,
                               Telemetry, Analytics, Comparison, Subscriptions, Processing)
  SimTraceHub.Infrastructure/  EF Core/Npgsql, migrations, COPY em massa, JWT, PBKDF2, S3
  SimTraceHub.Api/             controllers /api/v1, autenticação, rate limit, OpenAPI
  SimTraceHub.Worker/          processamento assíncrono dos lotes
  tests/SimTraceHub.Tests/     testes unitários e de integração
frontend/                      Next.js (páginas públicas, login e área logada + BFF)
agent/                         SimTraceHub Agent (Windows): leitores dos jogos, fila offline, instalador
infrastructure/                nginx de exemplo e scripts
docs/                          arquitetura, banco, API e desenvolvimento
_reference/                    material de referência local (ignorado pelo git)
```

## Documentação

- [Arquitetura](docs/architecture.md): módulos, decisões e pendências
- [Banco de dados](docs/database.md): modelo, índices, TimescaleDB
- [API](docs/api.md): endpoints, autenticação e contrato de telemetria v1
- [Desenvolvimento](docs/development.md): ambiente, migrations, testes e resultados

## Licença

[GNU AGPL v3](LICENSE). Avisos e material de terceiros em [NOTICE.md](NOTICE.md). Quem hospeda uma versão modificada precisa oferecer o código-fonte dela aos usuários: defina `SOURCE_CODE_URL` no `.env`.
