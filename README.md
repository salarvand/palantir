# Palantir Cloud-Native Trading Platform

[![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white)](./global.json)
[![.NET Aspire](https://img.shields.io/badge/.NET_Aspire-13.6.5-512BD4)](./src/Aspire/Palantir.AppHost/Program.cs)
[![Microsoft Orleans](https://img.shields.io/badge/Orleans-9.1.2-0078D4)](./docs/palantir-developer-tutorial.md#26-microsoft-orleans-virtual-actors-selection-rationale-problems-solved--internals)
[![PostgreSQL 16 + pgvector](https://img.shields.io/badge/PostgreSQL-16_%2B_pgvector-4169E1?logo=postgresql&logoColor=white)](./src/Aspire/Palantir.AppHost/Program.cs)
[![Keycloak 26](https://img.shields.io/badge/Keycloak-26.0-4D4D4D)](./deploy/keycloak/palantir-realm.json)
[![Next.js & Webpack 5 MFE](https://img.shields.io/badge/Clients-Next.js_%2B_Webpack_5_MFE-000000?logo=nextdotjs&logoColor=white)](./src/Clients/package.json)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](./LICENSE)

An enterprise, cloud-native institutional trading platform built on **.NET 10** and **.NET Aspire**—combining **Vertical Slice Architecture**, **Domain-Driven Design**, **Microsoft Orleans Virtual Actors**, **Marten Event Sourcing**, **WolverineFx Durable Outbox/Inbox & Sagas**, **YARP Edge Gateway**, **Keycloak Zero-Trust AuthN + Dimensional PBAC**, **Multi-Agent AI Copilot (MCP, A2A, AG-UI, A2UI, `pgvector`)**, **Module Federation + Next.js Multi-Zones**, and a **6-layer automated test & architecture governance pyramid**.

> **Deep-Dive Architecture & Developer Tutorial**: Looking for the complete architectural rationale, failure modes, trade-offs, Mermaid sequence diagrams, and walkthroughs of all **26 core capabilities**? Start with the [**Palantir Developer Tutorial & Architecture Guide**](./docs/palantir-developer-tutorial.md).

---

## Table of Contents

- [System Architecture](#system-architecture)
- [Quick Start (Two Commands)](#quick-start-two-commands)
- [Ports, Dashboards & Seeded Accounts](#ports-dashboards--seeded-accounts)
- [Services, BuildingBlocks & Frontend Workspaces](#services-buildingblocks--frontend-workspaces)
- [Developer Tutorial Index (26 Chapters)](#developer-tutorial-index-26-chapters)
- [API Contracts, EventCatalog & HTTP Collection](#api-contracts-eventcatalog--http-collection)
- [Testing & Architecture Governance Pyramid](#testing--architecture-governance-pyramid)
- [Repository Layout](#repository-layout)
- [Known Caveats & Production Hardening](#known-caveats--production-hardening)
- [Contributing](#contributing)
- [License](#license)

---

## System Architecture

```mermaid
flowchart TB
    subgraph Clients["Frontend Monorepo (src/Clients)"]
        SF["Next.js Storefront (:3100)"]
        BO["Next.js Backoffice (:3101)"]
        SH["Webpack 5 Shell (:3000)"]
        MF["MFE Remotes: Trading (:3001) | Portfolio (:3002) | Admin (:3003)"]
        SF -->|Multi-Zone Rewrites| BO
        SF -->|Multi-Zone Rewrites| SH
        SH -->|Module Federation| MF
    end

    KC["Keycloak 26 (:8080, realm: palantir)"]
    GW["Palantir.Gateway (YARP + Aspire Service Discovery)"]

    Clients -->|OIDC PKCE| KC
    Clients -->|HTTP / SSE / SignalR| GW

    subgraph Services[".NET 10 Microservices (Palantir.Platform Chassis)"]
        OMS["OmsService (Orleans + Marten)"]
        LE["LocalEngineService (OrderBook + gRPC)"]
        EXT["ExternalGatewayService"]
        MKT["MarketDataService (FusionCache + SignalR)"]
        RISK["RiskService"]
        PORT["PortfolioService"]
        SET["SettlementService (Wolverine Saga)"]
        IAM["IamService (RBAC / PBAC + Token Exchange)"]
        AUD["AuditService (Full-Text Regulatory Store)"]
        AI["AiAssistantService (MCP, A2A, AG-UI, A2UI, pgvector)"]
    end

    GW --> Services
    OMS -->|HTTP/2 gRPC| LE
    OMS -->|HTTP + RFC 8693 Token Exchange| EXT
    AI -->|HTTP + RFC 8693 Token Exchange| OMS & MKT & RISK & PORT
    Services <-->|Wolverine Outbox & Inbox| RMQ["RabbitMQ"]
    Services --> PG["PostgreSQL 16 + pgvector"]
```

---

## Quick Start (Two Commands)

### Prerequisites
- **.NET 10 SDK** (`10.0.202` pinned in [`global.json`](./global.json); centralized NuGet versions in [`Directory.Packages.props`](./Directory.Packages.props))
- **Docker Desktop** or **Podman** (runs PostgreSQL 16 + `pgvector`, pgAdmin, RabbitMQ, and Keycloak 26)
- **Node.js 20+** (CI runs Node 22; manages npm workspaces in [`src/Clients/`](./src/Clients/))

### Boot Everything Locally

```bash
# 1. Install frontend workspace dependencies (first run only)
cd src/Clients && npm install && cd ../..

# 2. Launch Aspire AppHost (containers + YARP Gateway + 10 services + 6 frontend apps)
dotnet run --project src/Aspire/Palantir.AppHost --launch-profile http
```

> Use `--launch-profile https` if you prefer HTTPS for the Aspire Dashboard (`https://localhost:17054`).

### Optional: Configure LLM Provider for `AiAssistantService`
`AiAssistantService` works out of the box with deterministic order-book/margin math and graceful fallbacks. To enable live OpenAI-compatible chat & embeddings:

```bash
dotnet user-secrets --project src/Aspire/Palantir.AppHost set "AiProvider:ApiKey" "<your-api-key>"
# Optional overrides: AiProvider:Endpoint, AiProvider:ChatModel, AiProvider:EmbeddingModel
```

---

## Ports, Dashboards & Seeded Accounts

### Local Endpoints

| Component | URL / Port | Notes |
| --- | --- | --- |
| **Storefront (Unified Entry)** | `http://localhost:3100` | Next.js Multi-Zone gateway; rewrites `/desk` and `/backoffice` |
| **Backoffice Zone** | `http://localhost:3101` | Next.js Backoffice operations zone |
| **MFE Shell** | `http://localhost:3000` | Webpack 5 Module Federation host |
| **MFE Remotes** | `:3001` / `:3002` / `:3003` | `trading-desk` (`:3001`), `portfolio-mfe` (`:3002`), `admin-mfe` (`:3003`) |
| **Palantir Gateway (YARP)** | `http://localhost:63893` / `https://localhost:63888` | Edge reverse proxy routing `/api/v1/*`, `/hubs/marketdata/*`, `/mcp/*` |
| **Keycloak 26** | `http://localhost:8080` | Realm `palantir` auto-imported from [`deploy/keycloak/palantir-realm.json`](./deploy/keycloak/palantir-realm.json) |
| **Aspire Dashboard** | `http://localhost:15025` (HTTP) / `https://localhost:17054` (HTTPS) | Live service ports, OpenTelemetry traces, metrics, and structured logs |
| **Scalar OpenAPI Explorer** | `/scalar/v1` (per backend service) | Interactive REST API docs (root `/` redirects here in Development) |

### Pre-Seeded Development Credentials & Data

| Resource | Credentials / Identifier | Details |
| --- | --- | --- |
| **Keycloak Users** | `admin` / `admin123` (`Admin`)<br/>`trader1` / `trader123` (`Trader`)<br/>`riskofficer1` / `risk123` (`RiskOfficer`)<br/>`auditor1` / `audit123` (`Auditor`) | Provisioned in [`deploy/keycloak/palantir-realm.json`](./deploy/keycloak/palantir-realm.json) |
| **Keycloak Clients** | `palantir-shell`, `palantir-gateway`, `palantir-mcp` | `palantir-shell` uses Authorization Code + PKCE (`S256`) |
| **Seeded Portfolio Account** | `11111111-1111-1111-1111-111111111111` | Seeded in Development by `PortfolioService` ($100,000 cash + 500 `PAL/USD`) |

---

## Services, BuildingBlocks & Frontend Workspaces

### Backend Microservices & Edge

| Project | Role | Storage & Transports | Guide |
| --- | --- | --- | --- |
| [`Palantir.AppHost`](./src/Aspire/Palantir.AppHost/Program.cs) | Single composition root for containers, services & UIs | Docker, Aspire | [Ch. 1](./docs/palantir-developer-tutorial.md#1-cloud-native-orchestration-with-net-aspire--service-defaults) |
| [`Palantir.ServiceDefaults`](./src/Aspire/Palantir.ServiceDefaults/Extensions.cs) | OpenTelemetry, Kestrel hardening, resilience, OpenAPI/AsyncAPI | OTLP, Scalar, Saunter | [Ch. 1](./docs/palantir-developer-tutorial.md#1-cloud-native-orchestration-with-net-aspire--service-defaults), [Ch. 23](./docs/palantir-developer-tutorial.md#23-w3c-distributed-tracing-tracecontextmiddleware--correlation-id-propagation) |
| [`Palantir.Gateway`](./src/Gateway/Palantir.Gateway/Program.cs) | YARP edge proxy, CORS (`AllowMicroUI`), Aspire resolution | HTTP, SSE, SignalR WS | [Ch. 2](./docs/palantir-developer-tutorial.md#2-dynamic-edge-routing-with-yarp--aspire-service-discovery) |
| [`Palantir.OmsService`](./src/Services/Oms/Palantir.OmsService/Program.cs) | Order lifecycle, Orleans grains, Marten event store, venue routing | `event_store`, Orleans ADO.NET, gRPC, RMQ | [Ch. 15](./docs/palantir-developer-tutorial.md#15-event-sourcing-async-projections--stateful-virtual-actors-marten--orleans), [Ch. 26](./docs/palantir-developer-tutorial.md#26-microsoft-orleans-virtual-actors-selection-rationale-problems-solved--internals) |
| [`Palantir.LocalEngineService`](./src/Services/Execution/Palantir.LocalEngineService/Program.cs) | In-memory FIFO price-time `OrderBook`, gRPC matching, OHLCV candles | `local_engine` schema, gRPC, RMQ | [Ch. 12](./docs/palantir-developer-tutorial.md#12-high-throughput-service-to-service-communication-with-grpc), [Ch. 24](./docs/palantir-developer-tutorial.md#24-local-matching-engine-orderbook-ohlcv-candlesticks--external-exchange-routing) |
| [`Palantir.ExternalGatewayService`](./src/Services/Execution/Palantir.ExternalGatewayService/Program.cs) | External venue connectors + feature-flagged mock simulator | HTTP + Feature Flags | [Ch. 8](./docs/palantir-developer-tutorial.md#8-api-versioning--feature-flag-management), [Ch. 24](./docs/palantir-developer-tutorial.md#24-local-matching-engine-orderbook-ohlcv-candlesticks--external-exchange-routing) |
| [`Palantir.MarketDataService`](./src/Services/MarketData/Palantir.MarketDataService/Program.cs) | FusionCache L1/L2 quotes & SignalR per-symbol streaming | `platform_cache`, SignalR, RMQ | [Ch. 16](./docs/palantir-developer-tutorial.md#16-hybrid-l1l2-caching-with-fusioncache--postgresql-idistributedcache), [Ch. 25](./docs/palantir-developer-tutorial.md#25-real-time-signalr-market-data-pre-trade-risk-portfolio-margin--regulatory-audit-search) |
| [`Palantir.RiskService`](./src/Services/Risk/Palantir.RiskService/Program.cs) | Pre-trade notional ($1M cap) & 10% initial margin evaluation | RMQ / Wolverine | [Ch. 14](./docs/palantir-developer-tutorial.md#14-distributed-saga-patterns-stateful-orchestration--event-choreography), [Ch. 25](./docs/palantir-developer-tutorial.md#25-real-time-signalr-market-data-pre-trade-risk-portfolio-margin--regulatory-audit-search) |
| [`Palantir.PortfolioService`](./src/Services/Portfolio/Palantir.PortfolioService/Program.cs) | Cash balances, reserved margin, positions & unrealized PnL | `portfolio` schema, RMQ | [Ch. 14](./docs/palantir-developer-tutorial.md#14-distributed-saga-patterns-stateful-orchestration--event-choreography), [Ch. 25](./docs/palantir-developer-tutorial.md#25-real-time-signalr-market-data-pre-trade-risk-portfolio-margin--regulatory-audit-search) |
| [`Palantir.SettlementService`](./src/Services/Settlement/Palantir.SettlementService/Program.cs) | Stateful `OrderSettlementSaga` orchestration & margin compensation | `settlement` schema, `wolverine` outbox | [Ch. 13](./docs/palantir-developer-tutorial.md#13-durable-messaging-with-wolverinefx-outbox-inbox--dead-letter-handling), [Ch. 14](./docs/palantir-developer-tutorial.md#14-distributed-saga-patterns-stateful-orchestration--event-choreography) |
| [`Palantir.IamService`](./src/Services/Iam/Palantir.IamService/Program.cs) | Trading profiles, Keycloak Admin client, PBAC token hydration | `iam` schema, `platform_cache`, Keycloak | [Ch. 9](./docs/palantir-developer-tutorial.md#9-zero-trust-authnauthz-keycloak-pkce--rfc-8693-token-exchange), [Ch. 10](./docs/palantir-developer-tutorial.md#10-dimensional-pbac-permissioncontext-permissionevaluator--ipermissionspecification) |
| [`Palantir.AuditService`](./src/Services/Audit/Palantir.AuditService/Program.cs) | Immutable regulatory audit store with PostgreSQL `GIN` FTS | `audit` schema + `platform_audit` | [Ch. 11](./docs/palantir-developer-tutorial.md#11-non-blocking-4-sink-channel-auditing--ef-core-interceptors), [Ch. 25](./docs/palantir-developer-tutorial.md#25-real-time-signalr-market-data-pre-trade-risk-portfolio-margin--regulatory-audit-search) |
| [`Palantir.AiAssistantService`](./src/Services/AiAssistant/Palantir.AiAssistantService/Program.cs) | Multi-agent copilot, `pgvector` RAG, MCP, A2A, AG-UI/A2UI, governance | `ai` (`pgvector`) schema, SSE, HTTP | [Ch. 18](./docs/palantir-developer-tutorial.md#18-multi-agent-ai-copilot-pgvector-semantic-search--protocols-mcp-a2a-ag-ui-a2ui-governance) |

### Shared BuildingBlocks & Frontend Monorepo

- **BuildingBlocks ([`src/BuildingBlocks/`](./src/BuildingBlocks/))**: [`Palantir.Constants`](./src/BuildingBlocks/Palantir.Constants/), [`Palantir.SharedKernel`](./src/BuildingBlocks/Palantir.SharedKernel/) (zero-dependency DDD + Vogen IDs + Specifications), [`Palantir.Platform`](./src/BuildingBlocks/Palantir.Platform/) (microservices chassis, PBAC, 4-sink auditing, caching, messaging, Marten, Quartz, schema init, trace context), [`Palantir.Generators`](./src/BuildingBlocks/Palantir.Generators/) & [`Palantir.Generators.Abstractions`](./src/BuildingBlocks/Palantir.Generators.Abstractions/).
- **Clients ([`src/Clients/`](./src/Clients/))**: npm workspaces running [`storefront`](./src/Clients/storefront/) (`:3100`), [`backoffice`](./src/Clients/backoffice/) (`:3101`), [`shell`](./src/Clients/shell/) (`:3000`), [`trading-desk`](./src/Clients/trading-desk/) (`:3001`), [`portfolio-mfe`](./src/Clients/portfolio-mfe/) (`:3002`), and [`admin-mfe`](./src/Clients/admin-mfe/) (`:3003`).

---

## Developer Tutorial Index (26 Chapters)

The [**Palantir Developer Tutorial & Architecture Guide**](./docs/palantir-developer-tutorial.md) provides architectural rationale (*Why & Problem Solved*), mechanics & trade-offs (*How Palantir Solves It*), verified code walkthroughs, and extension recipes across all 26 capabilities:

| Track | Chapters |
| --- | --- |
| **Orchestration, Edge & Chassis** | [1. Aspire & Service Defaults](./docs/palantir-developer-tutorial.md#1-cloud-native-orchestration-with-net-aspire--service-defaults) · [2. YARP Gateway & Discovery](./docs/palantir-developer-tutorial.md#2-dynamic-edge-routing-with-yarp--aspire-service-discovery) · [3. Platform Chassis & Endpoint Discovery](./docs/palantir-developer-tutorial.md#3-microservices-chassis-palantirplatform--convention-based-endpoint-discovery) · [6. RFC 9457 ProblemDetails](./docs/palantir-developer-tutorial.md#6-centralized-exception-handling--rfc-9457-problemdetails) · [7. Roslyn `QueryBinderGenerator`](./docs/palantir-developer-tutorial.md#7-roslyn-incremental-source-generator-querybindergenerator) · [8. API Versioning & Feature Flags](./docs/palantir-developer-tutorial.md#8-api-versioning--feature-flag-management) |
| **Domain, Validation & Observability** | [4. Vertical Slices, DDD, Vogen & CQRS](./docs/palantir-developer-tutorial.md#4-vertical-slice-architecture-ddd-strongly-typed-ids--cqrs) · [5. Specification Pattern Bridge](./docs/palantir-developer-tutorial.md#5-specification-pattern-bridging-api-validation-to-domain-invariants) · [22. Multi-Schema PostgreSQL & Orleans Init](./docs/palantir-developer-tutorial.md#22-multi-schema-postgresql-isolation-startup-resilience--orleans-adonet-bootstrapping) · [23. W3C Tracing & Correlation IDs](./docs/palantir-developer-tutorial.md#23-w3c-distributed-tracing-tracecontextmiddleware--correlation-id-propagation) |
| **Zero-Trust Security & Compliance** | [9. Keycloak, PKCE & RFC 8693 Token Exchange](./docs/palantir-developer-tutorial.md#9-zero-trust-authnauthz-keycloak-pkce--rfc-8693-token-exchange) · [10. Dimensional PBAC](./docs/palantir-developer-tutorial.md#10-dimensional-pbac-permissioncontext-permissionevaluator--ipermissionspecification) · [11. 4-Sink Channel Auditing & Interceptors](./docs/palantir-developer-tutorial.md#11-non-blocking-4-sink-channel-auditing--ef-core-interceptors) |
| **Messaging, Sagas, Event Store & Orleans** | [12. HTTP/2 gRPC](./docs/palantir-developer-tutorial.md#12-high-throughput-service-to-service-communication-with-grpc) · [13. Wolverine Outbox, Inbox & DLQ](./docs/palantir-developer-tutorial.md#13-durable-messaging-with-wolverinefx-outbox-inbox--dead-letter-handling) · [14. Distributed Settlement Saga](./docs/palantir-developer-tutorial.md#14-distributed-saga-patterns-stateful-orchestration--event-choreography) · [15. Marten Event Sourcing & Projections](./docs/palantir-developer-tutorial.md#15-event-sourcing-async-projections--stateful-virtual-actors-marten--orleans) · [26. Microsoft Orleans Deep-Dive](./docs/palantir-developer-tutorial.md#26-microsoft-orleans-virtual-actors-selection-rationale-problems-solved--internals) |
| **Caching, Resilience & Trading Engines** | [16. FusionCache L1/L2 & PostgreSQL Cache](./docs/palantir-developer-tutorial.md#16-hybrid-l1l2-caching-with-fusioncache--postgresql-idistributedcache) · [17. Rate Limiting & Quartz.NET](./docs/palantir-developer-tutorial.md#17-resilience-rate-limiting--background-job-scheduling-quartznet) · [24. Matching Engine, Candles & External Venues](./docs/palantir-developer-tutorial.md#24-local-matching-engine-orderbook-ohlcv-candlesticks--external-exchange-routing) · [25. SignalR Market Data, Risk, Portfolio & FTS Audit](./docs/palantir-developer-tutorial.md#25-real-time-signalr-market-data-pre-trade-risk-portfolio-margin--regulatory-audit-search) |
| **AI Copilot, Clients, Docs & CI/CD** | [18. Multi-Agent AI (`pgvector`, MCP, A2A, AG-UI, A2UI)](./docs/palantir-developer-tutorial.md#18-multi-agent-ai-copilot-pgvector-semantic-search--protocols-mcp-a2a-ag-ui-a2ui-governance) · [19. OpenAPI, Scalar, AsyncAPI & EventCatalog](./docs/palantir-developer-tutorial.md#19-api--event-driven-documentation-openapi-scalar-asyncapi--eventcatalog) · [20. MFE Shell, Multi-Zones & WCAG 2.1 AA](./docs/palantir-developer-tutorial.md#20-modern-client-architecture-workspaces-module-federation-nextjs-multi-zones--wcag-21-aa) · [21. CI/CD & 6-Layer Test Pyramid](./docs/palantir-developer-tutorial.md#21-cicd-pipelines--multi-layered-testing--architecture-governance) |

---

## API Contracts, EventCatalog & HTTP Collection

- **End-to-End HTTP Request Collection**: [`docs/palantir-api.http`](./docs/palantir-api.http) (compatible with VS Code REST Client, Visual Studio `.http`, and JetBrains HTTP Client; walks through Keycloak auth, order creation, matching, settlement, audit, and AI endpoints).
- **Operations & Domain Guides**: [`docs/guides/getting-started.md`](./docs/guides/getting-started.md), [`docs/guides/developer-guide.md`](./docs/guides/developer-guide.md), [`docs/guides/testing.md`](./docs/guides/testing.md), [`docs/guides/deployment.md`](./docs/guides/deployment.md), [`docs/guides/services/README.md`](./docs/guides/services/README.md), [`docs/guides/clients/README.md`](./docs/guides/clients/README.md).
- **AsyncAPI & EventCatalog**: [`docs/asyncapi/`](./docs/asyncapi/) (`order-events-asyncapi.yaml`, `market-ticks-asyncapi.yaml`, `settlement-commands-asyncapi.yaml`) ingested by [`docs/eventcatalog/eventcatalog.config.js`](./docs/eventcatalog/eventcatalog.config.js):

```bash
cd docs/eventcatalog && npm install && npm run generate && npm run dev
```

---

## Testing & Architecture Governance Pyramid

CI workflows run in [`.github/workflows/backend-ci.yml`](./.github/workflows/backend-ci.yml) and [`.github/workflows/frontend-ci.yml`](./.github/workflows/frontend-ci.yml):

```bash
# 1. Restore & build solution (.NET 10)
dotnet restore Palantir.slnx
dotnet build Palantir.slnx --no-restore --configuration Release

# 2. Architecture governance (ArchUnitNET — fast, no Docker required)
dotnet test tests/Palantir.ArchTests/Palantir.ArchTests.csproj

# 3. All Platform & Service unit tests (xUnit + Shouldly + Bogus — no Docker required)
dotnet test Palantir.slnx --filter "FullyQualifiedName~UnitTests"

# 4. Distributed Aspire integration tests (Respawn + Docker required)
dotnet test tests/Palantir.IntegrationTests/Palantir.IntegrationTests.csproj

# 5. Backend Reqnroll BDD scenarios against Aspire (Docker required)
dotnet test tests/Palantir.BddTests/Palantir.BddTests.csproj

# 6. Frontend Vitest + Workspace builds + Playwright-BDD accessibility E2E
cd src/Clients
npm run test
npm run build
npm run test:e2e
```

---

## Repository Layout

```text
PalantirCode/
├── .github/workflows/        # Backend CI (.NET 10) & Frontend CI (Node 22)
├── deploy/keycloak/          # Auto-imported Keycloak 26 realm & seeded users/clients
├── docs/
│   ├── palantir-developer-tutorial.md   # Complete 26-chapter architecture & tutorial guide
│   ├── palantir-api.http                # Step-by-step HTTP collection for all services
│   ├── asyncapi/ & eventcatalog/        # AsyncAPI YAML specs & EventCatalog portal
│   └── guides/                          # Operational, testing, service & client guides
├── src/
│   ├── Aspire/               # Palantir.AppHost & Palantir.ServiceDefaults
│   ├── BuildingBlocks/       # Palantir.Constants, SharedKernel, Platform, Generators
│   ├── Gateway/              # Palantir.Gateway (YARP + Aspire Service Discovery)
│   ├── Services/             # 10 domain microservices (OMS, LocalEngine, ExternalGateway, MarketData, Risk, Portfolio, Settlement, IAM, Audit, AiAssistant)
│   └── Clients/              # npm workspaces: storefront, backoffice, shell, trading-desk, portfolio-mfe, admin-mfe, e2e
├── tests/                    # ArchTests, Platform.UnitTests, Service UnitTests, IntegrationTests, BddTests, Playwright features
├── Directory.Packages.props  # Centralized NuGet package versions
├── Palantir.slnx             # .NET 10 solution file
└── LICENSE                   # MIT License
```

---

## Known Caveats & Production Hardening

This repository serves as an architectural reference implementation and includes a small set of intentional local-dev simplifications and stubbed boundaries (such as `ValidateAudience = false` and token-exchange fallback forwarding, raw `X-*` PBAC context headers, hardcoded `DefaultAvailableMargin` in `CheckPreTradeRiskHandler`, in-memory `ClientSessionGrain._activeOrders`, and mocked UI shell tabs). Every boundary is documented transparently alongside recommended production hardening in the [**Appendix: Known Caveats & Roadmap**](./docs/palantir-developer-tutorial.md#appendix-known-caveats--roadmap).

---

## Contributing

1. Fork the repository and create a feature branch from `main` or `develop`.
2. Follow Vertical Slice conventions under `Features/` (`internal sealed` `IEndpoint` and `IValidator<>` classes, zero cross-service project references) so [`Palantir.ArchTests`](./tests/Palantir.ArchTests/ArchitectureTests.cs) stays green.
3. Run unit, architecture, and frontend tests locally before opening a pull request.

---

## License

This project is released under the **MIT License**—free to use, copy, modify, merge, publish, distribute, sublicense, and/or sell for personal, educational, or commercial purposes. See [`LICENSE`](./LICENSE) for the full license text.
