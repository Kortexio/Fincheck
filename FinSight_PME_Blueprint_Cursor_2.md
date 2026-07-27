# Fincheck PME — Blueprint de Engenharia para Cursor IA

> **Objetivo deste documento:** servir como instrução mestre para o Cursor IA construir a plataforma Fincheck PME (MVP) em .NET 9, aplicando **Clean Architecture**, **princípios SOLID** e **Clean Code** de forma consistente. Copie secções deste ficheiro para o contexto do Cursor (ou use como `.cursorrules` + prompts de sprint).
>
> **Stack alvo:** .NET 9 · Blazor Server · PostgreSQL 16 + pgvector · Ollama/DeepSeek-R1 (servidor GPU dedicado, UE) · Enable Banking (Open Banking EU, a validar cobertura — ver §4B) · Pluggy (Open Finance BR, a rever) · Mollie (pagamentos, UE)
>
> **Identidade & autorização:** ASP.NET Core Identity (auth embebida no MVP) → Keycloak (serviço diferido, quando um cliente exigir SSO) · Cedar (motor de políticas, embebido) · audit log versionado
>
> **Filosofia de dependências:** núcleo do produto construído de raiz · fundação sensível via biblioteca open-source **embebida** (dentro do processo .NET) · serviços separados **diferidos** até serem exigidos. Nenhuma dependência SaaS de terceiros — soberania de dados é parte do produto.

---

## 0. Regras de ouro (colar em `.cursorrules`)

```
Estás a construir o Fincheck PME, uma plataforma SaaS multi-tenant de gestão
financeira para PMEs (EU + BR) em .NET 9.

ARQUITETURA
- Clean Architecture com 4 camadas: Domain, Application, Infrastructure, Presentation.
- Dependências apontam sempre para dentro. Domain não conhece ninguém.
- Application define interfaces (ports); Infrastructure implementa (adapters).
- Nunca referenciar EF Core, HttpClient, o scheduler ou o gateway de pagamentos em Domain ou Application.

SOLID
- SRP: uma classe, uma razão para mudar. Handlers fazem uma coisa.
- OCP: novos formatos de fatura / bancos entram por nova implementação, não por if/switch.
- LSP: implementações de uma interface são substituíveis sem quebrar o chamador.
- ISP: interfaces pequenas e focadas (IEmailConnector, não IEverything).
- DIP: depende de abstrações. Injeção via construtor sempre.

CLEAN CODE
- Nomes revelam intenção. Sem abreviaturas obscuras.
- Métodos curtos (<20 linhas), um nível de abstração por método.
- Sem números mágicos: usar constantes / options.
- Falhas explícitas: Result<T> para erros de domínio esperados; exceções só para o inesperado.
- Nada de comentários a explicar código mau — reescrever o código.

MULTI-TENANT
- TODA a query filtra por TenantId. Nunca confiar no cliente para o TenantId.
- TenantId resolvido do contexto autenticado (ITenantContext), injetado no pipeline.

IDENTIDADE & AUTORIZAÇÃO
- Separar Account (o humano, identidade global) de Membership (esse humano num tenant, com um Role).
- O Domain NUNCA guarda passwords/credenciais. Só uma referência externa (ExternalUserId).
- Autenticação atrás de ports (ICurrentUser). No MVP o adapter é ASP.NET Core Identity; trocável por Keycloak sem tocar em Application/Domain.
- Autorização decidida por um motor de políticas (Cedar) atrás da port IAuthorizationService. Um único PEP: um behavior no pipeline MediatR. Handlers declaram a ação, nunca contêm a regra.
- O código verifica PERMISSÕES (enum fixo em código), nunca nomes de roles. Roles são conjuntos configuráveis de permissões, guardados como dados por tenant.
- Toda alteração de acesso (grant/revoke) emite evento de auditoria imutável, com actor, alvo, permissão, motivo e timestamp.

IA REMOTA (dependência de rede falível)
- A IA corre noutro servidor. O adapter de IA é sempre um cliente HTTP; endereço em configuração externa, NUNCA hardcoded.
- Tratar timeout e falha de ligação como cenários esperados, não excecionais.
- O pipeline documental processa a IA sempre de forma assíncrona, com retry e backoff — mesmo que em desenvolvimento a IA esteja local e responda sempre.

DEPENDÊNCIAS
- Núcleo do produto (pipeline documental, cash flow, previsões, scheduler, schema) = construído de raiz.
- Fundação sensível (auth, motor de políticas, OCR) = biblioteca open-source, NUNCA reimplementada à mão.
- Preferir bibliotecas embebidas (dentro do processo) a serviços separados. Diferir serviços separados até serem exigidos.

TESTES
- Todo o caso de uso (Application) tem testes unitários com mocks das ports.
- Domain testado sem infraestrutura.
- xUnit + FluentAssertions + NSubstitute.

Responde sempre em português (PT-PT). Código e nomes de símbolos em inglês.
```

---

## 1. Estrutura de solução

```
Fincheck.sln
│
├── src/
│   ├── Fincheck.Domain/                  ← Entidades, Value Objects, regras puras
│   ├── Fincheck.Application/             ← Casos de uso, ports (interfaces), DTOs
│   ├── Fincheck.Infrastructure/         ← EF Core, adapters externos, jobs (scheduler próprio)
│   ├── Fincheck.Web/                     ← Blazor Server + API endpoints
│   └── Fincheck.Shared/                  ← Result<T>, primitives, guards (sem deps)
│
└── tests/
    ├── Fincheck.Domain.Tests/
    ├── Fincheck.Application.Tests/
    └── Fincheck.Integration.Tests/
```

**Regra de referências entre projetos (o Cursor deve respeitar):**

| Projeto | Pode referenciar |
|---|---|
| Domain | Shared |
| Application | Domain, Shared |
| Infrastructure | Application, Domain, Shared |
| Web | Application, Infrastructure, Shared |

Se o Cursor tentar referenciar Infrastructure a partir de Application, **está errado** — rejeitar.

---

## 1B. Catálogo de features (o *quê*, mapeado ao *como*)

Esta secção torna o blueprint auto-contido: as features do produto, por área funcional, com **Prioridade** (Alta/Média/Baixa) e **Fase** (MVP / V2 / V3), e — o que um catálogo de features normalmente não tem — a **materialização na arquitetura**: que ports, entidades e casos de uso implementam cada bloco. Legenda de fase: **MVP** = 0–4 meses; **V2** = 4–9 meses; **V3** = 9–18 meses.

### Visão do produto (contexto para o Cursor)

Fincheck PME é um "CFO digital" para PMEs (EU + BR): agrega contas bancárias via Open Banking, ingere faturas por email, e usa IA local (DeepSeek-R1) para gerar cash flow, previsões e insights em linguagem natural. Diferenciadores: IA na UE (dados não saem para os EUA), cobertura dual EU+BR, pipeline documental integrado no cash flow, preço acessível (€29 Starter / €79 Growth / €149 Pro).

### 4.1 Integração Open Banking & Agregação Bancária
*Núcleo do produto. Materializa-se em: port `IBankAggregator` (§4B, Enable Banking), entidades `BankAccount`/`BankTransaction`, sync via scheduler próprio.*

