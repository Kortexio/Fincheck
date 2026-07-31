# Fincheck PME

Plataforma SaaS multi-tenant de gestão financeira para PMEs (Clean Architecture, .NET 9, Blazor Server, AdminLTE 4).

## Como executar

```bash
dotnet restore
dotnet build
dotnet run --project src/Fincheck.Web --urls http://localhost:5188
```

Abra `http://localhost:5188`. Em Development, o seeder aplica migrações e cria dados demo.

### Docker (rede partilhada `network-local`)

O Fincheck **não altera** o `docker-compose` de `C:\Network\infra`. Sobe contentores extra (`fincheck`, `keycloak`) na rede `network-local` já usada por gateway, laravox, companybrain, etc.

```bash
# 1) Infra partilhada (Postgres em network-postgres)
cd C:\Network\infra
docker compose up -d

# 2) Fincheck na mesma rede (Keycloak no servidor por defeito via .env)
cd c:\Network\_work\FinCheck\Fincheck
cp .env.example .env   # preencher secrets
docker compose up --build -d

# Keycloak local opcional (offline):
# docker compose --profile local-keycloak up -d
```

| Serviço | URL |
|---------|-----|
| Fincheck | http://localhost:5300 |
| Keycloak (servidor) | https://keycloak.kortexio.io — realm `fincheck`, client `fincheck-web` |
| Keycloak local (profile) | http://localhost:8180 (`admin` / `admin`) |

**Backup:** Postgres remoto + volume Docker `fincheck_documents` (`App_Data/documents`) e `fincheck_data` (DP keys).

Se a rede tiver outro nome: `CM_DOCKER_NETWORK=<nome> docker compose up -d`.

O serviço `db-init` garante as bases `fincheck` e `keycloak` no Postgres partilhado quando usa o profile local-keycloak.

### Deploy automático (GitHub → Docker Desktop local)

Push para `main` (ou *Run workflow* manual) faz deploy neste PC via **self-hosted runner**.

1. **Docker Desktop** a correr e **network-infra** na rede `network-local` (ou o nome em `CM_DOCKER_NETWORK` no `.env`).
2. No GitHub: **Settings → Actions → Runners → New self-hosted runner → Windows** e copia o token.
3. No PowerShell (neste repositório):

```powershell
.\scripts\setup-github-runner.ps1 -Token "COLE_O_TOKEN_AQUI" -Start
```

4. Deixa a janela do runner aberta (sessão de utilizador — necessário para o Docker Desktop).
5. Faz push para `main` ou em **Actions → Deploy Docker Desktop → Run workflow**.

O workflow está em `.github/workflows/deploy-docker-desktop.yml`. App: http://localhost:5300.

### Testes

```bash
dotnet test
```

## Login demo

| Campo | Valor |
|-------|-------|
| Email | `demo@fincheck.local` |
| Password | `Demo!23456` |

## Secrets (não no git)

| Ambiente | Onde |
|----------|------|
| **Docker / deploy** | Ficheiro `.env` na raiz (gitignored). O workflow self-hosted copia `C:\Network\_work\FinCheck\Fincheck\.env`. Template: `.env.example`. |
| **`dotnet run` local** | `dotnet user-secrets` no projecto Web |

`appsettings.json` não deve conter passwords nem ApiKeys.

Configure user-secrets (`dotnet user-secrets set ... --project src/Fincheck.Web`):

| Chave | Descrição |
|-------|-----------|
| `ConnectionStrings:DefaultConnection` | PostgreSQL (produção/dev remoto) |
| `EnableBanking:ApplicationId` | Application ID Enable Banking |
| `EnableBanking:PrivateKeyPath` | Caminho para a chave privada JWT (PEM) |
| `EnableBanking:RedirectUri` | URI de callback OAuth (ex. `http://localhost:5188/banking/callback`) |
| `EnableBanking:WebhookSecret` | Segredo opcional para webhooks inbound |
| `EnableBanking:AspspName` / `AspspCountry` | ASPSP sandbox (ex. Model Bank / FI ou banco PT) |
| `EnableBanking:UseDemo` | `false` para usar o agregador real |
| `Email:DedicatedInboxDomain` | Domínio da caixa dedicada (`invoices+{schema}@dominio`) |
| `Mollie:ApiKey` | API key Mollie |
| `Mollie:WebhookUrl` | URL do webhook Mollie |
| `Mollie:WebhookSecret` | Segredo opcional partilhado; se definido, o webhook exige o header `X-Mollie-Signature` (ou query `signature`) igual a este valor. A Mollie não assina webhooks nativamente — isto é uma proteção simples anti-spoofing, não HMAC. |
| `Mollie:UseDemo` | `false` para pagamentos reais |
| `Email:Provider` | `imap` / `gmail` / `outlook` / `demo` |
| `Email:Username` | Utilizador IMAP/SMTP |
| `Email:Password` | Password / app password IMAP |
| `Email:SmtpHost` | Host SMTP |
| `Email:UseDemo` | `false` para email real |
| `Ai:BaseUrl` | URL OpenAI-compatible (Ollama `/v1`, vLLM, …) sem ContextMemory |
| `Ai:Model` | Nome do modelo (ex. `bonsai27b-server:latest`) |
| `Ai:UseDemo` | `false` para Insights/Categorizer via LLM |
| `Ai:TimeoutSeconds` | Timeout HTTP para a IA |

