# LLM (OpenAI-compatible)

Fincheck usa apenas `POST /v1/chat/completions` via `OpenAiCompatibleLlmClient`.

- Sem ContextMemory: `Ai:BaseUrl` = host **sem** `/v1` (ex. `http://localhost:8000`), `Ai:Model`, `Ai:UseDemo=false`.
- Com ContextMemory: `ContextMemory:BaseUrl` + `ApiKey` — ver [README](../README.md#contextmemory-opcional) e [Kortexio/ContextMemory](https://github.com/Kortexio/ContextMemory).
- Overlay local: `docker compose -f docker-compose.yml -f docker-compose.contextmemory.yml up -d`.

Licença: AGPL-3.0 — [license-and-support.md](license-and-support.md).