| Feature | Descrição | Prio | Fase |
|---|---|---|---|
| Conexão de contas | Ligação segura via OAuth2 + SCA. Zero armazenamento de credenciais | Alta | MVP |
| Multi-banco | Múltiplos bancos por PME (CGD + Novo Banco + PayPal…) | Alta | MVP |
| Sincronização automática | Saldos e transações atualizados de hora a hora em background | Alta | MVP |
| Dashboard de saldos | Visão consolidada em tempo real, multi-moeda (EUR + BRL) | Alta | MVP |
| Histórico de transações | Listagem pesquisável, filtros (data, valor, banco, categoria) | Alta | MVP |
| Reconexão de contas | Gestão de tokens expirados + re-autorização simplificada (ver §consentimento) | Alta | MVP |
| Gestão de consentimentos | Painel para ver/revogar consentimentos por banco | Média | V2 |
| Importação manual CSV | Upload de extratos como fallback para bancos não cobertos | Média | V2 |
| Suporte multi-moeda | Conversão EUR/BRL com câmbio diário | Média | V2 |
| Webhooks bancários | Notificações em tempo real de novas transações (onde suportado) | Baixa | V3 |

### 4.2 Gestão de Cash Flow
*A funcionalidade mais crítica. Materializa-se em: casos de uso de projeção, entidade `CashFlowForecast`, `IAiInsightGenerator` para as previsões.*

| Feature | Descrição | Prio | Fase |
|---|---|---|---|
| Saldo operacional em tempo real | Disponível total vs. compromissos conhecidos (7 dias) | Alta | MVP |
| Runway de cash | Quantos dias a empresa aguenta ao ritmo atual de despesas | Alta | MVP |
| Previsão 30 dias (IA) | Projeção com base em padrões históricos | Alta | MVP |
| Previsão 60/90 dias (IA) | Horizontes mais longos com intervalos de confiança | Alta | V2 |
| Entradas vs. Saídas | Gráfico semanal/mensal de fluxos | Alta | MVP |
| Sazonalidade detetada (IA) | Padrões sazonais automáticos (ex: pico em dezembro) | Média | V2 |
| Cenários what-if | Simular impacto de nova despesa/receita no cash flow | Média | V2 |
| Alertas de saldo mínimo | Notificação quando o saldo cai abaixo de um limiar | Alta | MVP |
| Exportação de relatórios | Cash flow em PDF/Excel por período | Média | V2 |

### 4.3 Categorização de Transações
*Materializa-se em: `ICategorizer` (DeepSeek), entidade `Category` (hierárquica), casos de uso de revisão e regras. Aprendizagem por feedback afina o prompting.*

| Feature | Descrição | Prio | Fase |
|---|---|---|---|
| Categorização automática (IA) | Classificação (Fornecedores, Salários, Marketing…) via DeepSeek | Alta | MVP |
| Categorias personalizadas | Criar, renomear, reorganizar categorias próprias | Alta | MVP |
| Regras de categorização | Regras por descrição, valor ou conta de origem | Média | V2 |
| Categorização em lote | Reclassificar múltiplas transações de uma vez | Média | V2 |
| Subcategorias | Hierarquia (Marketing > Google Ads, Marketing > LinkedIn) | Baixa | V3 |
| Revisão manual | Confirmar/corrigir sugestões da IA | Alta | MVP |
| Aprendizagem por feedback | Modelo melhora com as correções do utilizador | Média | V2 |

### 4.4 Análise e Insights com IA (DeepSeek R1)
*O diferenciador central. Materializa-se em: `IAiInsightGenerator`, entidade `AiInsight`, jobs assíncronos com retry (IA remota, §5C).*

| Feature | Descrição | Prio | Fase |
|---|---|---|---|
| Briefing financeiro semanal | Resumo em linguagem natural do desempenho da semana | Alta | MVP |
| Deteção de anomalias | Alerta de transação fora do padrão habitual | Alta | MVP |
| Análise de despesas (IA) | Maiores centros de custo e tendências | Alta | MVP |
| Recomendações de ação | "Tens €12k parado — considera conta remunerada" | Alta | V2 |
| Deteção de pagamentos recorrentes | Subscrições, rendas, custos fixos automáticos | Média | MVP |
| Risco de insolvência (IA) | Score de risco de tesouraria por tendências e projeções | Alta | V2 |
| Análise de clientes (IA) | Clientes que pagam tarde ou têm volume irregular | Média | V2 |
| Comparação de períodos | Mês-a-mês e ano-a-ano com explicação das variações | Alta | V2 |
| Chat financeiro (IA) | "Quanto gastei em software este mês?" | Média | V2 |
| Benchmarking sectorial | Comparação anónima com empresas similares (requer massa crítica) | Baixa | V3 |

### 4.5 Alertas e Notificações
*Materializa-se em: entidade `AlertRule` (limiares configuráveis pelo utilizador), casos de uso disparados pelo scheduler e por eventos de domínio.*

| Feature | Descrição | Prio | Fase |
|---|---|---|---|
| Alertas de saldo crítico | Email/push quando saldo desce abaixo do limiar | Alta | MVP |
| Alerta de transação suspeita | Notificação imediata de transações anómalas | Alta | MVP |
| Alerta de previsão negativa | Aviso quando a IA projeta saldo negativo (14 dias) | Alta | MVP |
| Digest semanal por email | Resumo de segunda-feira com KPIs da semana anterior | Alta | MVP |
| Alerta de cliente em atraso | Cliente habitual não pagou no prazo esperado | Média | V2 |
| Alertas personalizados | Utilizador define regras (ex: despesa > €5000) | Média | V2 |
| Notificações push (mobile) | App/PWA para alertas em tempo real | Baixa | V3 |

### 4.6 Relatórios e Exportações
*Materializa-se em: casos de uso de geração de relatório, adapters de exportação (PDF/Excel) na Infrastructure atrás de `IReportExporter`.*

| Feature | Descrição | Prio | Fase |
|---|---|---|---|
| Relatório mensal de cash flow | PDF automático: entradas, saídas, saldo final | Alta | MVP |
| Extrato por categoria | Transações agrupadas por categoria num período | Alta | MVP |
| Exportação Excel/CSV | Transações brutas ou categorizadas | Alta | MVP |
| Relatório de despesas fixas | Resumo de custos recorrentes identificados pela IA | Média | V2 |
| Relatório para contabilista | Exportação formatada para o TOC, categorias mapeadas para IVA | Média | V2 |
| Relatório de previsão | Projeções de cash flow para 3 meses | Média | V2 |
| Dashboard executivo | KPIs de alto nível para sócios/investidores | Baixa | V3 |

### 4.7 Gestão Multi-Tenant e Administração
*Materializa-se em: schema-por-tenant (§4C), identidade Account/Membership (§5A), autorização (§5B), `ISubscriptionGateway` Mollie (§5D).*