Providers externos ficam em modo demo por defeito (`Integrations:UseDemoProviders=true`). A IA é controlada à parte por `Ai:UseDemo`.

### ContextMemory

O chat financeiro e a memória de insights usam o gateway ContextMemory (padrão CompanyBrain):

```json
"ContextMemory": {
  "BaseUrl": "https://context.kortexio.io",
  "AppId": "fincheck",
  "ApiKey": "cm_live_…",
  "NumCtx": 32768
}
```

- Com `ApiKey` preenchida: chat via `POST /v1/chat/completions` + query à wiki do tenant; cada conversa tem `sessionId` em `localStorage`.
- Insights gravados na BD são também upsert à wiki (`sourceId=tenant-{tenantId}`).
- Sem `ApiKey`: chat continua em demo/LLM directo OpenAI-compatible (`Ai:*`).

Docker: `CONTEXT_MEMORY_BASE_URL`, `CONTEXT_MEMORY_APP_ID`, `CONTEXT_MEMORY_API_KEY`.

### Enable Banking (sandbox)

1. Crie uma aplicação em [Enable Banking](https://enablebanking.com/) e descarregue a chave privada JWT.
2. Configure secrets:

```bash
dotnet user-secrets set "EnableBanking:ApplicationId" "<app-id>" --project src/Fincheck.Web
dotnet user-secrets set "EnableBanking:PrivateKeyPath" "C:/secrets/enablebanking.pem" --project src/Fincheck.Web
dotnet user-secrets set "EnableBanking:RedirectUri" "http://localhost:5188/banking/callback" --project src/Fincheck.Web
dotnet user-secrets set "EnableBanking:UseDemo" "false" --project src/Fincheck.Web
dotnet user-secrets set "Integrations:UseDemoProviders" "false" --project src/Fincheck.Web
```

3. No painel Enable Banking, registe o redirect URI exatamente como acima.
4. Em **Contas bancárias** → ligar banco → após SCA o callback `/banking/callback` completa a sessão.
5. A `BankConnection.ExternalConnectionId` guarda o `session_id` (persiste após restart). Em **Consentimentos** pode sincronizar ou reconectar se o estado for `RequiresReauth`.
6. Webhook (opcional): `POST /api/webhooks/banking/{provider}` com `EnableBanking:WebhookSecret`.

### Inbox de faturas

Endereço por tenant: `invoices+{schema}@{Email:DedicatedInboxDomain}`. Configure IMAP real (`Email:UseDemo=false`, `Email:Provider=imap`) numa mailbox partilhada; o job de 5 min encaminha anexos PDF para o schema correspondente.

## Arquitetura

- **Fincheck.Domain** — entidades, value objects, regras puras
- **Fincheck.Application** — casos de uso (MediatR), ports, DTOs
- **Fincheck.Infrastructure** — EF Core + Identity, adapters (Enable Banking / demo, Ollama / demo IA, Mollie / demo, email), jobs em background
- **Fincheck.Web** — Blazor Server + AdminLTE 4 + Minimal APIs

### Multi-tenant

Isolamento primário por `TenantId`. Em PostgreSQL, o provisioning cria um schema por tenant (`CREATE SCHEMA` + `CREATE TABLE … LIKE public.*` para tabelas de negócio) e o `TenantSchemaInterceptor` define `search_path` para `{schema}, public`. Tabelas Identity / Tenants / Memberships permanecem em `public`.

## Módulos na UI

Dashboard · Contas bancárias · Transações · Cash flow · Categorias · Faturas/revisão · Contas a pagar · Insights IA · Alertas · Relatórios · Equipa · Plano e pagamento · Documentos · Definições (RGPD) · Admin tenants

**Nota sobre faturação:** o Fincheck cobra por **pagamento único** via Mollie (sem subscrição recorrente automática nem cobrança silenciosa). Quando o período pago termina e o tenant é suspenso, ações premium (sync bancário, chat financeiro IA) ficam bloqueadas até novo pagamento (ver `IPlanGate`).
