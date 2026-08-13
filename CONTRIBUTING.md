# Contributing

## Language

- Prefer **clear English or Portuguese** in docs; keep the public README scannable.
- Do not commit secrets, `.env`, or local overrides.

## Development setup

```bash
dotnet restore Fincheck.sln
dotnet build Fincheck.sln
dotnet test
```

```bash
dotnet run --project src/Fincheck.Web --urls http://localhost:5188
```

Local secrets — prefer `.env`, User Secrets, or environment variables (see [`.env.example`](.env.example)).

### Docker (shared `network-local`)

```bash
cp .env.example .env
docker compose up --build -d
# Optional ContextMemory:
# docker compose -f docker-compose.yml -f docker-compose.contextmemory.yml up --build -d
```

## Pull requests

1. Keep changes focused; match existing Clean Architecture / DI patterns.
2. Run tests before opening a PR.
3. Do not commit secrets or tenant data dumps.

## Licensing

Contributions are accepted under the same **AGPL-3.0** license as the rest of the repository. See [`docs/license-and-support.md`](docs/license-and-support.md).

LLM traffic uses OpenAI-compatible `POST /v1/chat/completions` (`Llm:*` or ContextMemory). See [`docs/LLM_OPENAI_COMPATIBLE.md`](docs/LLM_OPENAI_COMPATIBLE.md).