| Feature | Descrição | Prio | Fase |
|---|---|---|---|
| Isolamento de dados por tenant | Schema PostgreSQL separado por PME (§4C) | Alta | MVP |
| Onboarding self-service | Registo, verificação de email, config inicial (cria + migra schema) | Alta | MVP |
| Gestão de utilizadores | Convite de membros com níveis de acesso (§5B roles) | Alta | MVP |
| Painel de administração SaaS | Backoffice: tenants, subscrições, erros de sync, uso | Alta | MVP |
| Gestão de subscrições | Upgrade/downgrade, histórico, cancelamento self-service (Mollie) | Alta | MVP |
| 2FA / Segurança | Dois fatores (ASP.NET Core Identity, §5A) | Alta | MVP |
| Logs de auditoria | Registo de todas as ações por utilizador (§5B, imutável) | Média | V2 |
| SSO empresarial | Login via Google Workspace / Entra (Keycloak diferido, §5A) | Baixa | V3 |
| API pública | REST documentada para ERPs (Primavera, SAP) | Baixa | V3 |

### 4.8 Pipeline de Ingestão Documental (Faturas por Email) — DIFERENCIADOR CRÍTICO
*Núcleo construído de raiz. Materializa-se em: cadeia de ports `IEmailConnector → IPdfTextExtractor → IDocumentParser → IDocumentNormalizer → IReviewQueue`, entidades `Document`/`Invoice`/`Supplier`, jobs assíncronos com retry (IA remota).*

**Fluxo de 5 etapas:** Receção (monitorizar email) → Extração (anexos PDF + corpo) → Parsing IA (DeepSeek extrai campos) → Normalização (schema canónico + validação) → Persistência e revisão (fornecedor novo → fila humana; conhecido → auto).

**Conectores de email** — `IEmailConnector` (uma implementação por fonte, OCP):
| Feature | Descrição | Prio | Fase |
|---|---|---|---|
| Conector Gmail / Workspace | OAuth2 Google, monitorizar labels/pastas | Alta | MVP |
| Conector Outlook / M365 | OAuth2 Microsoft (Graph), caixas partilhadas | Alta | MVP |
| Conector IMAP genérico | Qualquer servidor IMAP (NOS, MEO…), user/pass ou App Password | Alta | MVP |
| Email dedicado de ingestão | Endereço único por tenant (forward automático) | Média | V2 |
| Filtros de monitorização | Pasta específica, remetentes autorizados, assunto contém "fatura" | Alta | MVP |
| Polling e webhook | Polling 5min (IMAP); webhooks push (Gmail/Outlook) | Alta | MVP |
| Histórico de emails processados | Log de estado, erros, reprocessamento (`email_ingestion_log`) | Média | MVP |

**Extração e parsing de PDF** — `IPdfTextExtractor` (nativo + OCR Tesseract) e `IDocumentParser` (DeepSeek):
| Feature | Descrição | Prio | Fase |
|---|---|---|---|
| Extração de texto nativo | PDFs digitais via pdfplumber/iTextSharp | Alta | MVP |
| OCR para escaneados | Tesseract (open-source, local) como fallback | Alta | MVP |
| Parsing de campos (IA) | Fornecedor, NIF, datas, nº fatura, líquido, IVA, total, IBAN, linhas | Alta | MVP |
| Suporte múltiplos formatos | SAF-T (PT), NF-e (BR), FacturaE (ES), livre — via Strategy | Alta | MVP |
| Deteção de tipo de documento | Fatura, recibo, nota de crédito, extrato, contrato | Alta | MVP |
| Extração de linhas de artigos | Descrição, qty, preço unit., IVA por linha | Média | V2 |
| Validação de NIF | API AT (PT) / Receita Federal (BR) | Média | V2 |
| Deteção de duplicados | Comparação com faturas existentes | Alta | MVP |
| Score de confiança do parsing | 0–100% por campo; abaixo do limiar → revisão manual | Alta | MVP |
| Anexos múltiplos por email | Vários PDFs processados individualmente | Média | MVP |

**Normalização e enriquecimento** — `IDocumentNormalizer`, matching de fornecedor:
| Feature | Descrição | Prio | Fase |
|---|---|---|---|
| Schema canónico de documentos | Estrutura unificada independente do formato de origem | Alta | MVP |
| Lookup de fornecedor | Matching por NIF, nome ou IBAN | Alta | MVP |
| Criação automática de fornecedor | Novo fornecedor da 1ª fatura; sujeito a revisão se configurado | Alta | MVP |
| Categorização automática da despesa | IA categoriza tipo (Serviços TI, Rendas…) | Alta | MVP |
| Conversão de moeda | BRL↔EUR à taxa do dia | Média | V2 |
| Enriquecimento de fornecedor | Dados públicos via NIF (nome legal, sector, morada) | Baixa | V3 |
| Reconciliação com transação bancária | Cruzar fatura com pagamento no extrato (valor + data) | Alta | V2 |

**Revisão humana e aprovação** — `IReviewQueue`, modo automático por fornecedor:
| Feature | Descrição | Prio | Fase |
|---|---|---|---|
| Fila de revisão de documentos | Painel com PDF lado a lado com dados extraídos | Alta | MVP |
| Aprovação/rejeição campo a campo | Editar valores incorretos sem rejeitar o documento todo | Alta | MVP |
| Modo automático por fornecedor | Após N aprovações sem correções, auto para esse fornecedor | Alta | MVP |
| Feedback para melhoria | Correções afinam o prompting do DeepSeek por tipo | Média | V2 |
| Alertas de revisão pendente | Email quando há documentos na fila há > X horas | Média | MVP |
| Aprovação em lote | Aprovar múltiplos documentos quando há confiança | Média | V2 |

**Análise IA sobre dados documentais** — integra contas a pagar no cash flow:
| Feature | Descrição | Prio | Fase |
|---|---|---|---|
| Previsão de contas a pagar | Cruza faturas aprovadas com vencimentos → saídas futuras | Alta | MVP |
| Alerta de fatura a vencer | X dias antes do vencimento (configurável) | Alta | MVP |
| Deteção de fatura em atraso | Vencida sem pagamento correspondente no extrato | Alta | MVP |
| Análise de despesas por fornecedor | Deteção de aumentos de preço não solicitados | Média | V2 |
| Deteção de contratos recorrentes | Agrupa faturas mensais similares como custo fixo | Média | V2 |
| Negociação sugerida (IA) | "Gastaste €8.400 com X — há margem para renegociar" | Baixa | V3 |
| Relatório de contas a pagar | Faturas por vencimento e valor | Alta | MVP |
| Mapa de cash out comprometido | Faturas aprovadas não pagas, integradas no cash flow | Alta | MVP |

### Requisitos não-negociáveis (mínimo de viabilidade — sem isto não lança)

Conexão segura a ≥1 banco por mercado via Open Banking · isolamento total por tenant (schema) · dashboard de saldos consolidado · categorização automática com revisão manual · previsão de cash flow 30 dias (DeepSeek local) · alerta de saldo crítico · briefing semanal automático · pipeline de ingestão documental (Gmail+Outlook+IMAP) com parsing de faturas · fila de revisão humana para fornecedores novos · previsão de contas a pagar no cash flow · alerta de fatura a vencer e deteção de atraso · onboarding self-service · gestão de subscrição (Mollie) com upgrade/downgrade · HTTPS + JWT + dados encriptados em repouso · conformidade RGPD (EU) e LGPD (BR): consentimento explícito, direito ao apagamento.

