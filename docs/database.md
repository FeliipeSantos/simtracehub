# Banco de dados

PostgreSQL 17 com a extensão TimescaleDB. Nomes em `snake_case`. Todos os horários são `timestamp with time zone`, em UTC. As entidades principais usam **UUID v7** (ordenado no tempo, o que deixa os índices mais compactos que o UUID v4).

## Entidades

| Tabela | Finalidade | Chave / índices relevantes |
|---|---|---|
| `users` | Usuários | `normalized_email` único |
| `refresh_tokens` | Refresh tokens (só o hash) | `token_hash` único, `family_id`, (`user_id`, `revoked_at`) |
| `subscriptions` | Plano do usuário | `user_id` único |
| `devices` | Instalações do Desktop | `key_prefix` único, (`user_id`, `status`) |
| `simulators` | Catálogo | `code` único |
| `tracks` | Catálogo por simulador | (`simulator_id`, `code`) único |
| `cars` | Catálogo por simulador | (`simulator_id`, `code`) único |
| `sessions` | Sessões | (`device_id`, `client_session_id`) único, (`user_id`, `started_at`) |
| `laps` | Voltas | (`session_id`, `lap_number`) único, (`user_id`, `is_valid`, `lap_time_ms`) |
| `lap_results` | Indicadores consolidados por volta | `lap_id` único |
| `telemetry_samples` | Amostras (**hypertable**) | PK (`session_id`, `time`), (`session_id`, `lap_number`, `time`) |
| `ingestion_batches` | Recibos dos lotes | (`device_id`, `client_batch_id`) único, (`status`, `received_at`) |

As chaves estrangeiras usam cascade a partir de `users` e `sessions`, e restrict nos catálogos. Os campos de auditoria `created_at`/`updated_at` são preenchidos automaticamente no `SaveChanges`.

## Isolamento por usuário

Toda tabela com dados do usuário tem `user_id`, e todas as consultas dos serviços filtram por ele, com testes de integração cobrindo isso. A telemetria não tem `user_id`: é acessada apenas depois de validar que a sessão pertence ao usuário. Um recurso de outro usuário responde `404`, sem revelar que ele existe.

## Telemetria (TimescaleDB)

- `telemetry_samples` é uma hypertable particionada por `time`, em chunks de 1 dia (`create_hypertable … by_range('time', INTERVAL '1 day')`).
- A chave é (`session_id`, `time`) e não um UUID, porque hypertables exigem a coluna de tempo em todo índice único, e um UUID por amostra somaria 16 bytes à maior tabela do sistema.
- Os canais principais são colunas `real`/`smallint`, todas opcionais. Canais adicionais ficam em `extra jsonb`, então novos canais não exigem migration.
- **Compressão** nativa para chunks com mais de 7 dias, segmentada por `session_id` e ordenada por `time`.
- A gravação usa COPY binário em uma tabela temporária, seguido de `INSERT … ON CONFLICT DO NOTHING`.
- Arquivos binários grandes **não** vão para o banco: o payload bruto de cada lote vai para o object storage (`raw/{userId}/{yyyy}/{MM}/{dd}/{batchId}.json.gz`).

## Migrations

- Ficam em `backend/SimTraceHub.Infrastructure/Persistence/Migrations`. A migration `InitialCreate` inclui o SQL do TimescaleDB (hypertable e política de compressão).
- Histórico em `__ef_migrations_history`.
- Para criar e aplicar, veja [development.md](development.md#migrations).
