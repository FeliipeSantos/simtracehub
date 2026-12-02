# API v1

Base: `/api/v1`. A documentação interativa fica em `/swagger` e o OpenAPI em `/openapi/v1.json`, **apenas em Development** (ou com `OpenApi__Enabled=true`). Em produção, só os endpoints do agent ficam expostos (veja `docs/architecture.md`).

## Autenticação

| Cliente | Como |
|---|---|
| Usuário (web) | `Authorization: Bearer <accessToken>` (JWT, 15 min), renovado via `/auth/refresh` |
| SimTraceHub Desktop | `Authorization: Device <deviceKey>` (ou `X-Device-Key`). Opcional: `X-App-Version` |

Um token de usuário não envia telemetria, e uma chave de dispositivo não lê a API web.

## Erros

Todos os erros seguem o RFC 7807 (`application/problem+json`), com `code` e `correlationId`:

```json
{ "status": 400, "title": "Validation failed", "code": "validation_failed",
  "errors": { "samples[12]": ["throttle out of range (0..1)."] }, "correlationId": "4f0c…" }
```

| Status | Quando |
|---|---|
| 400 | Validação, JSON inválido, schema não suportado ou hash divergente |
| 401 | Credencial ausente, inválida ou revogada |
| 403 | Regra de plano (`device_limit_reached`) |
| 404 | Recurso inexistente **ou de outro usuário** |
| 409 | `email_taken`, `batch_id_reused` |
| 429 | Rate limit |

## Endpoints

### Identity
| Método | Rota | Auth | Descrição |
|---|---|---|---|
| POST | `/auth/register` | — | Cria a conta (plano Free; `country` é opcional) e retorna os tokens |
| POST | `/auth/login` | — | Retorna access e refresh token |
| POST | `/auth/refresh` | — | Rotaciona o refresh token |
| POST | `/auth/logout` | — | Revoga a família do refresh token |
| GET | `/analytics/progress/combos` | Usuário | Pistas e carros com voltas cronometradas, os mais pilotados primeiro |
| GET | `/analytics/progress?track=&car=` | Usuário | Evolução numa pista com um carro: uma linha por sessão (melhor volta, ritmo, consistência, volta ideal, setores, recorde) |
| GET/PATCH | `/users/me` | Usuário | Perfil e preferências (`displayName`, `units`, `timeZone`, `accentColor`: green, blue, indigo, purple, pink, red, orange ou yellow) |
| POST | `/users/me/password` | Usuário | Troca a senha e revoga as sessões |
| GET | `/subscriptions/me` | Usuário | Plano, limites e uso |

### Dispositivos
| Método | Rota | Auth | Descrição |
|---|---|---|---|
| POST | `/devices/register` | Usuário | Cria o dispositivo e retorna `deviceKey` **uma única vez** |
| GET | `/devices` | Usuário | Lista |
| GET | `/devices/{id}` | Usuário | Detalhe |
| POST | `/devices/{id}/revoke` | Usuário | Revoga imediatamente |

### Sessões, voltas e telemetria
| Método | Rota | Auth | Descrição |
|---|---|---|---|
| GET | `/sessions?page&pageSize&simulator&track&car&from&to` | Usuário | Lista paginada |
| GET | `/sessions/{id}` | Usuário | Sessão com voltas |
| POST | `/sessions` | Dispositivo | Abre a sessão (idempotente por `clientSessionId`) |
| GET | `/sessions/{id}/laps` | Usuário | Voltas |
| GET | `/sessions/{id}/telemetry?lap=&channels=&maxPoints=` | Usuário | Séries. Sem `lap`, exige uma janela `from`/`to` de no máximo 30 min |
| GET | `/laps?page&track&car&validOnly` | Usuário | Histórico de voltas |
| GET | `/laps/{id}` | Usuário | Volta com a sessão |

Canais disponíveis: `distance, speed, throttle, brake, rpm, gear, steering, posX, posY, posZ, tyreTempFL, tyreTempFR, tyreTempRL, tyreTempRR`.

### Ingestão
| Método | Rota | Auth | Descrição |
|---|---|---|---|
| POST | `/ingestion/batches` | Dispositivo | Recebe um lote: `201` novo, `200` duplicado (`duplicate=true`) |
| GET | `/ingestion/batches/{batchId}` | Usuário ou dispositivo | Status: `persisted` → `processing` → `processed` \| `failed` |
| POST | `/ingestion/batches/{batchId}/reprocess` | Usuário | Reenfileira o pós-processamento |

