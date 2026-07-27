# Fincheck PME

Plataforma SaaS multi-tenant de gestão financeira para PMEs (Clean Architecture, .NET 9, Blazor Server, AdminLTE 4).

## Como executar

```bash
dotnet run --project src/Fincheck.Web --urls http://localhost:5188
```

Abra `http://localhost:5188`. Em Development, o seeder aplica migrações e cria dados demo.

## Login demo

| Campo | Valor |
|-------|-------|
| Email | `demo@fincheck.local` |
| Password | `Demo!23456` |

## Arquitetura

- **Fincheck.Domain** — entidades, value objects, regras puras
- **Fincheck.Application** — casos de uso (MediatR), ports, DTOs
- **Fincheck.Infrastructure** — EF Core + Identity, adapters (Enable Banking / demo, Ollama / demo IA, Mollie / demo, email), jobs em background
- **Fincheck.Web** — Blazor Server + AdminLTE 4 + Minimal APIs

Providers externos em modo demo por defeito (`Integrations:UseDemoProviders=true`).

## Módulos na UI

Dashboard · Contas bancárias · Transações · Cash flow · Categorias · Faturas/revisão · Contas a pagar · Insights IA · Alertas · Relatórios · Equipa · Subscrição · Documentos · Admin tenants