> **Nota de sequenciamento (para o fundador solo):** a lista acima é o mínimo para *lançar o produto maduro*, não necessariamente o mínimo para o *primeiro piloto pagar*. Vale distinguir os dois — ver a conversa de sequenciamento mínimo em aberto.

---

## 2. Camada Domain — o coração

Contém a lógica de negócio que existiria mesmo sem base de dados ou UI. Zero dependências de framework.

### Princípios
- Entidades protegem os seus invariantes (setters privados, mutação via métodos).
- Value Objects para conceitos sem identidade (`Money`, `Nif`, `Iban`, `ConfidenceScore`).
- Nunca expor coleções mutáveis — devolver `IReadOnlyCollection`.

### Exemplo — Value Object `Money` (multi-moeda EUR/BRL)

```csharp
namespace Fincheck.Domain.ValueObjects;

public readonly record struct Money
{
    public decimal Amount { get; }
    public Currency Currency { get; }

    private Money(decimal amount, Currency currency)
    {
        Amount = amount;
        Currency = currency;
    }

    public static Result<Money> Create(decimal amount, Currency currency) =>
        amount < 0
            ? Result<Money>.Failure(DomainErrors.Money.Negative)
            : Result<Money>.Success(new Money(amount, currency));

    public Money Add(Money other)
    {
        EnsureSameCurrency(other);
        return new Money(Amount + other.Amount, Currency);
    }

    private void EnsureSameCurrency(Money other)
    {
        if (Currency != other.Currency)
            throw new CurrencyMismatchException(Currency, other.Currency);
    }
}
```

### Exemplo — Entidade `Invoice` com invariantes

```csharp
namespace Fincheck.Domain.Entities;

public sealed class Invoice
{
    public InvoiceId Id { get; }
    public TenantId TenantId { get; }
    public SupplierId SupplierId { get; private set; }
    public Money Total { get; private set; }
    public DateOnly DueDate { get; private set; }
    public InvoiceStatus Status { get; private set; }

    private Invoice(/* ... */) { /* ... */ }

    public static Invoice CreateFromExtraction(
        TenantId tenantId, SupplierId supplierId, Money total, DateOnly dueDate)
    {
        // Fatura recém-extraída entra sempre como PendingReview (regra de negócio, §4.8)
        return new Invoice(/* ... */) { Status = InvoiceStatus.PendingReview };
    }

    public Result Approve()
    {
        if (Status is not InvoiceStatus.PendingReview)
            return Result.Failure(DomainErrors.Invoice.CannotApproveNonPending);

        Status = InvoiceStatus.Approved;
        return Result.Success();
    }

    public bool IsOverdue(DateOnly today) =>
        Status is InvoiceStatus.Approved && DueDate < today;
}
```

> **Nota para o Cursor:** regras como "fatura nova vai para revisão" (§4.8 do documento de features) vivem *aqui*, não num serviço de aplicação. Isto é SRP + encapsulamento.

---

## 3. Camada Application — casos de uso e ports

Orquestra o Domain. Define **interfaces** (ports) que a Infrastructure implementará. Usar **CQRS leve** com MediatR: um handler por caso de uso.

### Ports típicos a definir (interfaces, ISP)

```csharp
// Cada conector externo é uma abstração pequena e focada
public interface IEmailConnector
{
    Task<IReadOnlyList<IncomingEmail>> FetchUnprocessedAsync(CancellationToken ct);
}

public interface IDocumentParser
{
    Task<ExtractedInvoice> ParseAsync(PdfDocument pdf, CancellationToken ct);
}

public interface IBankAggregator
{
    Task<IReadOnlyList<BankTransaction>> SyncAsync(BankConnectionId id, CancellationToken ct);
}

public interface IAiInsightGenerator
{
    Task<FinancialBriefing> GenerateWeeklyBriefingAsync(TenantId tenant, CancellationToken ct);
}

// Persistência via repositório — a Application não sabe que é PostgreSQL
public interface IInvoiceRepository
{
    Task<Invoice?> GetByIdAsync(InvoiceId id, TenantId tenant, CancellationToken ct);
    Task AddAsync(Invoice invoice, CancellationToken ct);
    Task<IReadOnlyList<Invoice>> GetPendingReviewAsync(TenantId tenant, CancellationToken ct);
}
```

### Exemplo — Caso de uso `ApproveInvoiceCommand`

```csharp
public sealed record ApproveInvoiceCommand(Guid InvoiceId) : IRequest<Result>;

public sealed class ApproveInvoiceHandler : IRequestHandler<ApproveInvoiceCommand, Result>
{
    private readonly IInvoiceRepository _invoices;
    private readonly ITenantContext _tenant;
    private readonly IUnitOfWork _uow;

    public ApproveInvoiceHandler(
        IInvoiceRepository invoices, ITenantContext tenant, IUnitOfWork uow)
    {
        _invoices = invoices;
        _tenant = tenant;
        _uow = uow;
    }

    public async Task<Result> Handle(ApproveInvoiceCommand cmd, CancellationToken ct)
    {
        var invoice = await _invoices.GetByIdAsync(
            new InvoiceId(cmd.InvoiceId), _tenant.TenantId, ct);

        if (invoice is null)
            return Result.Failure(ApplicationErrors.Invoice.NotFound);

        var result = invoice.Approve();          // regra de negócio no Domain
        if (result.IsFailure) return result;

        await _uow.SaveChangesAsync(ct);
        return Result.Success();
    }
}
```

> **Observa:** o handler não contém regra de negócio — delega ao `invoice.Approve()`. É orquestração pura (SRP). O `TenantId` vem de `ITenantContext`, nunca do comando (segurança multi-tenant).

### Pipeline documental como orquestração de ports (§4.8)

O pipeline de 5 etapas do documento traduz-se numa cadeia de ports, cada uma substituível:

```
IEmailConnector → IPdfTextExtractor → IDocumentParser (DeepSeek)
    → IDocumentNormalizer → IInvoiceRepository + IReviewQueue
```

Cada etapa é uma interface separada (ISP). Trocar Tesseract por Azure Document Intelligence = nova implementação de `IPdfTextExtractor`, zero alterações no caso de uso (OCP).

---

## 4. Camada Infrastructure — adapters

Implementa as ports. É onde vivem EF Core, HttpClient, o scheduler próprio, SDKs externos. **Isolar cada dependência externa atrás de uma port da Application.**

### Padrão Strategy para múltiplos formatos e conectores (OCP)

Formatos de fatura (SAF-T PT, NF-e BR, FacturaE ES, livre) e conectores de email (Gmail, Outlook, IMAP) resolvem-se por **Strategy + Factory**, sem `switch` gigantes:

```csharp
public interface IInvoiceFormatStrategy
{
    bool CanHandle(DocumentFormat format);
    ExtractedInvoice Extract(RawText text);
}

public sealed class SaftPtStrategy : IInvoiceFormatStrategy { /* ... */ }
public sealed class NfeBrStrategy : IInvoiceFormatStrategy { /* ... */ }

public sealed class InvoiceFormatResolver
{
    private readonly IEnumerable<IInvoiceFormatStrategy> _strategies;
    public InvoiceFormatResolver(IEnumerable<IInvoiceFormatStrategy> strategies)
        => _strategies = strategies;

    public IInvoiceFormatStrategy Resolve(DocumentFormat format) =>
        _strategies.FirstOrDefault(s => s.CanHandle(format))
        ?? throw new UnsupportedFormatException(format);
}
```

