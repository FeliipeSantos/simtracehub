# Desenvolvimento

## Ferramentas

| Ferramenta | Versão usada | Necessária para |
|---|---|---|
| Docker Desktop / Compose | 29.9 / v5.7 | Tudo (o caminho principal) |
| .NET SDK | 10.0 (imagem `mcr.microsoft.com/dotnet/sdk:10.0`) | Só para rodar o backend fora do Docker: `winget install Microsoft.DotNet.SDK.10` |
| Node.js | 24 (imagem) / 26 (local) | Desenvolver o frontend com hot reload |
| Python 3 | 3.12 | Scripts de smoke test e de dados de teste (só biblioteca padrão) |

## Stack completa

```bash
cp .env.example .env          # defina POSTGRES_PASSWORD e JWT_SIGNING_KEY (openssl rand -base64 48)
docker compose up -d --build
docker compose logs -f api worker
docker compose --profile redis up -d   # opcional
```

## Frontend com hot reload

Com a API rodando no compose:

```bash
cd frontend
npm install
API_BASE_URL=http://localhost:5080 npm run dev     # PowerShell: $env:API_BASE_URL="http://localhost:5080"; npm run dev
```

## Migrations

Gerar uma nova migration (sem SDK local, usando o container):

```bash
cd backend
docker run --rm -v "$PWD:/src" -v simtracehub-nuget:/root/.nuget/packages -w /work mcr.microsoft.com/dotnet/sdk:10.0 sh -c '
  cp -r /src/. /work/ && dotnet tool install -g dotnet-ef --version "10.*" && export PATH="$PATH:/root/.dotnet/tools" &&
  dotnet restore SimTraceHub.sln &&
  dotnet ef migrations add <Nome> --project SimTraceHub.Infrastructure --startup-project SimTraceHub.Infrastructure --output-dir Persistence/Migrations &&
  cp SimTraceHub.Infrastructure/Persistence/Migrations/* /src/SimTraceHub.Infrastructure/Persistence/Migrations/'
```

Com o SDK local: `dotnet ef migrations add <Nome> --project SimTraceHub.Infrastructure --startup-project SimTraceHub.Infrastructure --output-dir Persistence/Migrations`.

Aplicar:
- **Desenvolvimento:** automático na subida da API (`DB_MIGRATE_ON_STARTUP=true`).
- **Produção:** deixe `DB_MIGRATE_ON_STARTUP=false` e aplique num passo de deploy. Duas opções: `dotnet ef database update` com `ConnectionStrings__Default`, ou um script idempotente gerado por `dotnet ef migrations script --idempotent`.

> Mudanças no TimescaleDB (hypertables, políticas) entram nas migrations via `migrationBuilder.Sql(...)`.

## Testes

```bash
docker compose --profile test run --rm backend-tests
```

O comando cria um banco descartável `sth_test_*` no serviço `db`, aplica as migrations, roda os testes e apaga o banco no fim. Sem `TEST_DB_ADMIN_CONNECTION`, os testes de integração são pulados e só os unitários rodam.

Smoke test ponta a ponta contra a stack em execução:

```bash
python infrastructure/scripts/smoke_test.py --api http://localhost:5080
```

Frontend:

```bash
cd frontend && npm run lint && npx tsc --noEmit && npm run build
```

## Resultados (26/11/2026)

| Etapa | Verificação | Resultado |
|---|---|---|
| 1. Fundação | `docker compose up -d --build`: db, api, worker e frontend saudáveis. Hypertable e compressão ativas | ✅ |
| 2. Backend | Build da solução no .NET 10. Migration `InitialCreate` aplicada | ✅ |
| 3. Ingestão | Smoke test: 18 verificações (gzip, SHA-256, idempotência, 409, worker, analytics, comparação, isolamento, revogação) | ✅ |
| 4. Frontend | `tsc`, `eslint` e `next build` sem erros. Fluxo manual: cadastro, dispositivo, envio de lotes de teste, dashboard, sessão, comparação, logout e proteção de rotas | ✅ |
| 5. Qualidade | `dotnet test`: **46/46** (24 unitários + 22 integração) | ✅ |

Os testes de integração cobrem:
- autenticação: cadastro, login, e-mail duplicado, senha fraca, credencial errada;
- refresh: rotação e reuso revogando a família;
- logout e troca de senha revogando tokens;
- credencial errada por tipo de endpoint;
- limite de dispositivos do plano e revogação;
- persistência e processamento de lotes;
- idempotência sequencial e com 6 envios concorrentes;
- `batchId` reutilizado com outro conteúdo;
- amostras sobrepostas;
- payloads inválidos (hash, JSON, schema, faixas);
- isolamento completo entre dois usuários.
