# one-and-only-workflow-csharp

> **C# / ASP.NET Core 8 port of `app-scraping-research-assistant`.** Same logic, same env vars, same n8n cadence — backed by `BackgroundService` hosted services and `Cronos` for cron parsing.

## Stack

- **Runtime:** .NET 8, ASP.NET Core (Web Host so we get a `/health` endpoint for free)
- **Sheets:** [`Google.Apis.Sheets.v4`](https://www.nuget.org/packages/Google.Apis.Sheets.v4)
- **AI:** [`Google.Cloud.AIPlatform.V1`](https://www.nuget.org/packages/Google.Cloud.AIPlatform.V1) (Vertex AI Gemini)
- **Notion / Telegram / Apify:** plain `HttpClient` (no extra deps)
- **Cron parsing:** [`Cronos`](https://www.nuget.org/packages/Cronos)
- **.env loader:** [`DotNetEnv`](https://www.nuget.org/packages/DotNetEnv)

## Setup

```bash
# 1. Install .NET 8 SDK from https://dot.net (or use the Docker image)

# 2. Clone + restore
dotnet restore

# 3. Configure
cp .env.example .env
# fill in: APIFY_TOKEN, GOOGLE_APPLICATION_CREDENTIALS, NOTION_API_KEY, ...

# 4a. Run the long-lived scheduler (web host with all 5 hosted services)
dotnet run --project src/Asra.Workers

# 4b. Or run a single workflow once (CLI mode)
dotnet run --project src/Asra.Workers -- a    # apify-scrapers
dotnet run --project src/Asra.Workers -- b    # ai-pass-processor
dotnet run --project src/Asra.Workers -- c    # daily-journal-consolidator
dotnet run --project src/Asra.Workers -- d    # final-selection-engine
dotnet run --project src/Asra.Workers -- e    # one-idea-deep-research
dotnet run --project src/Asra.Workers -- all  # A→B→C→D→E

# 4c. Health check (web mode)
curl http://localhost:5000/health
```

## Project structure

```
src/Asra.Workers/
├── Program.cs                              # entrypoint (CLI + WebHost)
├── HostedServices/
│   └── SchedulerHostedService.cs           # 5-workflow cron scheduler
├── Services/
│   ├── SheetsService.cs                    # Sheets v4 read/append/update
│   ├── GeminiService.cs                    # Vertex AI + JSON parser
│   ├── NotionService.cs                    # HttpClient + block builder
│   ├── TelegramService.cs                  # Bot API
│   └── ApifyService.cs                     # /v2/run-sync-get-dataset-items
├── Workflows/
│   ├── AWorkflow.cs                        # full implementation
│   ├── BWorkflow.cs                        # scaffold (see note below)
│   ├── CWorkflow.cs                        # scaffold (see note below)
│   ├── DWorkflow.cs                        # scaffold (see note below)
│   └── EWorkflow.cs                        # scaffold (see note below)
└── Models/
    └── Common.cs
```

## A note on B/C/D/E

Workflow A (Apify scrapers) is fully implemented in C#. Workflows B/C/D/E are wired with the same DI graph and run-once entrypoints as A, but the per-workflow Gemini prompts and Notion-block layouts are **scaffolded only** — they delegate to the canonical implementations in:

- [`app-scraping-research-assistant`](../app-scraping-research-assistant) (TypeScript)
- [`one-and-only-workflow-python`](../one-and-only-workflow-python) (Python)

If you want to run the C# port standalone in production, port the prompt strings and `NotionBlocks.*` layouts from those repos into the corresponding `*Workflow.cs` files. The integration glue (Sheets read/append, Gemini call + JSON parse, Notion page creation, Telegram send) is already in place — only the per-workflow content needs to be filled in.

## Deploying

```bash
# Build container
docker build -t asra-workers .
docker run -p 8080:8080 --env-file .env asra-workers

# Or publish + ship
dotnet publish src/Asra.Workers -c Release -o ./out
# upload ./out to your server, run:
ASPNETCORE_URLS=http://+:8080 dotnet ./out/Asra.Workers.dll
```

Common targets:
- **Azure App Service** / **Container Apps** — drop the Docker image
- **AWS ECS / EKS** — same
- **Render / Railway / Fly.io** — same
- **Bare-metal systemd unit** — `ExecStart=/usr/bin/dotnet /opt/asra/Asra.Workers.dll`

## Important

This is a code mirror of the live n8n pipeline. Don't run both at the same time on the same Sheets / Notion / Apify accounts — you'll double-process rows.