Adicionar um novo país = adicionar uma classe + registá-la no DI. Nada mais muda.

### 4B. Open Banking — seleção de fornecedor (Enable Banking, sujeito a validação em sandbox)

A ligação aos bancos é a única exceção inevitável ao "tudo open-source auto-hospedado": não existe Open Banking auto-hospedado — é um serviço regulado externo. O que a arquitetura garante é o isolamento atrás da port `IBankAggregator`, o que permite **trocar ou combinar fornecedores** sem tocar na Application.

**Princípio de conformidade: soberania de dados é POR JURISDIÇÃO DO CLIENTE, não "tudo na UE".**
- Dados de PMEs **europeias** → processados na UE, sob RGPD.
- Dados de PMEs **brasileiras** → processados no Brasil, sob LGPD. (Processá-los na UE é que seria a transferência estranha.)

**Conector EU — Enable Banking (DECIDIDO, sujeito a validação de cobertura em sandbox).**
Escolhido pelo modelo adequado a fundador solo: registo self-service, caminho para produção **sem chamada de vendas**, e modo de "Produção Restrita" que permite testar em contas reais antes de pagar para escalar. Preço previsível (por consentimento/conta, não por chamada individual) — adequado à sincronização horária do Fincheck, que multiplicaria custos num modelo por-chamada. Finlandês (UE) → sem o asterisco de adequação do RU.

Condições antes de fechar produção:
1. **Validar cobertura em sandbox** dos bancos portugueses concretos dos clientes-piloto (CGD, Novo Banco, Millennium BCP, Santander PT…). Se um banco crítico falhar, `IBankAggregator` permite adicionar um 2.º fornecedor só para esse banco — dois adapters, uma port.
2. **Verificar o DPA** — confirmar que não há subprocessadores fora da UE, para solidificar a afirmação "processamento integralmente na UE". (Por desenho PSD2, os dados passam diretamente banco↔app sem persistir nos servidores do fornecedor — reforça o argumento.)

Candidatos preteridos (registo da decisão): **Tink** (Visa) — robusto mas orientado a escala/negociação, menos acessível para começar. **Yapily** — modelo em escalões orientado a clientes maiores, pode morder cedo; além do asterisco RU.

> **Caminho futuro — SIBS API Market.** Hub PSD2 nativo português (infraestrutura dos próprios bancos), cobre >95% das contas de pagamento PT, dados em Portugal sob RGPD, e **acesso sem custo às APIs reguladas**. O senão: exige que o Fincheck seja um **AISP licenciado** próprio (processo de meses junto do Banco de Portugal + seguro RC profissional ~5-30k/ano). Não é o primeiro passo — mete um processo regulatório entre ti e o primeiro cliente. Mas é o destino ideal de conformidade quando o volume ou a exigência de um cliente grande justificarem a licença. `IBankAggregator` torna essa migração um adapter novo. Argumento de pitch: "começamos via agregador para validar rápido, com caminho claro para infraestrutura SIBS nativa ao escalar".

**Conector BR — Pluggy, A REVER separadamente.** Pluggy é brasileiro e serve o Open Finance BR (correto para a jurisdição LGPD). A avaliação do Brasil fica para uma conversa dedicada — o foco imediato é o mercado PT regulado pelo Banco de Portugal.

### 4C. Isolamento multi-tenant — schema por tenant (DECISÃO FIRME)

**Modelo híbrido:** um schema **partilhado** (`shared`) para dados transversais, e um **schema por tenant** para os dados de cada PME. Isto dá o argumento de venda que o mercado regulado quer: "os dados da sua empresa vivem num schema PostgreSQL fisicamente separado, nunca partilham tabela com outro cliente". O isolamento deixa de depender de disciplina de código e passa a ser **estrutural** — uma query esquecida não consegue ler outro tenant porque nem vê o schema.

| Onde vive | Tabelas |
|---|---|
| **Schema `shared`** | `tenants`, `accounts` (identidade global), faturação da própria empresa, `policy_versions` globais |
| **Schema `tenant_<id>`** | `memberships`, `roles`, `bank_accounts`, `transactions`, `invoices`, `suppliers`, `documents`, `ai_insights`, `access_audit_log`… tudo o que é do cliente |

**Resolução de schema por pedido:** o `ITenantContext` resolve *qual schema*, e a Infrastructure define o `search_path` do PostgreSQL para esse schema no início de cada pedido. Tem de ser à prova de erros — `search_path` errado = ler o schema errado.

```csharp
// Infrastructure — o adapter define o schema a partir do contexto de tenant.
// A Application/Domain nunca sabem que schemas existem.
public interface ITenantSchemaResolver
{
    string SchemaFor(TenantId tenant);   // "tenant_" + id normalizado
}
```

**Custos a assumir (desenhar desde o início, não improvisar):**
- **Migrações** — cada alteração de schema aplica-se a *todos* os schemas de tenant, de forma automatizada, transacional e recuperável (se falhar no tenant N, não podes ficar com metade dos tenants numa versão). Construir um migrador que itera os schemas e regista a versão de cada um.
- **Onboarding** — criar um tenant = criar o schema + correr todas as migrações nele, de forma fiável dentro do fluxo self-service. Não é inserir uma linha.
- **Evolução futura** — schema-na-mesma-BD chega para o volume inicial. Separar bases de dados por tenant é evolução posterior que as ports permitem sem reescrever a app.

> Nota: o `AuthorizationBehavior` e o `access_audit_log` versionado (§5B) vivem *dentro* do schema do tenant, reforçando o isolamento — o trilho de auditoria de um cliente nunca toca o de outro.

### Jobs assíncronos (scheduler próprio)

Sincronização bancária horária, polling IMAP, geração de briefing semanal, e o **processamento de IA com retry/backoff** — são *triggers* de infraestrutura que **invocam casos de uso da Application**. O job não contém lógica. Agendamento não é sensível à segurança, portanto é construído de raiz (ex.: `BackgroundService` do .NET + tabela de jobs com estado, para suportar retry com persistência). O job de IA tem de sobreviver a falhas de rede transitórias (ver §5C):

```csharp
public sealed class WeeklyBriefingJob
{
    private readonly ISender _mediator;
    public WeeklyBriefingJob(ISender mediator) => _mediator = mediator;

    public Task RunAsync(Guid tenantId) =>
        _mediator.Send(new GenerateWeeklyBriefingCommand(tenantId));
}
```

---

## 5. Camada Presentation (Web)

Blazor Server + endpoints Minimal API. Responsabilidade única: **traduzir HTTP/UI ⇄ casos de uso**. Sem lógica de negócio nos componentes ou controllers.

```csharp
app.MapPost("/api/invoices/{id:guid}/approve", async (
    Guid id, ISender mediator, CancellationToken ct) =>
{
    var result = await mediator.Send(new ApproveInvoiceCommand(id), ct);
    return result.IsSuccess ? Results.NoContent() : result.ToProblemDetails();
})
.RequireAuthorization();
```

