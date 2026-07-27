# Fincheck PME

Plataforma SaaS multi-tenant de gestão financeira para PMEs (Clean Architecture, .NET 9, Blazor Server, AdminLTE 4).

## Como executar

```bash
dotnet restore
dotnet build
dotnet run --project src/Fincheck.Web --urls http://localhost:5188
```

Abra `http://localhost:5188`. Em Development, o seeder aplica migrações e cria dados demo.

### Testes

```bash
dotnet test
```

## Login demo

| Campo | Valor |
|-------|-------|
| Email | `demo@fincheck.local` |
| Password | `Demo!23456` |

## User Secrets (chaves)

Configure secrets no projeto Web (`dotnet user-secrets set ... --project src/Fincheck.Web`):

| Chave | Descrição |
|-------|-----------|
| `ConnectionStrings:DefaultConnection` | PostgreSQL (produção/dev remoto) |
| `EnableBanking:ApplicationId` | Application ID Enable Banking |
| `EnableBanking:PrivateKeyPath` | Caminho para a chave privada JWT |
| `EnableBanking:RedirectUri` | URI de callback OAuth |
| `EnableBanking:UseDemo` | `false` para usar o agregador real |
| `Mollie:ApiKey` | API key Mollie |
| `Mollie:WebhookUrl` | URL do webhook Mollie |
| `Mollie:UseDemo` | `false` para pagamentos reais |
| `Email:Provider` | `imap` / `gmail` / `outlook` / `demo` |
| `Email:Username` | Utilizador IMAP/SMTP |
| `Email:Password` | Password / app password IMAP |
| `Email:SmtpHost` | Host SMTP |
| `Email:UseDemo` | `false` para email real |
| `Ai:BaseUrl` | URL do servidor Ollama |
| `Ai:Model` | Nome do modelo (ex. `bonsai27b-server:latest`) |
| `Ai:UseDemo` | `false` para Insights/Categorizer via Ollama |
| `Ai:TimeoutSeconds` | Timeout HTTP para a IA |

Providers externos ficam em modo demo por defeito (`Integrations:UseDemoProviders=true`). A IA é controlada à parte por `Ai:UseDemo`.

## Arquitetura

- **Fincheck.Domain** — entidades, value objects, regras puras
- **Fincheck.Application** — casos de uso (MediatR), ports, DTOs
- **Fincheck.Infrastructure** — EF Core + Identity, adapters (Enable Banking / demo, Ollama / demo IA, Mollie / demo, email), jobs em background
- **Fincheck.Web** — Blazor Server + AdminLTE 4 + Minimal APIs

### Multi-tenant

Isolamento primário por `TenantId`. Em PostgreSQL, o provisioning cria um schema por tenant (`CREATE SCHEMA` + `CREATE TABLE … LIKE public.*` para tabelas de negócio) e o `TenantSchemaInterceptor` define `search_path` para `{schema}, public`. Tabelas Identity / Tenants / Memberships permanecem em `public`.

## Módulos na UI

Dashboard · Contas bancárias · Transações · Cash flow · Categorias · Faturas/revisão · Contas a pagar · Insights IA · Alertas · Relatórios · Equipa · Subscrição · Documentos · Definições (RGPD) · Admin tenants