### Analytics e comparação
| Método | Rota | Auth | Descrição |
|---|---|---|---|
| GET | `/analytics/dashboard` | Usuário | Totais, hoje, atividade de 100 dias, sessões recentes, recordes |
| GET | `/analytics/sessions/{id}` | Usuário | Melhor volta, média, consistência (desvio padrão), volta ideal, setores, deltas, pedais |
| GET | `/comparison/laps?lapIds=a,b[,c,d]&channels=&points=` | Usuário | 2 a 4 voltas alinhadas por distância (ou tempo normalizado) e deltas por setor |

## Contrato de telemetria v1

`POST /api/v1/ingestion/batches`. Corpo JSON, opcionalmente com `Content-Encoding: gzip`.

Cabeçalhos recomendados:
- `X-Content-SHA256`: hash hex do JSON **descomprimido**. Se não bater, a API responde `400` e o cliente deve reenviar.
- `X-App-Version`.

```json
{
  "batchId": "7c0d9a5e-0f7b-4a3e-9b52-1f3e8f1d2c11",
  "schemaVersion": 1,
  "session": {
    "clientSessionId": "rig1-2026-11-26T18:20:00Z",
    "simulator": "codigo-do-simulador",
    "track": "codigo-da-pista",
    "car": "codigo-do-carro",
    "sessionType": "practice",
    "startedAt": "2026-11-26T18:20:00Z"
  },
  "laps": [
    { "lapNumber": 3, "lapTimeMs": 92345, "isValid": true, "startedAt": "2026-11-26T18:24:10Z",
      "sectorTimesMs": [30100, 31020, 31225] }
  ],
  "samples": [
    { "t": "2026-11-26T18:24:10.016Z", "lap": 3, "distance": 12.4, "speed": 212.5,
      "throttle": 1.0, "brake": 0.0, "rpm": 7820, "gear": 5, "steering": -2.1,
      "posX": 102.3, "posY": 4.1, "posZ": -88.0,
      "tyreTemp": { "fl": 82.1, "fr": 83.0, "rl": 79.4, "rr": 80.2 },
      "extra": { "fuel": 41.2 } }
  ],
  "sessionCompleted": false
}
```

Regras:

| Campo | Regra |
|---|---|
| `batchId` | Gerado pelo cliente e **reutilizado em todos os retries**. Dois envios com o mesmo `batchId` e conteúdos diferentes geram `409` |
| `schemaVersion` | Obrigatório. Versões não suportadas recebem `400` com a lista das suportadas. Uma versão nova (v2) terá contrato e parser próprios, e a v1 continua aceita |
| Códigos de catálogo | Minúsculos, até 64 caracteres, definidos pelo Desktop. O nome de exibição pode ser curado depois |
| Faixas | `throttle`/`brake` 0..1 · `gear` -1..15 · `speed` 0..1000 km/h · `t` até 10 min no futuro |
| Limites | 20 000 amostras e 500 voltas por lote · 16 MB descomprimido · até 32 canais em `extra` |
| Canais extras | Nomes usados pelo agent: `gLat`, `gLong` (g, sinal do jogo), `yaw` (rad/s), `abs`, `tc` (0..1), `wheelFL…RR`, `brakeTempFL…RR` (°C), `tyrePressFL…RR` (psi), `tyreWearFL…RR` (% gasto), `fuel` (L), `fuelKg` (F1). Temperaturas, pressões, desgaste e combustível vão a cada 200 ms |
| Voltas parciais | `laps` pode ser parcial: valores `null` não sobrescrevem o que já se sabe |
| `laps[].kind` | Opcional: `pace`, `out`, `in`, `pit`, `start` ou `caution`. Ausente quando o jogo não informa o suficiente. Só voltas `pace` ou sem tipo entram na consistência |
| Sobreposição | Amostras com a mesma (`sessão`, `t`) de lotes diferentes são ignoradas, sem duplicar |
| Retry | Para `5xx`, `429` e erro de rede, reenviar o **mesmo** lote. `400` e `409` não devem ser reenviados sem correção |

Recibo:

```json
{ "batchId": "7c0d…", "status": "persisted", "sessionId": "01a2…", "samplesReceived": 1200,
  "samplesInserted": 1200, "lapsReceived": 1, "duplicate": false, "receivedAt": "…", "processedAt": null, "lastError": null }
```

O Desktop deve marcar o lote como sincronizado ao receber `201` ou `200`.