- Autenticação JWT; `ITenantContext` populado por middleware a partir das claims.
- Validação de input com FluentValidation no pipeline do MediatR (behavior), não no endpoint.

---

## 5A. Identidade e gestão de utilizadores

### O modelo mental: três conceitos distintos

Separar identidade global de identidade de negócio evita uma migração dolorosa mais tarde — o mesmo contabilista pode servir várias PMEs com um único login.

- **Account** — o humano. Identidade global, credenciais, autentica uma vez.
- **Membership** — esse humano *dentro de um tenant*, com um `Role`. Relação N:N entre Account e Tenant.
- **Tenant** — a PME.

O `Membership` é a identidade de **negócio** e vive no Domain. Nunca guarda credenciais — só uma referência (`ExternalUserId`) à identidade que vive no sistema de autenticação.

```csharp
public sealed class Membership   // "User" é ambíguo; Membership = account ∈ tenant
{
    public MembershipId Id { get; }
    public TenantId TenantId { get; }
    public ExternalUserId ExternalId { get; }   // referência ao IdP, não credenciais
    public Email Email { get; private set; }
    public RoleId RoleId { get; private set; }
    public MembershipStatus Status { get; private set; }  // Invited/Active/Suspended
}
```

### Autenticação atrás de uma port

A tua Application depende de `ICurrentUser`, nunca de um fornecedor concreto. Trocar o sistema de autenticação é trocar um adapter.

```csharp
// Application — port. Não sabe qual sistema de autenticação está por trás.
public interface ICurrentUser
{
    ExternalUserId ExternalId { get; }
    Email Email { get; }
    bool IsAuthenticated { get; }
}

// Resolve a Membership deste humano NESTE tenant
public interface IMembershipResolver
{
    Task<Membership?> ResolveAsync(ExternalUserId id, TenantId tenant, CancellationToken ct);
}
```

**Fluxo de um pedido:** o sistema de autenticação valida credenciais e emite token → middleware valida token e popula `ICurrentUser` → `IMembershipResolver` encontra a `Membership` deste humano neste tenant → `ITenantContext` preenchido. A autorização acontece a partir da `Membership`, nunca do token diretamente.

### Decisão de MVP: ASP.NET Core Identity, Keycloak diferido

| Fase | Adapter de autenticação | Porquê |
|---|---|---|
| **MVP / go-to-market** | **ASP.NET Core Identity** (embebido) | Password + 2FA, segurança endurecida pela Microsoft, **zero serviço extra a operar**. Não é "app externa" — é parte do teu framework. |
| **Quando 1.º cliente exigir SSO** | **Keycloak** (serviço diferido, Apache 2.0, self-hosted UE) | Federação enterprise (Entra ID / Google Workspace do cliente) como configuração. Resolve o SSO de V3. |

> **Nunca construir autenticação de raiz.** Um bug em auth não é um bug, é uma brecha — e vendes a entidades reguladas pelo Banco de Portugal. ASP.NET Core Identity herda a segurança do framework; Keycloak é auditado pela CNCF. A troca entre os dois é só um adapter, porque tudo passa por `ICurrentUser`.

---

## 5B. Autorização — policy engine (Cedar) e roles configuráveis

### Padrão PDP/PEP: a decisão é externalizada

O código de negócio **pergunta**; o motor de políticas **decide**. Vocabulário que um auditor reconhece: o **PEP** (Policy Enforcement Point) é um único behavior no pipeline MediatR; o **PDP** (Policy Decision Point) é o motor Cedar embebido.

```csharp
// Application — port. Não sabe COMO se decide, só pergunta.
public interface IAuthorizationService
{
    Task<AuthorizationDecision> EvaluateAsync(AccessRequest request, CancellationToken ct);
}

public sealed record AccessRequest(
    Membership Subject,            // quem
    string Action,                 // "invoice.approve"
    IResourceAttributes Resource,  // a fatura: valor, fornecedor, moeda...
    IContext Context);             // agora: hora, IP, tenant

public sealed record AuthorizationDecision(
    bool IsPermitted,
    string PolicyId,   // QUAL política decidiu — crítico para o relatório ao regulador
    string Reason);    // "negado por Limite de Aprovação Finance: €7.200 > €5.000"
```

`PolicyId` e `Reason` tornam a decisão *explicável* — metade do que o regulador quer. "Negado" é inútil num relatório; "negado pela política X porque Y" é auditável.

### Porquê Cedar (open source, embebido)

- Apache 2.0, corre **in-process** no teu .NET — não é mais um servidor a operar, é uma biblioteca.
- **Formalmente verificado em Lean** — matematicamente provado que faz o que a política diz. Argumento de venda que quase nenhum concorrente teu consegue fazer.
- Suporta RBAC **e** ABAC nativamente — cobre "ação + valor + condições". As políticas são separadas do código, logo independentemente auditáveis.
- Ponte com a autenticação via **Cedarling** (Janssen Project): valida o JWT e mapeia claims para entidades Cedar.

> Alternativa considerada: OPA/Rego (também open source, maduro). Cedar ganha para este caso pela verificação formal e pela curva mais suave. Construir de raiz seria meses de trabalho para algo pior e menos confiável.

### Roles configuráveis (go-to-market, não V2)

Para factoring/leasing/cooperativas reguladas, roles configuráveis são o mínimo. `Role` é entidade do tenant; `Permission` é enum **fixo em código** (vocabulário fechado — o cliente compõe frases, não inventa palavras).

```csharp
public sealed class Role
{
    public RoleId Id { get; }
    public TenantId TenantId { get; }
    public string Name { get; private set; }
    public bool IsSystem { get; }          // roles de sistema não se apagam nem editam
    private readonly HashSet<Permission> _permissions;

    public bool Can(Permission p) => _permissions.Contains(p);

    public Result Grant(Permission p, Membership actor, string reason)
    {
        if (IsSystem)      return Result.Failure(DomainErrors.Role.CannotEditSystemRole);
        if (!actor.Can(Permission.ManageRoles)) return Result.Failure(DomainErrors.Role.Forbidden);
        if (!actor.Can(p)) return Result.Failure(DomainErrors.Role.PrivilegeEscalation); // anti-escalada

        _permissions.Add(p);
        Raise(new PermissionGranted(TenantId, Id, p, actor.Id, reason, DateTimeOffset.UtcNow));
        return Result.Success();
    }
}
```

Roles de sistema semeados por tenant (`IsSystem = true`), editáveis pelo cliente por cima:

| Role | Permissões-chave | Pessoa típica |
|---|---|---|
| **Owner** | Tudo, incl. faturação e cancelamento. Não editável. | Quem criou o tenant |
| **Admin** | Gerir equipa, aprovar faturas, ver financeiro | Gestor |
| **Finance** | Aprovar faturas, ver financeiro, exportar | Equipa financeira |
| **Viewer** | Só leitura | Contabilista externo, sócio |

> **Segregação de deveres deliberada:** "aprovar fatura" ≠ "gerir faturação/subscrição". Quem aprova faturas de fornecedores raramente gere o cartão da subscrição — controlo que um auditor procura ativamente.

