# DevToAnnouncer

Publishes a release article to [dev.to](https://dev.to) via API key.

```bash
export DRY_RUN=true
export RELEASE_TAG=v0.1.0
export RELEASE_BODY="- feat: ..."
export REPO_URL=https://github.com/Kortexio/Fincheck
export DEVTO_API_KEY=...
dotnet run --project tools/devto-announcer -- post
```