### Verificação declarativa (o PEP)

```csharp
[RequirePermission(Permission.ApproveInvoices)]
public sealed class ApproveInvoiceHandler : IRequestHandler<ApproveInvoiceCommand, Result>
{
    // ... a lógica; a autorização é feita pelo AuthorizationBehavior, não aqui
}
```

### Invariantes de segurança (requisitos de conformidade, não cuidados)

- **Não-lock-out:** o tenant tem sempre ≥1 membro efetivo com `ManageRoles` + `ManageBilling`. O domínio recusa a última revogação que deixaria o tenant ingovernável.
- **Anti-escalada:** ninguém concede permissão que não tem (`actor.Can(p)` no `Grant`). Tentativas negadas também são auditadas.
- **Default seguro para features novas:** uma permissão nova nasce **desligada** em todos os roles não-sistema. Feature nova nunca abre acesso inesperado a quem já lá estava.

### Auditoria versionada para o regulador

Não basta logar decisões. Para responder a "que políticas estavam em vigor em março, e quem *podia* ter aprovado esta fatura?" é preciso **versionar as políticas e roles no tempo**. Cada entrada de auditoria referencia a *versão* da política que a produziu, para o relatório ser reconstruível.

```
roles              (id, tenant_id, name, is_system, created_at)
role_permissions   (role_id, permission)                    ← estado atual
memberships        (id, tenant_id, account_id, role_id, status)
policy_versions    (id, tenant_id, policy_id, cedar_source, effective_from, effective_to)
access_audit_log   (id, tenant_id, actor_id, action, target, permission,
                    policy_version_id, reason, occurred_at)  ← imutável, append-only
```

> O relatório de conformidade exportável é frequentemente **mais** trabalho do que o motor de decisão. Exige estado temporal (o que era verdade em cada momento), não só um log de eventos.

---

## 5C. Infraestrutura — topologia de dois nós e IA remota

### Topologia

```
┌─────────────────────────┐         túnel SSH privado        ┌──────────────────────────┐
│  Servidor de aplicação  │  cifrado, IA sem porta pública   │   Servidor de IA (GPU)   │
│  (UE)                   │ ───────────────────────────────▶ │   (UE)                   │
│  .NET 9 + PostgreSQL    │   app alcança IA por localhost   │   Ollama + DeepSeek-R1   │
│                         │   reencaminhado                  │   escuta só em localhost │
└─────────────────────────┘                                  └──────────────────────────┘
```

### Decisões registadas

- **Ambos os nós na UE.** Elimina a questão de transferência internacional de dados (RGPD): dados pessoais de PMEs europeias processados na mesma jurisdição. **Argumento comercial explícito:** "processamento de IA integralmente na UE" — separa-te de qualquer concorrente que use OpenAI/Anthropic (dados saem para os EUA). Custa mais em GPU; para este mercado, a conformidade *é* o produto.
- **Túnel SSH privado (não endpoint público).** O Ollama escuta só em `localhost` no servidor de IA — **sem porta aberta à internet**. Só o servidor de aplicação o alcança, via *SSH port forwarding*. Resposta que encerra a conversa com um auditor: "o servidor de IA é fisicamente inalcançável fora da nossa rede privada". Continuar a usar TLS por cima (defesa em profundidade).
- **Túnel montado no deployment, não durante a construção.** É configuração, não arquitetura — a diferença entre "túnel" e "sem túnel" vive só na string de endereço do adapter. Em desenvolvimento a IA pode estar local; no deployment o adapter aponta para o `localhost` reencaminhado pelo SSH.
- **Supervisor do túnel.** Um túnel SSH simples cai e não se reergue. No deployment, usar `autossh` ou serviço `systemd` com restart automático. Há sempre uma janela entre queda e reabertura → o retry no pipeline cobre-a.

### O adapter de IA (regra para o Cursor)

```csharp
// Infrastructure — endereço SEMPRE de configuração, nunca hardcoded.
public sealed class OllamaInsightGenerator : IAiInsightGenerator
{
    private readonly HttpClient _http;   // BaseAddress vem de IOptions<AiOptions>
    // timeouts e falhas de ligação = cenários ESPERADOS, tratados com Result/retry
}
```

O pipeline documental invoca a IA como **job assíncrono com retry e backoff** — mesmo em desenvolvimento com IA local. Construir a assumir falha desde o dia um significa que adicionar o túnel depois não toca em lógica nenhuma.

---

## 5D. Pagamentos e subscrições — UE-only, atrás de port

Pagamentos **não** segue o padrão "open-source auto-hospedado". Processar cartões sujeita-te ao **PCI DSS**, um regime pesado que um processador especializado absorve. A filosofia UE-only aqui significa: **escolher um processador que mantenha os dados na UE, sob jurisdição da UE** — exceção legítima como o Open Banking, não auto-hospedagem.

### Porquê não Stripe

Sediado nos EUA, sujeito ao CLOUD Act, encaminha frequentemente dados da UE por servidores norte-americanos → obriga a cláusulas contratuais-padrão e avaliações de transferência. Colide diretamente com o teu diferenciador de soberania de dados.

### Decisão: `ISubscriptionGateway` + adapter Mollie (FIRME)

Mollie é a escolha firme — o fundador já a usa noutras aplicações (API conhecida, conta já verificada, um só sítio a gerir). Familiaridade operacional > comparação de features no papel.

```csharp
// Application — port. Não sabe qual processador está por trás.
public interface ISubscriptionGateway
{
    Task<CheckoutSession> StartCheckoutAsync(TenantId tenant, PlanId plan, CancellationToken ct);
    Task<SubscriptionStatus> GetStatusAsync(TenantId tenant, CancellationToken ct);
    Task CancelAsync(TenantId tenant, CancellationToken ct);
    // webhooks de pagamento entram por um endpoint FINO que traduz para eventos de domínio
}
```

Mollie é holandesa, supervisionada pelo banco central holandês (DNB), dados em servidores na UE. Suporta subscrições recorrentes comparáveis ao Stripe Billing, e **~1,8% vs. ~2,9% do Stripe** em cartão europeu — margem real nas subscrições de €29.

**Regras específicas do Fincheck (mesmo com Mollie já conhecida):**
- **Conta/perfil Mollie DEDICADO ao Fincheck** — nunca reutilizar a conta ou chave de API das outras apps. Registos financeiros de um produto vendido a entidades reguladas têm de ser limpos e separáveis (due diligence, auditoria, eventual venda/investimento sobre o Fincheck).
- **Manter atrás de `ISubscriptionGateway`** — a familiaridade com a Mollie torna o atalho de chamar o SDK diretamente *mais* tentador, não menos. A lógica de subscrições (pagamento falhado, downgrade, fim de trial) é do Domain e tem de ser testável sem tocar na Mollie. O webhook entra por endpoint fino → evento de domínio; a decisão vive no Domain.
- **Verificar o DPA** — confirmar que não há subprocessadores fora da UE no fluxo usado. "Holandesa" não garante "100% UE" por si só; é uma verificação de minutos que solidifica a afirmação de soberania de dados.

### Opção futura: Merchant of Record (MoR)

Quando expandires para Espanha / PALOP, o **IVA transfronteiriço na UE (27 jurisdições)** torna-se uma dor administrativa real para um fundador solo. Um MoR (ex.: Paddle) assume a responsabilidade legal pelo pagamento *e pelo registo/entrega de IVA*. Custo: comissão mais alta, menos controlo. Benefício: "alguém trata do meu IVA europeu" — pode valer a comissão para quem constrói sozinho ao lado de um emprego.

> Como pagamentos está atrás de `ISubscriptionGateway`, trocar Mollie → MoR (ou → Adyen para volume enterprise) é reescrever um adapter, não o sistema de subscrições. Decidir o gateway não bloqueia a arquitetura.

---

## 6. Cross-cutting (comportamentos do pipeline MediatR)

Aplicar via **decoradores/behaviors**, mantendo os handlers limpos (SRP, OCP):

- `ValidationBehavior` — FluentValidation antes do handler.
- `AuthorizationBehavior` — o **único PEP**. Lê o atributo `[RequirePermission]` do handler, monta o `AccessRequest` (subject = Membership, resource, context) e consulta `IAuthorizationService` (Cedar). Nega antes de o handler correr.
- `LoggingBehavior` — log estruturado (Serilog) com `TenantId` e `CorrelationId`.
- `TransactionBehavior` — abre/commita transação por comando.
- `AuditBehavior` — grava decisões de acesso e mutações de acesso em `access_audit_log` (imutável), referenciando a versão da política.

---

## 7. Tratamento de erros — `Result<T>`

Erros de negócio esperados (fatura não encontrada, saldo insuficiente) **não são exceções**. Usar `Result<T>` do `Fincheck.Shared`:

```csharp
public sealed class Result<T>
{
    public bool IsSuccess { get; }
    public bool IsFailure => !IsSuccess;
    public T? Value { get; }
    public Error? Error { get; }
    // Success(value) / Failure(error) factory methods
}
```

Exceções ficam reservadas para o verdadeiramente inesperado (falha de rede não recuperável, bug). Um middleware global converte exceções não tratadas em `ProblemDetails`.

---

## 8. Estratégia de testes

| Camada | Tipo de teste | Ferramentas |
|---|---|---|
| Domain | Unitário puro (sem mocks) | xUnit, FluentAssertions |
| Application | Unitário com ports mockadas | xUnit, NSubstitute |
| Infrastructure | Integração (Testcontainers PostgreSQL) | xUnit, Testcontainers |
| Web | Endpoint/E2E dos fluxos críticos | WebApplicationFactory |

**Regra para o Cursor:** ao criar um caso de uso, cria também o ficheiro de teste correspondente. Cobrir sempre: caminho feliz, entidade inexistente, e violação de tenant (pedir recurso de outro tenant → falha).

---

## 9. Ordem de construção sugerida (sprints para o Cursor)

Alinhada com os requisitos não-negociáveis do MVP (§6 do documento de features):

1. **Fundações** — solução, camadas, `Result<T>`, `ITenantContext`, DI, EF Core + migrations base.
2. **Identidade** — `Account`, `Membership`, `Tenant` (N:N), ports `ICurrentUser`/`IMembershipResolver`, adapter ASP.NET Core Identity (password + 2FA). Keycloak deixado como adapter futuro.
3. **Autorização** — `Role`/`Permission`, Cedar embebido atrás de `IAuthorizationService`, `AuthorizationBehavior` (PEP único), atributo `[RequirePermission]`, roles de sistema semeados, invariantes (não-lock-out, anti-escalada), `access_audit_log` versionado.
4. **Multi-tenant + onboarding** — schema por tenant (criação + migração de schema no onboarding), migrador multi-schema, onboarding self-service, `ISubscriptionGateway` com adapter Mollie.
5. **Open Banking** — port `IBankAggregator`, adapter Enable Banking (§4B, validar cobertura PT em sandbox), sync horária (scheduler próprio), gestão de consentimento SCA e reconexão de tokens, dashboard de saldos.
6. **Categorização + cash flow** — categorização IA (DeepSeek via adapter HTTP remoto), revisão manual, previsão 30 dias, alerta de saldo crítico.
7. **Pipeline documental** — conectores Gmail/Outlook/IMAP, extração PDF (nativo + OCR Tesseract), parsing DeepSeek **assíncrono com retry/backoff**, normalização, fila de revisão, modo automático por fornecedor.
8. **Contas a pagar + insights** — previsão de contas a pagar integrada no cash flow, alerta de fatura a vencer, briefing semanal, digest por email.
9. **Endurecimento** — RGPD/LGPD (soft-delete + anonimização), encriptação em repouso, políticas de retenção, relatório de conformidade exportável.
10. **Deployment** — túnel SSH app↔IA com supervisor (`autossh`/`systemd`), endereços de IA por configuração.

Cada sprint termina só quando: caso de uso implementado + testes verdes + isolamento de tenant verificado.

---

## 10. Checklist de revisão (o Cursor deve validar antes de dar por concluído)

**Arquitetura & multi-tenant**
- [ ] Domain não referencia EF Core, HttpClient nem nenhum SDK.
- [ ] Isolamento por schema: `search_path` resolvido do `ITenantContext`, dados de tenant nunca no schema `shared`.
- [ ] `TenantId` nunca vem do payload do cliente — só de `ITenantContext`.
- [ ] Nenhum `switch`/`if` sobre "tipo de banco" ou "formato de fatura" — usar Strategy.
- [ ] Handlers não contêm regras de negócio — delegam ao Domain.

**Identidade & autorização**
- [ ] `Account` e `Membership` separados — nunca um "user" colado ao tenant.
- [ ] Domain não guarda credenciais — só `ExternalUserId`.
- [ ] Autenticação atrás de `ICurrentUser` — trocar Identity↔Keycloak não toca em Application/Domain.
- [ ] Código verifica `Permission`, nunca nome de role.
- [ ] Um único PEP (`AuthorizationBehavior`) — nenhuma verificação de acesso espalhada.
- [ ] Invariantes garantidos no Domain: não-lock-out, anti-escalada, permissão nova desligada por default.
- [ ] Mutação de acesso emite evento auditável imutável com actor + motivo + versão de política.

**IA remota**
- [ ] Endereço da IA em configuração, nunca hardcoded.
- [ ] Adapter de IA trata timeout/falha de ligação como esperados.
- [ ] Pipeline documental invoca IA de forma assíncrona com retry/backoff.

**Qualidade & segredos**
- [ ] Cada caso de uso tem teste unitário (feliz + falha + violação de tenant + acesso negado).
- [ ] Erros esperados usam `Result<T>`, não exceções.
- [ ] Segredos (chaves do agregador bancário/Mollie, token SSH) em configuração, nunca hardcoded.
- [ ] Nenhuma dependência SaaS de terceiros introduzida — só open-source auto-hospedado ou de raiz.
- [ ] Métodos curtos, nomes reveladores, sem números mágicos.

---

*Documento de engenharia derivado do "Fincheck PME — Documento de Requisitos e Features v1.2". Usar em conjunto com o documento de features para o contexto funcional de cada módulo.*
