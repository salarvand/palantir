# Palantir Cloud-Native Trading Platform — Developer Tutorial & Architecture Guide

> **Audience**: Software engineers onboarding to or extending the Palantir Trading Platform (`src/`, `tests/`, `deploy/`, `docs/`).  
> **Format**: Architectural deep-dive and hands-on tutorial covering all **26 core capabilities** across the solution—each with deep problem context (failure modes, scaling pressures, and rejected alternatives), detailed architectural mechanics, design trade-offs, verified source walkthroughs, and practical extension guidance—followed by a consolidated **Known Caveats & Roadmap** appendix.

---

## Getting Started & Solution Map

### Prerequisites
- **.NET 10 SDK** (solution targets .NET 10 via [`Palantir.slnx`](../Palantir.slnx) and [`Directory.Packages.props`](../Directory.Packages.props))
- **Docker Desktop** or **Podman** (runs PostgreSQL 16 + `pgvector`, RabbitMQ, Keycloak 26, and pgAdmin)
- **Node.js 20+** (for [`src/Clients/`](../src/Clients/))

### Boot the Entire Distributed System in Two Commands
```bash
# 1. Install frontend workspace dependencies (first run only)
cd src/Clients && npm install && cd ../..

# 2. Launch Aspire AppHost (containers + Gateway + 10 services + 6 frontend apps)
dotnet run --project src/Aspire/Palantir.AppHost --launch-profile http
```

### Platform Topology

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

### Feature Coverage & Service Matrix

Every deployable project, building block, and client workspace in the solution maps directly to the chapters below:

| Layer / Service | Primary Responsibility | Persistence / Transport | Covered In |
| --- | --- | --- | --- |
| `Palantir.AppHost` | Container orchestration, startup dependency ordering, env injection | Docker + Aspire | [Ch. 1](#1-cloud-native-orchestration-with-net-aspire--service-defaults), [Ch. 22](#22-multi-schema-postgresql-isolation-startup-resilience--orleans-adonet-bootstrapping) |
| `Palantir.ServiceDefaults` | OpenTelemetry traces/metrics, Kestrel hardening, HTTP resilience, OpenAPI/AsyncAPI | OTLP, Scalar, Saunter | [Ch. 1](#1-cloud-native-orchestration-with-net-aspire--service-defaults), [Ch. 19](#19-api--event-driven-documentation-openapi-scalar-asyncapi--eventcatalog), [Ch. 23](#23-w3c-distributed-tracing-tracecontextmiddleware--correlation-id-propagation) |
| `Palantir.Gateway` | Edge YARP reverse proxy, Aspire discovery, CORS, JWT edge auth | HTTP, SSE, WebSockets | [Ch. 2](#2-dynamic-edge-routing-with-yarp--aspire-service-discovery) |
| `Palantir.Constants` | Zero-dependency route, cache key, resource name, and permission constants | Shared assembly | [Ch. 3](#3-microservices-chassis-palantirplatform--convention-based-endpoint-discovery), [Ch. 10](#10-dimensional-pbac-permissioncontext-permissionevaluator--ipermissionspecification), [Ch. 21](#21-cicd-pipelines--multi-layered-testing--architecture-governance) |
| `Palantir.SharedKernel` | DDD `Order`/`Trade` aggregates, `Vogen` IDs, value objects, `IValidationSpecification<T>` | Pure domain assembly | [Ch. 4](#4-vertical-slice-architecture-ddd-strongly-typed-ids--cqrs), [Ch. 5](#5-specification-pattern-bridging-api-validation-to-domain-invariants) |
| `Palantir.Generators` | Compile-time Roslyn `[QueryBindable]` source generator | Roslyn analyzer | [Ch. 7](#7-roslyn-incremental-source-generator-querybindergenerator) |
| `Palantir.Platform` | Microservices chassis (Auth, PBAC, Auditing, Caching, Messaging, Marten, Rate Limiting, Quartz, Schema Init, Trace Context) | PostgreSQL, RabbitMQ, gRPC | [Ch. 3](#3-microservices-chassis-palantirplatform--convention-based-endpoint-discovery), [Ch. 6](#6-centralized-exception-handling--rfc-9457-problemdetails), [Ch. 8](#8-api-versioning--feature-flag-management)–[Ch. 13](#13-durable-messaging-with-wolverinefx-outbox-inbox--dead-letter-handling), [Ch. 16](#16-hybrid-l1l2-caching-with-fusioncache--postgresql-idistributedcache), [Ch. 17](#17-resilience-rate-limiting--background-job-scheduling-quartznet), [Ch. 22](#22-multi-schema-postgresql-isolation-startup-resilience--orleans-adonet-bootstrapping), [Ch. 23](#23-w3c-distributed-tracing-tracecontextmiddleware--correlation-id-propagation) |
| `Palantir.OmsService` | Order lifecycle, Orleans `OrderGrain` actors, Marten event streams, venue routing | `event_store`, Orleans ADO.NET, gRPC, RMQ | [Ch. 4](#4-vertical-slice-architecture-ddd-strongly-typed-ids--cqrs), [Ch. 12](#12-high-throughput-service-to-service-communication-with-grpc), [Ch. 15](#15-event-sourcing-async-projections--stateful-virtual-actors-marten--orleans), [Ch. 22](#22-multi-schema-postgresql-isolation-startup-resilience--orleans-adonet-bootstrapping), [Ch. 26](#26-microsoft-orleans-virtual-actors-selection-rationale-problems-solved--internals) |
| `Palantir.LocalEngineService` | In-memory FIFO price-time `OrderBook`, gRPC matching, OHLCV candles, tick publishing | `local_engine` schema, gRPC, RMQ | [Ch. 12](#12-high-throughput-service-to-service-communication-with-grpc), [Ch. 24](#24-local-matching-engine-orderbook-ohlcv-candlesticks--external-exchange-routing) |
| `Palantir.ExternalGatewayService` | External exchange connector abstraction + feature-flagged mock simulator | HTTP + Feature Flags | [Ch. 8](#8-api-versioning--feature-flag-management), [Ch. 9](#9-zero-trust-authnauthz-keycloak-pkce--rfc-8693-token-exchange), [Ch. 24](#24-local-matching-engine-orderbook-ohlcv-candlesticks--external-exchange-routing) |
| `Palantir.MarketDataService` | L1/L2 cached quotes & book snapshots, SignalR per-symbol streaming | `platform_cache`, SignalR, RMQ | [Ch. 16](#16-hybrid-l1l2-caching-with-fusioncache--postgresql-idistributedcache), [Ch. 25](#25-real-time-signalr-market-data-pre-trade-risk-portfolio-margin--regulatory-audit-search) |
| `Palantir.RiskService` | Pre-trade notional & 10% initial margin evaluation + async risk saga replies | RMQ / Wolverine | [Ch. 14](#14-distributed-saga-patterns-stateful-orchestration--event-choreography), [Ch. 25](#25-real-time-signalr-market-data-pre-trade-risk-portfolio-margin--regulatory-audit-search) |
| `Palantir.PortfolioService` | Cash accounts, reserved margin, position tracking & unrealized PnL, compensation release | `portfolio` schema, RMQ | [Ch. 14](#14-distributed-saga-patterns-stateful-orchestration--event-choreography), [Ch. 25](#25-real-time-signalr-market-data-pre-trade-risk-portfolio-margin--regulatory-audit-search) |
| `Palantir.SettlementService` | Stateful `OrderSettlementSaga` orchestration & margin compensation | `settlement` schema, `wolverine` outbox | [Ch. 13](#13-durable-messaging-with-wolverinefx-outbox-inbox--dead-letter-handling), [Ch. 14](#14-distributed-saga-patterns-stateful-orchestration--event-choreography) |
| `Palantir.IamService` | Trading profiles, Keycloak Admin provisioning, PBAC permission token hydration | `iam` schema, `platform_cache`, Keycloak | [Ch. 9](#9-zero-trust-authnauthz-keycloak-pkce--rfc-8693-token-exchange), [Ch. 10](#10-dimensional-pbac-permissioncontext-permissionevaluator--ipermissionspecification) |
| `Palantir.AuditService` | Regulatory audit log store with PostgreSQL `GIN` FTS and `TraceId` lookup | `audit` schema + `platform_audit` | [Ch. 11](#11-non-blocking-4-sink-channel-auditing--ef-core-interceptors), [Ch. 25](#25-real-time-signalr-market-data-pre-trade-risk-portfolio-margin--regulatory-audit-search) |
| `Palantir.AiAssistantService` | Multi-agent copilot, `pgvector` sentiment RAG, MCP, A2A, AG-UI/A2UI, YAML governance | `ai` (`pgvector`) schema, SSE, HTTP | [Ch. 18](#18-multi-agent-ai-copilot-pgvector-semantic-search--protocols-mcp-a2a-ag-ui-a2ui-governance) |
| `src/Clients/` | Storefront, Backoffice, Shell, Trading Desk, Portfolio, Admin MFEs, Playwright E2E | Next.js, Webpack 5 MF, Vitest, Playwright | [Ch. 20](#20-modern-client-architecture-workspaces-module-federation-nextjs-multi-zones--wcag-21-aa), [Ch. 21](#21-cicd-pipelines--multi-layered-testing--architecture-governance) |
| `tests/` | `ArchTests`, `Testing.Shared`, 11 `*UnitTests`, `IntegrationTests` (Aspire + `Respawn`), `BddTests` (`Reqnroll`), `bdd/*.feature` | `ArchUnitNET`, `xUnit`, `Shouldly`, `Bogus`, `Aspire.Hosting.Testing`, `Playwright` | [Ch. 21](#21-cicd-pipelines--multi-layered-testing--architecture-governance) |

---

## Tutorial Chapters

1. [Cloud-Native Orchestration with .NET Aspire & Service Defaults](#1-cloud-native-orchestration-with-net-aspire--service-defaults)
2. [Dynamic Edge Routing with YARP & Aspire Service Discovery](#2-dynamic-edge-routing-with-yarp--aspire-service-discovery)
3. [Microservices Chassis (`Palantir.Platform`) & Convention-Based Endpoint Discovery](#3-microservices-chassis-palantirplatform--convention-based-endpoint-discovery)
4. [Vertical Slice Architecture, DDD, Strongly-Typed IDs & CQRS](#4-vertical-slice-architecture-ddd-strongly-typed-ids--cqrs)
5. [Specification Pattern Bridging API Validation to Domain Invariants](#5-specification-pattern-bridging-api-validation-to-domain-invariants)
6. [Centralized Exception Handling & RFC 9457 `ProblemDetails`](#6-centralized-exception-handling--rfc-9457-problemdetails)
7. [Roslyn Incremental Source Generator (`QueryBinderGenerator`)](#7-roslyn-incremental-source-generator-querybindergenerator)
8. [API Versioning & Feature Flag Management](#8-api-versioning--feature-flag-management)
9. [Zero-Trust AuthN/AuthZ: Keycloak, PKCE & RFC 8693 Token Exchange](#9-zero-trust-authnauthz-keycloak-pkce--rfc-8693-token-exchange)
10. [Dimensional PBAC: `PermissionContext`, `PermissionEvaluator` & `IPermissionSpecification`](#10-dimensional-pbac-permissioncontext-permissionevaluator--ipermissionspecification)
11. [Non-Blocking 4-Sink Channel Auditing & EF Core Interceptors](#11-non-blocking-4-sink-channel-auditing--ef-core-interceptors)
12. [High-Throughput Service-to-Service Communication with gRPC](#12-high-throughput-service-to-service-communication-with-grpc)
13. [Durable Messaging with WolverineFx Outbox, Inbox & Dead-Letter Handling](#13-durable-messaging-with-wolverinefx-outbox-inbox--dead-letter-handling)
14. [Distributed Saga Patterns: Stateful Orchestration & Event Choreography](#14-distributed-saga-patterns-stateful-orchestration--event-choreography)
15. [Event Sourcing, Async Projections & Stateful Virtual Actors (Marten + Orleans)](#15-event-sourcing-async-projections--stateful-virtual-actors-marten--orleans)
16. [Hybrid L1/L2 Caching with FusionCache & PostgreSQL `IDistributedCache`](#16-hybrid-l1l2-caching-with-fusioncache--postgresql-idistributedcache)
17. [Resilience, Rate Limiting & Background Job Scheduling (Quartz.NET)](#17-resilience-rate-limiting--background-job-scheduling-quartznet)
18. [Multi-Agent AI Copilot, `pgvector` Semantic Search & Protocols (MCP, A2A, AG-UI, A2UI, Governance)](#18-multi-agent-ai-copilot-pgvector-semantic-search--protocols-mcp-a2a-ag-ui-a2ui-governance)
19. [API & Event-Driven Documentation (OpenAPI, Scalar, AsyncAPI & EventCatalog)](#19-api--event-driven-documentation-openapi-scalar-asyncapi--eventcatalog)
20. [Modern Client Architecture: Workspaces, Module Federation, Next.js Multi-Zones & WCAG 2.1 AA](#20-modern-client-architecture-workspaces-module-federation-nextjs-multi-zones--wcag-21-aa)
21. [CI/CD Pipelines & Multi-Layered Testing / Architecture Governance](#21-cicd-pipelines--multi-layered-testing--architecture-governance)
22. [Multi-Schema PostgreSQL Isolation, Startup Resilience & Orleans ADO.NET Bootstrapping](#22-multi-schema-postgresql-isolation-startup-resilience--orleans-adonet-bootstrapping)
23. [W3C Distributed Tracing, `TraceContextMiddleware` & Correlation ID Propagation](#23-w3c-distributed-tracing-tracecontextmiddleware--correlation-id-propagation)
24. [Local Matching Engine (`OrderBook`), OHLCV Candlesticks & External Exchange Routing](#24-local-matching-engine-orderbook-ohlcv-candlesticks--external-exchange-routing)
25. [Real-Time SignalR Market Data, Pre-Trade Risk, Portfolio Margin & Regulatory Audit Search](#25-real-time-signalr-market-data-pre-trade-risk-portfolio-margin--regulatory-audit-search)
26. [Microsoft Orleans Virtual Actors: Selection Rationale, Problems Solved & Internals](#26-microsoft-orleans-virtual-actors-selection-rationale-problems-solved--internals)
- [Appendix: Known Caveats & Roadmap](#appendix-known-caveats--roadmap)

---

## 1. Cloud-Native Orchestration with .NET Aspire & Service Defaults

### Why & Problem Solved
In a polyglot trading platform composed of **11 .NET executables** (1 edge gateway + 10 microservices), **4 stateful infrastructure dependencies** (PostgreSQL 16 with `pgvector`, pgAdmin, RabbitMQ with management plugin, and Keycloak 26), and **6 Node.js frontend applications**, manual local orchestration breaks down in four recurring ways:

1. **Cold-Start Race Conditions**: If `OmsService` or `SettlementService` starts before PostgreSQL or RabbitMQ finishes accepting connections, startup initializers crash with transient socket errors—forcing engineers to write brittle `sleep` loops or maintain divergent `docker-compose.yml` + IDE multi-startup profiles.
2. **Port & Connection-String Drift**: Hardcoding `localhost:5001`–`5010` across `appsettings.Development.json` files breaks whenever a developer runs two branches side by side or shifts a port. Similarly, passing secrets and `Keycloak__Url` inconsistently across 11 projects produces subtle environment-only authentication failures.
3. **Telemetry & Resilience Fragmentation**: Without a single baseline project, one service enables OpenTelemetry tracing while another omits Marten/Wolverine `ActivitySource` instrumentation, exposes Kestrel `Server` headers, or leaves `HttpClient` calls without timeouts or retry policies.
4. **Frontend Install Deadlocks**: Triggering `npm install` independently per Aspire Node resource across 6 workspaces sharing a single root `package-lock.json` creates concurrent lock-file contention and race conditions on Windows and Linux alike.

### How Palantir Solves It
Palantir splits orchestration from runtime cross-cutting defaults across two dedicated Aspire projects:

```mermaid
flowchart LR
    subgraph Infra["Docker Containers (AppHost)"]
        PG["pgvector/pgvector:pg16<br/>(PalantirDb + pgAdmin)"]
        RMQ["RabbitMQ + Management"]
        KC["Keycloak 26 (:8080)<br/>--import-realm"]
    end

    subgraph Backend["11 .NET Executables"]
        SVC["10 Domain Services<br/>(.AddServiceDefaults + .MapDefaultEndpoints)"]
        GW["Palantir.Gateway"]
    end

    subgraph UI["6 Frontend Workspaces (AddFrontendUi)"]
        MFE["trading-desk (:3001) · portfolio (:3002) · admin (:3003)"]
        SH["shell (:3000)"]
        ZONES["backoffice (:3101) · storefront (:3100)"]
    end

    PG -->|WaitFor| SVC
    RMQ -->|WaitFor| SVC
    KC -->|Keycloak__Url| SVC & GW
    SVC -->|WithReference| GW
    GW -->|NEXT_PUBLIC_GATEWAY_URL| UI
    KC -->|NEXT_PUBLIC_KEYCLOAK_URL| UI
```

- **Declarative Topology & Dependency Ordering ([`Palantir.AppHost/Program.cs`](../src/Aspire/Palantir.AppHost/Program.cs))**:
  - Declares a single `pgvector/pgvector:pg16` database (`PalantirDb`) with persistent volume and `WithPgAdmin()`, a RabbitMQ broker with `WithManagementPlugin()`, and a `quay.io/keycloak/keycloak:26.0` container pinned to `:8080` that bind-mounts [`deploy/keycloak/palantir-realm.json`](../deploy/keycloak/palantir-realm.json) and executes `start-dev --import-realm`.
  - Wires `.WaitFor(palantirDb)` and `.WaitFor(rabbitmq)` onto every service—and additionally `.WaitFor(localEngine)` onto `oms-service`—so Aspire delays dependent process startup until readiness gates clear.
  - Propagates `Keycloak__Url` into all 10 microservices and the gateway, forwards `AiProvider:*` configuration keys (`ApiKey`, `Endpoint`, `ChatModel`, `EmbeddingModel`) into `ai-assistant-service`, and exposes all 6 Node apps through a single `AddFrontendUi(name, appFolder, port)` helper that injects `PORT`, `NEXT_PUBLIC_GATEWAY_URL`, `NEXT_PUBLIC_KEYCLOAK_URL`, `MFE_SHELL_URL`, and `BACKOFFICE_URL` while intentionally delegating `npm install` to a one-time pre-step to avoid multi-workspace install races.
- **Uniform Runtime Defaults ([`Palantir.ServiceDefaults/Extensions.cs`](../src/Aspire/Palantir.ServiceDefaults/Extensions.cs))**:
  - Every executable invokes `builder.AddServiceDefaults()` to disable the Kestrel `Server` response header (`options.AddServerHeader = false`), configure OpenTelemetry logging/metrics/tracing across `Palantir.*`, `Wolverine`, `Marten`, `Npgsql`, `ZiggyCreatures.Caching.Fusion`, and `Microsoft.Orleans.*` sources (while filtering noisy `/health` and `/alive` spans), register a `self` liveness health check, enable `AddServiceDiscovery()`, register OpenAPI/Scalar defaults, and attach `AddStandardResilienceHandler()` + `AddServiceDiscovery()` to `ConfigureHttpClientDefaults`.
  - Calling `app.MapDefaultEndpoints()` uniformly exposes `/health`, `/alive` (filtered to `live`-tagged checks), and Scalar/OpenAPI middleware.
- **Design Trade-Off**: Running all 10 services against one shared PostgreSQL instance (`PalantirDb`) and one RabbitMQ container dramatically lowers local RAM/CPU overhead and simplifies integration testing, while logical isolation is preserved through schema-per-service separation (covered in [Chapter 22](#22-multi-schema-postgresql-isolation-startup-resilience--orleans-adonet-bootstrapping)).

### Step-by-Step Code Walkthrough
1. **Provision Containers** in [`src/Aspire/Palantir.AppHost/Program.cs`](../src/Aspire/Palantir.AppHost/Program.cs#L7-L27): PostgreSQL uses `pgvector/pgvector:pg16` with a data volume and `pgAdmin`; Keycloak mounts [`deploy/keycloak/palantir-realm.json`](../deploy/keycloak/palantir-realm.json) with `--import-realm`.
2. **Wire Service Dependencies & Health Ordering** ([`Program.cs`](../src/Aspire/Palantir.AppHost/Program.cs#L52-L60)):

```csharp
// src/Aspire/Palantir.AppHost/Program.cs
var omsService = builder.AddProject<Projects.Palantir_OmsService>(AspireResourceNames.OmsService)
    .WithReference(palantirDb)
    .WithReference(rabbitmq)
    .WithReference(localEngine)
    .WithReference(externalGateway)
    .WithEnvironment("Keycloak__Url", keycloakHttp)
    .WaitFor(palantirDb)
    .WaitFor(rabbitmq)
    .WaitFor(localEngine);
```

3. **Apply Cross-Cutting Service Defaults** ([`Extensions.cs`](../src/Aspire/Palantir.ServiceDefaults/Extensions.cs#L17-L36)):

```csharp
// src/Aspire/Palantir.ServiceDefaults/Extensions.cs
public static IHostApplicationBuilder AddServiceDefaults(this IHostApplicationBuilder builder)
{
    if (builder is WebApplicationBuilder webBuilder)
    {
        webBuilder.WebHost.ConfigureKestrel(options => options.AddServerHeader = false);
    }

    builder.ConfigureOpenTelemetry();
    builder.AddDefaultHealthChecks();
    builder.Services.AddServiceDiscovery();
    builder.Services.AddDefaultOpenApi();

    builder.Services.ConfigureHttpClientDefaults(http =>
    {
        http.AddStandardResilienceHandler();
        http.AddServiceDiscovery();
    });

    return builder;
}
```

### Hands-On Recipe: Add a New Microservice to Aspire
1. Add a resource constant to `AspireResourceNames` in [`src/BuildingBlocks/Palantir.Constants/SystemConstants.cs`](../src/BuildingBlocks/Palantir.Constants/SystemConstants.cs#L3-L33).
2. In your new service's `Program.cs`, call `builder.AddServiceDefaults()` at startup and `app.MapDefaultEndpoints()` before `app.Run()`.
3. Register the project in [`src/Aspire/Palantir.AppHost/Program.cs`](../src/Aspire/Palantir.AppHost/Program.cs):
```csharp
var analyticsService = builder.AddProject<Projects.Palantir_AnalyticsService>("analytics-service")
    .WithReference(palantirDb)
    .WithReference(rabbitmq)
    .WithEnvironment("Keycloak__Url", keycloakHttp)
    .WaitFor(palantirDb)
    .WaitFor(rabbitmq);
```
4. Add `.WithReference(analyticsService)` to `gateway` so `Palantir.Gateway` receives its Aspire service discovery keys.

---

## 2. Dynamic Edge Routing with YARP & Aspire Service Discovery

### Why & Problem Solved
In a dynamic orchestrated environment, Aspire assigns ephemeral local ports to all 10 downstream microservices on every startup. Exposing 10 separate origins directly to browser SPAs, SignalR clients, and AI agents introduces severe operational problems:

1. **Browser CORS & Mixed-Origin Explosion**: Every microfrontend (`:3000`–`:3003`, `:3100`–`:3101`) would need to track 10 changing backend ports and maintain 10 independent CORS preflight policies.
2. **Protocol Diversity at the Edge**: Trading clients concurrently use standard JSON REST (`/api/v1/orders/*`), real-time SignalR WebSockets/long-polling (`/hubs/marketdata/*`), MCP tool endpoints (`/mcp/*`), and Server-Sent Events (`/api/v1/ai/stream`). Routing these manually via custom `HttpClient` controllers breaks streaming backpressure and WebSocket upgrade headers.
3. **Configuration Fragility**: Hardcoding container/loopback URLs inside reverse proxy config breaks across local Aspire runs, integration test harnesses (`AspireAppFixture`), and production Kubernetes DNS.

### How Palantir Solves It
[`Palantir.Gateway`](../src/Gateway/Palantir.Gateway/Program.cs) establishes a single stateless edge ingress powered by **YARP (`Yarp.ReverseProxy`)** combined with a custom Aspire configuration bridge:

- **Logical Cluster Addressing**: [`src/Gateway/Palantir.Gateway/appsettings.json`](../src/Gateway/Palantir.Gateway/appsettings.json) defines declarative route-to-cluster mappings using logical service names (e.g., `http://oms-service`, `http://market-data-service`, `http://ai-assistant-service`) that match `AspireResourceNames`. YARP natively proxies HTTP/1.1, HTTP/2, WebSockets (SignalR), and SSE streams without buffering responses.
- **Startup Service Discovery Resolution**: [`AspireServiceDiscoveryDestinationResolver`](../src/Gateway/Palantir.Gateway/AspireServiceDiscoveryDestinationResolver.cs) implements YARP's `IDestinationResolver`. When YARP materializes cluster destinations, the resolver inspects `services:{host}:http:0`, `services:{host}:https:0`, and `services:{host}:default:0` injected by Aspire's `.WithReference(...)` bindings, rewriting logical cluster addresses into live concrete endpoints.
- **Unified Edge Security & CORS**: `Palantir.Gateway` wires `AddPalantirCaching`, `AddPalantirSecurity`, `AddPalantirJwtAuthentication`, and the `AllowMicroUI` CORS policy (allowing `:3000`–`:3003` and `:3100`–`:3101` with `AllowCredentials()` for SignalR and cookie/token flows) ahead of `app.MapReverseProxy()`.
- **Design Trade-Off & Current Implementation Boundary**: `AspireServiceDiscoveryDestinationResolver` resolves destination addresses once using `NullChangeToken.Singleton` and does not register `AddPalantirRateLimiting()` on the gateway itself (rate limiting runs on each downstream service via `Palantir.Platform`). For multi-replica horizontal scaling or edge-level throttling, the resolver would need `IOptionsMonitor` / dynamic change tokens and gateway-tier rate limiting.

### Step-by-Step Code Walkthrough
1. **Declare Routes & Logical Clusters** in [`src/Gateway/Palantir.Gateway/appsettings.json`](../src/Gateway/Palantir.Gateway/appsettings.json#L21-L160): routes map `/api/v1/orders/{**catch-all}` -> `oms-cluster` (`http://oms-service`), `/hubs/marketdata/{**catch-all}` -> `market-cluster`, `/mcp/{**catch-all}` -> `ai-cluster`, etc.
2. **Resolve Logical Hosts from Aspire Config** in [`AspireServiceDiscoveryDestinationResolver.cs`](../src/Gateway/Palantir.Gateway/AspireServiceDiscoveryDestinationResolver.cs#L17-L49):

```csharp
// src/Gateway/Palantir.Gateway/AspireServiceDiscoveryDestinationResolver.cs
if (Uri.TryCreate(dest.Address, UriKind.Absolute, out var uri))
{
    var host = uri.Host;
    var resolvedUrl = _configuration[$"services:{host}:http:0"]
                      ?? _configuration[$"services:{host}:https:0"]
                      ?? _configuration[$"services:{host}:default:0"];

    if (!string.IsNullOrEmpty(resolvedUrl))
    {
        resolved[key] = new DestinationConfig
        {
            Address = resolvedUrl,
            Health = dest.Health,
            Metadata = dest.Metadata,
            Host = dest.Host
        };
        continue;
    }
}
```

3. **Enable CORS for All Microfrontends** in [`Palantir.Gateway/Program.cs`](../src/Gateway/Palantir.Gateway/Program.cs#L18-L46): `AllowMicroUI` permits `:3000`–`:3003` and `:3100`–`:3101` with credentials.

### Hands-On Recipe: Expose a New Service Route Through the Gateway
1. In `Palantir.AppHost/Program.cs`, chain `.WithReference(yourService)` onto `gateway`.
2. Add a route and cluster entry in [`src/Gateway/Palantir.Gateway/appsettings.json`](../src/Gateway/Palantir.Gateway/appsettings.json):
```json
"Routes": {
  "analytics-route": {
    "ClusterId": "analytics-cluster",
    "Match": { "Path": "/api/v1/analytics/{**catch-all}" },
    "Transforms": [{ "PathPattern": "/api/v1/analytics/{**catch-all}" }]
  }
},
"Clusters": {
  "analytics-cluster": {
    "Destinations": {
      "destination1": { "Address": "http://analytics-service" }
    }
  }
}
```

---

## 3. Microservices Chassis (`Palantir.Platform`) & Convention-Based Endpoint Discovery

### Why & Problem Solved
Across 10 independent bounded-context microservices, every HTTP service requires identical infrastructure plumbing: JWT validation, dimensional authorization, hybrid caching, RFC 9457 error serialization, API versioning, feature flags, FluentValidation registration, trace-context capture, bounded auditing, health readiness probes, and rate limiting.

Copy-pasting 100+ lines of DI and middleware registration across 10 `Program.cs` files causes **configuration drift** and **middleware ordering bugs** (for instance, calling `UseAuthorization()` before `UseAuthentication()`, or mapping endpoints before `UseExceptionHandler()`). Similarly, requiring manual `app.MapEndpoint<T>()` calls for every new vertical slice invites merge conflicts in `Program.cs` and leaks `public` endpoint classes into service assemblies.

### How Palantir Solves It
[`Palantir.Platform`](../src/BuildingBlocks/Palantir.Platform/) implements a two-call **Microservices Chassis** (`AddPalantirChassis` + `UsePalantirChassis`) paired with convention-based Scrutor endpoint scanning:

```mermaid
flowchart LR
    REQ["HTTP Request"] --> TCM["TraceContextMiddleware<br/>(X-Correlation-Id + Activity Baggage)"]
    TCM --> EXC["UsePalantirExceptionHandler<br/>(DomainSpecificationException -> 400)"]
    EXC --> AUTH["UseAuthentication + UseAuthorization<br/>(Keycloak JWT + PBAC Evaluator)"]
    AUTH --> RL["UsePalantirRateLimiting<br/>(100 req/60s Partitioned)"]
    RL --> EP["MapEndpoints (/api/v1/...)<br/>(Scrutor-discovered internal sealed IEndpoint)"]
```

- **Unified DI Registration (`AddPalantirChassis`)**: In [`ServiceChassisExtensions.cs`](../src/BuildingBlocks/Palantir.Platform/ServiceChassisExtensions.cs#L22-L47), one call wires `AddPalantirCaching`, `AddPalantirSecurity`, `AddPalantirJwtAuthentication`, `AddPalantirProblemDetails`, `AddPalantirApiVersioning`, `AddPalantirFeatureFlags`, `AddPalantirValidators(serviceAssembly)`, `AddEndpoints(serviceAssembly)`, `ITraceContextAccessor`, `AddPalantirAuditing`, `AddPalantirHealthChecks`, and `AddPalantirRateLimiting`.
- **Ordered Middleware Pipeline (`UsePalantirChassis`)**: [`UsePalantirChassis`](../src/BuildingBlocks/Palantir.Platform/ServiceChassisExtensions.cs#L49-L59) guarantees exact middleware ordering: `TraceContextMiddleware` -> `UsePalantirExceptionHandler()` -> `UseAuthentication()` -> `UseAuthorization()` -> `UsePalantirRateLimiting()` -> `MapEndpoints(app.NewV1ApiVersionSet(), resourceName)`.
- **Non-Public Assembly Scanning & Route Conventions**: [`EndpointExtensions.cs`](../src/BuildingBlocks/Palantir.Platform/Endpoints/EndpointExtensions.cs#L43-L132) uses **Scrutor** with `publicOnly: false` so every slice endpoint can stay `internal sealed` (enforced by `Palantir.ArchTests`) while still being discovered automatically. Generic `IEndpoint<TResult, ...>` contracts and `ProducesPost<T>` / `ProducesGet<T>` / `ProducesPut` / `ProducesDelete` helpers standardize OpenAPI status codes, while `WithIdempotency()` attaches `IdempotencyEndpointFilter`.
- **Current Implementation Boundary**: `IdempotencyEndpointFilter` ([`EndpointExtensions.cs`](../src/BuildingBlocks/Palantir.Platform/Endpoints/EndpointExtensions.cs#L134-L145)) currently propagates `X-Request-Id` from request to response headers without caching or deduplicating replay payloads in `IKeyValueStore`.

### Step-by-Step Code Walkthrough
1. **Boot the Chassis** in [`ServiceChassisExtensions.cs`](../src/BuildingBlocks/Palantir.Platform/ServiceChassisExtensions.cs#L20-L55):

```csharp
// src/BuildingBlocks/Palantir.Platform/ServiceChassisExtensions.cs
public static WebApplicationBuilder AddPalantirChassis(
    this WebApplicationBuilder builder,
    Assembly serviceAssembly)
{
    var connectionString = builder.Configuration.GetConnectionString(AspireResourceNames.PalantirDb)
                           ?? "Host=localhost;Database=PalantirDb;Username=postgres;Password=postgres";

    builder.Services.AddPalantirCaching(connectionString);
    builder.Services.AddPalantirSecurity(keycloakUrl);
    builder.Services.AddPalantirJwtAuthentication(builder.Configuration);
    builder.Services.AddPalantirProblemDetails();
    builder.Services.AddPalantirApiVersioning();
    builder.Services.AddPalantirFeatureFlags();
    builder.Services.AddPalantirValidators(serviceAssembly);
    builder.Services.AddEndpoints(serviceAssembly);
    builder.Services.AddPalantirAuditing(connectionString);
    builder.Services.AddPalantirHealthChecks(connectionString);
    builder.Services.AddPalantirRateLimiting();
    return builder;
}
```

2. **Auto-Discover `IEndpoint` Slices** in [`EndpointExtensions.cs`](../src/BuildingBlocks/Palantir.Platform/Endpoints/EndpointExtensions.cs#L43-L89): `AddEndpoints` scans `publicOnly: false` so endpoints can stay `internal sealed`, and `MapEndpoints` binds them into the `V1` versioned route group.

### Hands-On Recipe: Create a Convention-Compliant Minimal API Endpoint
1. Create a `sealed` class implementing `IEndpoint` inside `Features/<Area>/<Action>/` (required by `Palantir.ArchTests`):
```csharp
internal sealed class PingAnalyticsEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapGet("/analytics/ping", () => TypedResults.Ok(new { status = "ok" }))
            .ProducesGet<object>()
            .WithTags("Analytics")
            .MapToApiVersion(ApiVersioningExtensions.V1)
            .RequireAuthorization();
    }
}
```
2. Nothing else is required in `Program.cs`—`AddPalantirChassis(typeof(Program).Assembly)` and `UsePalantirChassis()` discover and map it automatically at `/api/v1/analytics/ping`.

---

## 4. Vertical Slice Architecture, DDD, Strongly-Typed IDs & CQRS

### Why & Problem Solved
Traditional horizontal layering (`Controllers/` -> `Services/` -> `Repositories/` -> `Models/`) scatters a single business use case across four or five directories, creates bloated "god service" classes with dozens of injected dependencies, and invites **primitive obsession**—where passing `(Guid orderId, Guid clientId)` or `(decimal price, decimal quantity)` in the wrong parameter order compiles cleanly and silently corrupts financial trades.

Conversely, scattering domain invariants across anemic DTOs and CRUD handlers allows invalid order state transitions (such as filling an already cancelled order or computing negative remaining quantities) whenever a new channel (HTTP, gRPC, or RabbitMQ) writes to the aggregate.

### How Palantir Solves It
Palantir organizes domain modeling and feature delivery around three tightly reinforced patterns:

- **Zero-Dependency Domain Core ([`Palantir.SharedKernel`](../src/BuildingBlocks/Palantir.SharedKernel/))**:
  - **Vogen Strongly-Typed Identifiers** ([`Identifiers.cs`](../src/BuildingBlocks/Palantir.SharedKernel/Identifiers.cs)): Compile-time value objects (`OrderId`, `ClientId`, `SymbolId`, `TradeId`, `AccountId`, `PositionId`) enforce validation rules at construction (`Guid.Empty` or whitespace throws `Vogen.ValueObjectValidationException`) and eliminate argument-order mix-ups at compile time.
  - **Financial Value Objects & Rich Aggregates** ([`TradingValueObjects.cs`](../src/BuildingBlocks/Palantir.SharedKernel/TradingValueObjects.cs), [`Aggregates/Order.cs`](../src/BuildingBlocks/Palantir.SharedKernel/Aggregates/Order.cs), [`Aggregates/Trade.cs`](../src/BuildingBlocks/Palantir.SharedKernel/Aggregates/Trade.cs)): `Order` encapsulates its `Trade` child collection, guards every state transition (`ApproveRisk`, `ApplyExecution`, `Cancel`, `Reject`, `Expire`) against `IsTerminal`, maintains weighted-average fill pricing across partial fills, and emits typed `IDomainEvent` records (`OrderCreatedDomainEvent`, `OrderExecutionAppliedDomainEvent`, etc.). `ArchitectureInvariantsTests` and `ArchitectureTests` verify `SharedKernel` has zero infrastructure references (`Palantir.Platform`, `Npgsql`, `Marten`, `WolverineFx`).
- **Feature-First Vertical Slices (`Features/`)**: Every service colocates its HTTP endpoint (`IEndpoint`), request/command DTO, FluentValidation/Specification rules, and handler inside `Features/<Resource>/<Action>/` (e.g., [`CreateOrderFeature.cs`](../src/Services/Oms/Palantir.OmsService/Features/Orders/Create/CreateOrderFeature.cs)), enforced via `ArchUnitNET` rules in [`ArchitectureTests.cs`](../tests/Palantir.ArchTests/ArchitectureTests.cs#L62-L102).
- **Lightweight CQRS**: Write paths dispatch commands through Wolverine's in-process mediator (`IMessageBus.InvokeAsync<T>(command)`), while read paths (`GetBlotterOrdersFeature`, `GetOrderFeature`, `ListAuditLogsFeature`) query Marten document projections or `AsNoTracking()` EF Core projections directly without passing through write aggregates.

### Step-by-Step Code Walkthrough
1. **Strongly-Typed Identifiers** in [`Identifiers.cs`](../src/BuildingBlocks/Palantir.SharedKernel/Identifiers.cs#L5-L31):

```csharp
// src/BuildingBlocks/Palantir.SharedKernel/Identifiers.cs
[ValueObject<Guid>]
public readonly partial struct OrderId
{
    private static Validation Validate(Guid value) =>
        value != Guid.Empty ? Validation.Ok : Validation.Invalid("OrderId cannot be empty.");
}

[ValueObject<string>]
public readonly partial struct SymbolId
{
    private static Validation Validate(string value) =>
        !string.IsNullOrWhiteSpace(value) ? Validation.Ok : Validation.Invalid("SymbolId cannot be empty.");
}
```

2. **Aggregate State Transitions & Domain Events** in [`Aggregates/Order.cs`](../src/BuildingBlocks/Palantir.SharedKernel/Aggregates/Order.cs#L84-L121): `Order.ApplyExecution` validates terminal state and remaining quantity, records a `Trade`, recalculates weighted average fill price, transitions between `PartiallyFilled` and `Filled`, and raises `OrderExecutionAppliedDomainEvent`.

### Hands-On Recipe: Add a New Vertical Slice Command
1. Create `src/Services/Oms/Palantir.OmsService/Features/Orders/Pause/PauseOrderFeature.cs`.
2. Define `public sealed record PauseOrderCommand(Guid OrderId, string Reason);`.
3. Define `internal sealed class PauseOrderHandler` + `internal sealed class PauseOrderEndpoint : IEndpoint`.
4. Dispatch via Wolverine in `MapEndpoint`: `await bus.InvokeAsync<OrderStateSnapshot>(command, ct)`.

---

## 5. Specification Pattern Bridging API Validation to Domain Invariants

### Why & Problem Solved
In distributed trading systems, orders and commands enter through multiple entry points: HTTP Minimal APIs, gRPC calls, Orleans grain methods, and asynchronous RabbitMQ handlers. When teams place validation solely in HTTP FluentValidation classes (`AbstractValidator<T>`), two dangerous failures emerge:

1. **Rule Divergence**: Over time, the HTTP validator checks `Price > 0` for `Limit` orders while the domain handler or aggregate checks a subtly different rule, producing inconsistent behavior across transports.
2. **Non-HTTP Bypass**: Commands arriving over Wolverine message queues or gRPC completely bypass ASP.NET Core endpoint filters—allowing malformed or unguarded payloads straight into domain state if invariants are not re-evaluated in the handler/domain layer.
3. **Short-Circuiting UX**: Naive `if (...) throw` domain guards abort on the very first failure, forcing callers to fix one field per round-trip instead of receiving all violated rules at once.

### How Palantir Solves It
Palantir bridges HTTP edge validation and domain invariant enforcement using one shared contract in [`Specifications.cs`](../src/BuildingBlocks/Palantir.SharedKernel/Specifications.cs#L76-L195) plus lightweight adapters in `Palantir.Platform`:

```mermaid
flowchart LR
    SPEC["IValidationSpecification&lt;T&gt;<br/>(RuleName, ErrorMessage, IsSatisfiedBy)<br/>+ .And() / .Or() / .Not()"]
    SPEC -->|SpecificationValidator&lt;T&gt;| FV["FluentValidation Filter<br/>(.WithValidation&lt;T&gt;)"]
    SPEC -->|Direct Filter| SF["Specification Filter<br/>(.WithSpecificationValidation&lt;T&gt;)"]
    SPEC -->|Domain / Handler Guard| DOM["command.EnsureSatisfies(specs)<br/>throws DomainSpecificationException"]
    FV -->|HTTP 400| ERR["ValidationProblemDetails"]
    SF -->|HTTP 400| ERR
    DOM -->|IExceptionHandler| ERR
```

- **Composable, Non-Short-Circuiting Specifications**: `ValidationSpecification<T>` defines `RuleName`, `ErrorMessage`, and `IsSatisfiedBy(T)`. Combinators (`.And()`, `.Or()`, `.Not()`) compose rules declaratively, while `entity.Validate(params IValidationSpecification<T>[])` evaluates **every** specification without short-circuiting and aggregates all `ValidationFailure`s into a `ValidationResult`. Calling `entity.EnsureSatisfies(...)` throws `DomainSpecificationException` with the full failure list.
- **Dual HTTP Integration**: [`SpecificationValidatorAdapter.cs`](../src/BuildingBlocks/Palantir.Platform/Validation/SpecificationValidatorAdapter.cs) and [`FluentValidationExtensions.cs`](../src/BuildingBlocks/Palantir.Platform/Validation/FluentValidationExtensions.cs) expose `SpecificationValidator<T>` (adding `UseSpecification(spec)` inside `AbstractValidator<T>` for `.WithValidation<T>()`) as well as `.WithSpecificationValidation<T>(...)` for zero-FluentValidation endpoints.
- **Current Implementation Boundary**: Alongside `IValidationSpecification<T>`, [`Specifications.cs`](../src/BuildingBlocks/Palantir.SharedKernel/Specifications.cs#L5-L71) also defines an EF query `Specification<T>` / `SpecificationEvaluator.GetQuery` whose `Includes.Aggregate` line ([line 53](../src/BuildingBlocks/Palantir.SharedKernel/Specifications.cs#L53)) is currently a no-op stub because `Palantir.SharedKernel` intentionally avoids referencing Entity Framework Core.

### Step-by-Step Code Walkthrough
1. **Define Reusable Specifications** in [`CreateOrderFeature.cs`](../src/Services/Oms/Palantir.OmsService/Features/Orders/Create/CreateOrderFeature.cs#L30-L51):

```csharp
// src/Services/Oms/Palantir.OmsService/Features/Orders/Create/CreateOrderFeature.cs
public sealed class LimitOrderPriceSpecification : ValidationSpecification<CreateOrderCommand>
{
    public override string RuleName => nameof(CreateOrderCommand.Price);
    public override string ErrorMessage => "Limit and StopLimit orders require a positive price.";
    public override bool IsSatisfiedBy(CreateOrderCommand cmd) =>
        cmd.Type is not (OrderType.Limit or OrderType.StopLimit) || cmd.Price > 0;
}
```

2. **Bind to the HTTP Edge** via `SpecificationValidator<T>` and `.WithValidation<CreateOrderCommand>()`:

```csharp
public sealed class CreateOrderValidator : SpecificationValidator<CreateOrderCommand>
{
    public CreateOrderValidator()
    {
        RuleFor(x => x.ClientId).NotEmpty();
        UseSpecification(new OrderSymbolSpecification());
        UseSpecification(new OrderQuantitySpecification());
        UseSpecification(new LimitOrderPriceSpecification());
    }
}
```

3. **Enforce the Same Specs in the Handler/Domain** ([`CreateOrderFeature.cs`](../src/Services/Oms/Palantir.OmsService/Features/Orders/Create/CreateOrderFeature.cs#L68-L78)):

```csharp
private static readonly IValidationSpecification<CreateOrderCommand>[] DomainSpecs =
[
    new OrderSymbolSpecification(),
    new OrderQuantitySpecification(),
    new LimitOrderPriceSpecification()
];

public async Task<OrderStateSnapshot> Handle(CreateOrderCommand command, CancellationToken ct)
{
    command.EnsureSatisfies(DomainSpecs); // Protects HTTP + Wolverine bus callers alike
    ...
}
```

### Hands-On Recipe: Write & Compose a New Specification Rule
1. Create a specification class inheriting `ValidationSpecification<TRequest>` inside your vertical slice.
2. Optionally compose multiple specs with `.And(...)`, `.Or(...)`, or `.Not()` (e.g., `new PositivePriceSpec().And(new MaxNotionalSpec())`).
3. Register it in your `sealed class <Feature>Validator : SpecificationValidator<TRequest>` via `UseSpecification(spec)` **and** attach `.WithValidation<TRequest>()` on the endpoint.
4. Call `request.EnsureSatisfies(spec)` at the start of your handler so internal Wolverine/gRPC callers enforce the identical rule.

---

## 6. Centralized Exception Handling & RFC 9457 `ProblemDetails`

### Why & Problem Solved
When validation or domain guards fail across a fleet of 10 microservices, unstandardized error handling leads to inconsistent client contracts: edge filters return `ValidationProblemDetails` while domain handlers throw raw `500 Internal Server Error` stack traces—leaking internal class names, SQL details, or forcing frontend clients to write brittle per-service error parsers without a `traceId` to correlate incidents in OpenTelemetry logs.

### How Palantir Solves It
[`ProblemDetailsExtensions.cs`](../src/BuildingBlocks/Palantir.Platform/Exceptions/ProblemDetailsExtensions.cs) unifies error translation across every service wired into `Palantir.Platform`:

- **Ordered `IExceptionHandler` Chain**: `AddPalantirProblemDetails()` registers `DomainSpecificationExceptionHandler` ahead of ASP.NET Core's fallback exception handling. Whenever `EnsureSatisfies(...)` raises `DomainSpecificationException`, the handler groups `Failures` by `RuleName` and writes an HTTP `400 Bad Request` `ValidationProblemDetails` payload whose JSON structure is identical to FluentValidation edge failures.
- **RFC 9457 Enrichment**: `CustomizeProblemDetails` automatically attaches `Instance` (`"{Method} {Path}"`), `traceId` (sourced from `Activity.Current?.Id ?? httpContext.TraceIdentifier`), and `timestamp` (`DateTimeOffset.UtcNow`) to every ProblemDetails response across all status codes.
- **Chassis Enforcement**: `UsePalantirChassis()` calls `UsePalantirExceptionHandler()` immediately after `TraceContextMiddleware`, ensuring even security and rate-limiting middleware errors inherit consistent telemetry metadata without duplicating `try/catch` boilerplate in endpoints.

### Step-by-Step Code Walkthrough
1. `AddPalantirChassis` registers `AddPalantirProblemDetails()`, and `UsePalantirChassis` activates `app.UseExceptionHandler()`.
2. When `EnsureSatisfies(...)` throws `DomainSpecificationException`, [`DomainSpecificationExceptionHandler`](../src/BuildingBlocks/Palantir.Platform/Exceptions/ProblemDetailsExtensions.cs#L36-L61) intercepts it:

```csharp
// src/BuildingBlocks/Palantir.Platform/Exceptions/ProblemDetailsExtensions.cs
var errors = specException.Failures
    .GroupBy(f => f.RuleName)
    .ToDictionary(g => g.Key, g => g.Select(f => f.ErrorMessage).ToArray());

var problem = new ValidationProblemDetails(errors)
{
    Status = StatusCodes.Status400BadRequest,
    Title = "Domain specification validation failed."
};
httpContext.Response.StatusCode = StatusCodes.Status400BadRequest;
await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
```

### Hands-On Recipe: Map a Custom Domain Exception to HTTP 409/422
1. Implement `IExceptionHandler` in `Palantir.Platform/Exceptions/` (e.g., `OrderStateConflictExceptionHandler`) returning `StatusCodes.Status409Conflict`.
2. Register `services.AddExceptionHandler<OrderStateConflictExceptionHandler>();` inside `AddPalantirProblemDetails()` before the fallback handler.

---

## 7. Roslyn Incremental Source Generator (`QueryBinderGenerator`)

### Why & Problem Solved
Minimal API endpoints accepting rich query-string filters (symbol, status, date ranges, limits, client IDs) traditionally face an awkward choice: either declare a long parameter list on every `MapGet` lambda, or rely on runtime reflection model-binding (`[AsParameters]` / custom `BindAsync`) that adds reflection overhead and defers binding mistakes to runtime. Furthermore, shipping heavy Roslyn dependencies inside runtime service assemblies bloats container images.

### How Palantir Solves It
Palantir separates compile-time generation from runtime markers across two lightweight projects:

- **Zero-Runtime-Overhead Marker Abstractions ([`Palantir.Generators.Abstractions`](../src/BuildingBlocks/Palantir.Generators.Abstractions/Attributes.cs))**: Exposes `[QueryBindable]` and `[QueryParamName("key")]` with zero Roslyn references so domain/API projects can annotate query DTOs cleanly.
- **Compile-Time Incremental Analyzer ([`QueryBinderGenerator.cs`](../src/BuildingBlocks/Palantir.Generators/QueryBinderGenerator.cs))**: Implements `IIncrementalGenerator`, filtering syntax nodes cheaply for classes with attributes (`predicate`), inspecting semantic models (`transform`), and emitting `<ClassName>BinderExtensions.FromQuery(IQueryCollection)` static extension methods at compile time for `string`, `int`, `decimal`, `long`, `bool`, and `Guid` (including nullable variants), falling back to lowercased property names when `[QueryParamName]` is omitted.
- **Current Implementation Boundary**: While `Palantir.Generators` is fully built and tested in the solution, no active service endpoint currently decorates a query DTO with `[QueryBindable]` (current query endpoints bind route/query parameters directly via Minimal API parameters).

### Step-by-Step Code Walkthrough
1. **Mark a Query DTO** with `[QueryBindable]` and optional `[QueryParamName("key")]`.
2. **Compile-Time Code Generation** in [`QueryBinderGenerator.cs`](../src/BuildingBlocks/Palantir.Generators/QueryBinderGenerator.cs#L13-L25):

```csharp
// src/BuildingBlocks/Palantir.Generators/QueryBinderGenerator.cs
var classDeclarations = context.SyntaxProvider
    .CreateSyntaxProvider(
        predicate: static (s, _) => s is ClassDeclarationSyntax c && c.AttributeLists.Count > 0,
        transform: static (ctx, _) => GetSemanticTargetForGeneration(ctx))
    .Where(static m => m is not null);
```

### Hands-On Recipe: Bind a Query Object with `[QueryBindable]`
1. Reference `Palantir.Generators.Abstractions` and add `<ProjectReference Include="...\Palantir.Generators.csproj" OutputItemType="Analyzer" ReferenceOutputAssembly="false" />`.
2. Annotate your query class:
```csharp
[QueryBindable]
public sealed class BlotterFilterQuery
{
    public string? Symbol { get; set; }
    [QueryParamName("max_rows")] public int? Limit { get; set; }
}
```
3. Inside your `IEndpoint`, parse directly with zero reflection: `var filter = BlotterFilterQueryBinderExtensions.FromQuery(httpContext.Request.Query);`.

---

## 8. API Versioning & Feature Flag Management

### Why & Problem Solved
Trading platforms evolve under strict backward-compatibility guarantees: external institutional clients pinned to `/api/v1/...` cannot break when v2 contracts roll out, while operations teams need instantaneous runtime kill-switches (for example, disabling external exchange routing or switching to the simulated exchange connector) without recompiling, rebuilding containers, or triggering rolling pod restarts.

### How Palantir Solves It
- **Dual-Channel API Versioning ([`ApiVersioningExtensions.cs`](../src/BuildingBlocks/Palantir.Platform/Endpoints/ApiVersioningExtensions.cs))**: Configures `Asp.Versioning` with `DefaultApiVersion = V1`, `AssumeDefaultVersionWhenUnspecified = true`, `ReportApiVersions = true`, and a combined `UrlSegmentApiVersionReader` + `HeaderApiVersionReader("api-version")`. `EndpointExtensions.MapEndpoints` binds every service's endpoints under `/api/v{version:apiVersion}` using `app.NewV1ApiVersionSet()`, giving every endpoint uniform version negotiation and OpenAPI grouping automatically.
- **Endpoint-Filter & Service-Level Feature Flags ([`FeatureFlagExtensions.cs`](../src/BuildingBlocks/Palantir.Platform/FeatureFlags/FeatureFlagExtensions.cs))**: Registers `Microsoft.FeatureManagement` globally inside `AddPalantirChassis`. Any Minimal API route can attach `.RequireFeature("FlagName")`, which evaluates `IFeatureManager.IsEnabledAsync(featureName)` per request and short-circuits disabled routes with HTTP `404 Not Found`. Domain services can also inject `IFeatureManager` directly—for example, `SimulatedVenueConnector` in [`ExchangeConnectors.cs`](../src/Services/Execution/Palantir.ExternalGatewayService/Connectors/ExchangeConnectors.cs#L59-L80) gates simulated external fills behind `"ExternalExchangeSimulator"`.

### Step-by-Step Code Walkthrough
1. `EndpointExtensions.MapEndpoints` groups every service endpoint under `/api/v{version:apiVersion}` using `app.NewV1ApiVersionSet()`.
2. Endpoints declare `.MapToApiVersion(ApiVersioningExtensions.V1)` and optionally `.RequireFeature("EnableExternalRouting")`.

```csharp
// src/BuildingBlocks/Palantir.Platform/FeatureFlags/FeatureFlagExtensions.cs
public static RouteHandlerBuilder RequireFeature(this RouteHandlerBuilder builder, string featureName) =>
    builder.AddEndpointFilter(async (context, next) =>
    {
        var featureManager = context.HttpContext.RequestServices.GetRequiredService<IFeatureManager>();
        if (!await featureManager.IsEnabledAsync(featureName))
            return Results.NotFound(new { Message = $"Feature '{featureName}' is currently disabled." });
        return await next(context);
    });
```

### Hands-On Recipe: Gate a New Endpoint Behind a Feature Flag
1. Add `"FeatureManagement": { "BetaAiCopilot": true }` to `appsettings.json`.
2. Append `.RequireFeature("BetaAiCopilot")` to your `IEndpoint` route builder chain; toggling the flag to `false` immediately returns HTTP `404` without restarting or changing code.

---

## 9. Zero-Trust AuthN/AuthZ: Keycloak, PKCE & RFC 8693 Token Exchange

### Why & Problem Solved
Distributed financial microservices face three compounding authentication vulnerabilities when built naively:

1. **Public Browser Secret Leakage**: Single-Page Applications (`storefront`, `shell`, MFEs) run in untrusted user browsers and cannot safely store static OAuth2 `client_secret` values.
2. **Perimeter-Only Security ("Hard Shell, Soft Core")**: Authenticating users only at `Palantir.Gateway` and leaving internal microservices unauthenticated allows any compromised internal container or misrouted call to forge arbitrary orders or query portfolios.
3. **Over-Privileged Token Forwarding ("Confused Deputy")**: Forwarding a user's broad top-level access token directly from `AiAssistantService` -> `OmsService` -> `ExternalGatewayService` grants every downstream hop the full scope of the original token instead of narrowing audience and blast radius per hop.
4. **Keycloak Claim Nesting Mismatch**: Keycloak emits realm roles inside a nested JSON string claim (`realm_access: {"roles": ["Trader"]}`), whereas ASP.NET Core's `ClaimsPrincipal.IsInRole("Trader")` expects flat role claims.

```mermaid
sequenceDiagram
    participant UI as Browser / Storefront
    participant KC as Keycloak 26 (:8080)
    participant AI as AiAssistantService
    participant Cache as PostgresKeyValueStore
    participant OMS as OmsService

    UI->>KC: Authorization Code + PKCE (S256, palantir-shell)
    KC-->>UI: Access JWT (realm_access.roles)
    UI->>AI: POST /api/v1/ai/stream (Bearer JWT)
    AI->>AI: Validate JWT + MapKeycloakRealmRoles
    AI->>Cache: Check iam:token_exchange:oms-service:{sha256}
    alt Cache Miss
        AI->>KC: POST /token (grant_type=token-exchange, audience=oms-service)
        KC-->>AI: Scoped Access JWT
        AI->>Cache: Store (80% of expires_in)
    end
    AI->>OMS: GET /api/v1/orders/blotter (Scoped Bearer JWT)
```

### How Palantir Solves It
- **Pre-Provisioned Zero-Trust Realm ([`deploy/keycloak/palantir-realm.json`](../deploy/keycloak/palantir-realm.json))**: Automatically imported by Aspire on container startup with `Admin`, `Trader`, `RiskOfficer`, and `Auditor` roles, seeded test users (`admin`, `trader1`, `riskofficer1`, `auditor1`), and a public PKCE client `palantir-shell` (`pkce.code.challenge.method: S256`) alongside `palantir-gateway` and `palantir-mcp`.
- **Browser PKCE Primitives ([`src/Clients/storefront/lib/auth.ts`](../src/Clients/storefront/lib/auth.ts))**: Provides `PkceConfig` and WebCrypto SHA-256 `createPkceChallenge` helpers so browser flows use Authorization Code + PKCE without embedded secrets.
- **Every-Service JWT Validation & Role Flattening ([`Security.cs`](../src/BuildingBlocks/Palantir.Platform/Security/Security.cs#L285-L377))**: Every service validates `ValidIssuer` against `{keycloakUrl}/realms/palantir` (`ClockSkew = 30s`) and runs `MapKeycloakRealmRoles` inside `JwtBearerEvents.OnTokenValidated` to flatten `realm_access.roles` into standard `RoleClaimType` claims.
- **Cached RFC 8693 Token Exchange ([`Security.cs`](../src/BuildingBlocks/Palantir.Platform/Security/Security.cs#L36-L141))**: Outbound `HttpClient`s (configured via `.AddTokenExchangeHandler(targetAudience)`) and gRPC clients intercept outgoing Bearer headers, hash the incoming JWT with SHA-256, look up `iam:token_exchange:{audience}:{hash}` in `PostgresKeyValueStore`, and—on cache miss—post `urn:ietf:params:oauth:grant-type:token-exchange` to Keycloak, caching the exchanged token for `max(30s, expires_in * 0.8)` to avoid hammering Keycloak on hot loops.
- **Current Implementation Boundaries**: In [`Security.cs`](../src/BuildingBlocks/Palantir.Platform/Security/Security.cs#L126-L136), `TokenExchangeDelegatingHandler` catches exchange exceptions and falls back to forwarding the incoming user token when Keycloak token-exchange client permissions are not provisioned; `AddPalantirJwtAuthentication` sets `ValidateAudience = false` ([line 313](../src/BuildingBlocks/Palantir.Platform/Security/Security.cs#L313)); and `KeycloakTokenExchangeService` omits `client_id`/`client_secret` on the token-exchange form. Production hardening requires failing closed on exchange errors and enabling strict audience validation.

### Step-by-Step Code Walkthrough
1. **Attach Token Exchange to Outbound Clients** (as done in [`AiAssistantService/Program.cs`](../src/Services/AiAssistant/Palantir.AiAssistantService/Program.cs#L38-L45) and [`OmsService/Program.cs`](../src/Services/Oms/Palantir.OmsService/Program.cs#L91-L99)):

```csharp
// src/Services/AiAssistant/Palantir.AiAssistantService/Program.cs
builder.Services.AddHttpClient("oms", client =>
    client.BaseAddress = new Uri($"http://{AspireResourceNames.OmsService}"))
    .AddTokenExchangeHandler(AspireResourceNames.OmsService);
```

2. **Exchange & Cache in `KeycloakTokenExchangeService`** ([`Security.cs`](../src/BuildingBlocks/Palantir.Platform/Security/Security.cs#L61-L98)): hashes `incomingUserToken`, checks `MessagingConstants.CacheKeys.TokenExchange(targetAudience, tokenHash)`, posts `urn:ietf:params:oauth:grant-type:token-exchange` to Keycloak, and stores the result for `expires_in * 0.8`.

### Hands-On Recipe: Add Token Exchange to a New Downstream HttpClient
1. Ensure the target service's `Program.cs` calls `AddPalantirChassis(...)` (which wires `AddPalantirJwtAuthentication`).
2. Register the caller's typed or named `HttpClient` with `.AddTokenExchangeHandler("your-target-service")`.
3. For gRPC clients, pass the audience as the second parameter of `AddResilientGrpcClient<TClient>(uri, "your-target-service")`.

---

## 10. Dimensional PBAC: `PermissionContext`, `PermissionEvaluator` & `IPermissionSpecification`

### Why & Problem Solved
Coarse-grained Role-Based Access Control (`[Authorize(Roles = "Trader")]`) cannot express institutional trading policies that depend on **who** is acting, **what** resource is targeted, and **under what runtime conditions** the call occurs. For example:
- A trader may be allowed to `Place` an `Order`, **only** while `MarketState = OPEN`, **only** when connected over corporate VPN (`IsVpnConnected = true`), and **only** on accounts they own (`OwnerId == SubjectUserId`).
- Embedding all fine-grained permission strings directly inside Keycloak JWTs bloats HTTP headers beyond proxy limits and creates stale authorization windows whenever an admin revokes a permission mid-session.

### How Palantir Solves It
Palantir implements **Dimensional Policy-Based Access Control (PBAC)** inside [`Palantir.Platform/Security/Permissions/`](../src/BuildingBlocks/Palantir.Platform/Security/Permissions/) backed by `IamService` hydration:

```mermaid
flowchart LR
    EP["Endpoint: .RequireAuthorization(Permissions.AllowPlaceOrder)<br/>or .RequireDimension(PermissionDimension.Orders, &quot;Place&quot;)"]
    HND["PermissionAuthorizationHandler / DimensionAuthorizationHandler"]
    CTX["PermissionContext.FromHttpContext(httpContext, userId)"]
    TOK["PostgresPermissionTokenManager (iam:perm:{userId})"]
    EVAL["PermissionEvaluator.EvaluateAsync(...)"]
    SPECS["5 IPermissionSpecification Rules<br/>DimensionActionSpec · ResourceMatchSpec<br/>OwnershipSpec · TradingHoursSpec · NetworkConditionSpec"]

    EP --> HND
    HND --> CTX
    HND --> EVAL
    EVAL --> TOK
    EVAL -->|request.Validate| SPECS
```

1. **8 Functional Dimensions & Resource Templates**: [`PermissionDimension.cs`](../src/BuildingBlocks/Palantir.Platform/Security/Permissions/PermissionDimension.cs) defines `Orders`, `MarketData`, `Risk`, `Portfolio`, `Settlement`, `Audit`, `Iam`, and `System`, while [`ResourceTemplate.cs`](../src/BuildingBlocks/Palantir.Platform/Security/Permissions/ResourceTemplate.cs) captures `Type`, `Id`, and `OwnerId`. Endpoints enforce policies either by named permission string (`.RequireAuthorization(Permissions.AllowPlaceOrder)`, registered dynamically for all `Permissions.All`) or by attribute/extension (`.RequireDimension(PermissionDimension.Orders, "Place", "Order")`).
2. **Distributed Permission Token Cache**: Instead of stuffing grants into the JWT, `IamService` ([`AssignPermissionsFeature.cs`](../src/Services/Iam/Palantir.IamService/Features/UserPermissions/Assign/AssignPermissionsFeature.cs) and [`ExchangeTokenFeature.cs`](../src/Services/Iam/Palantir.IamService/Features/Tokens/Exchange/ExchangeTokenFeature.cs)) persists `TradingProfile.AssignedPermissions` in PostgreSQL (`iam` schema) and writes a compact `PermissionToken` into `platform_cache` (`iam:perm:{userId}`) via `PostgresPermissionTokenManager`.
3. **Environmental Context & 5 Composable Specifications**: [`PermissionContext.FromHttpContext`](../src/BuildingBlocks/Palantir.Platform/Security/Permissions/PermissionContext.cs#L19-L34) captures `EvaluatedAtUtc`, `SubjectUserId`, `ClientIpAddress`, `MarketState` (`X-Market-State`), `IsVpnConnected` (`X-VPN-Connected`), and `TenantId` (`X-Tenant-Id`). [`PermissionEvaluator`](../src/BuildingBlocks/Palantir.Platform/Security/Permissions/PermissionEvaluator.cs#L32-L87) retrieves the cached `PermissionToken`, maps permission strings to `PermissionGrant`s, and evaluates all 5 registered `IPermissionSpecification` rules (`DimensionActionSpec`, `ResourceMatchSpec`, `OwnershipSpec`, `TradingHoursSpec`, `NetworkConditionSpec`) via `request.Validate(_specifications)`. Users holding the `Admin` Keycloak role short-circuit with `context.Succeed(requirement)` in `PermissionAuthorizationHandler`.
- **Current Implementation Boundaries**: [`PermissionContext.FromHttpContext`](../src/BuildingBlocks/Palantir.Platform/Security/Permissions/PermissionContext.cs#L26-L33) reads `X-Market-State`, `X-VPN-Connected`, and `X-Tenant-Id` directly from incoming HTTP headers (so `Palantir.Gateway` must strip/overwrite client-supplied values in production), and `PermissionEvaluator.ParseGrants` ([lines 82–87](../src/BuildingBlocks/Palantir.Platform/Security/Permissions/PermissionEvaluator.cs#L82-L87)) currently constructs `PermissionGrant(dimension, action, resourceType)` with `Conditions = null`—meaning `OwnershipSpec`, `TradingHoursSpec`, and `NetworkConditionSpec` pass vacuously until structured grant conditions are persisted inside `PermissionToken`.

### Step-by-Step Code Walkthrough
1. **Write Contextual Rules Using `IPermissionSpecification`** ([`PermissionSpecifications.cs`](../src/BuildingBlocks/Palantir.Platform/Security/Permissions/PermissionSpecifications.cs#L35-L95)):

```csharp
// src/BuildingBlocks/Palantir.Platform/Security/Permissions/PermissionSpecifications.cs
public sealed class TradingHoursSpec : IPermissionSpecification
{
    public string RuleName => "TradingHours";
    public string ErrorMessage => "Operation is not permitted in the current market state.";

    public bool IsSatisfiedBy(PermissionEvaluationRequest req)
    {
        if (req.Grant.Conditions is null ||
            !req.Grant.Conditions.TryGetValue("MarketState", out var requiredState))
            return true;

        return req.Context.MarketState is not null &&
               req.Context.MarketState.Equals(requiredState, StringComparison.OrdinalIgnoreCase);
    }
}
```

2. **Evaluate All Registered Specifications per Grant** ([`PermissionEvaluator.cs`](../src/BuildingBlocks/Palantir.Platform/Security/Permissions/PermissionEvaluator.cs#L54-L72)):

```csharp
public PermissionEvaluationResult EvaluateGrants(
    IEnumerable<PermissionGrant> grants,
    PermissionDimension dimension,
    string action,
    ResourceTemplate resource,
    PermissionContext context)
{
    foreach (var grant in grants)
    {
        var request = new PermissionEvaluationRequest(dimension, action, resource, context, grant);
        if (request.Validate(_specifications).IsValid)
            return new PermissionEvaluationResult(true);
    }

    return new PermissionEvaluationResult(false, $"No grant satisfies {dimension.Name}:{action} on {resource.Type}.");
}
```

3. **Hydrate & Assign Permissions via `IamService`**: [`AssignPermissionsEndpoint`](../src/Services/Iam/Palantir.IamService/Features/UserPermissions/Assign/AssignPermissionsFeature.cs) updates `TradingProfile.AssignedPermissions`, writes `PermissionToken` to `IPermissionTokenManager`, and publishes `PermissionsUpdatedIntegrationEvent`.

### Hands-On Recipe: Add a Custom `IPermissionSpecification` & Protect an Endpoint
1. Implement `IPermissionSpecification` (e.g., `TenantIsolationSpec` checking `req.Grant.Conditions["TenantId"] == req.Context.TenantId`).
2. Register it in [`Security.cs`](../src/BuildingBlocks/Palantir.Platform/Security/Security.cs#L254-L258):
   `services.TryAddEnumerable(ServiceDescriptor.Singleton<IPermissionSpecification, TenantIsolationSpec>());`
3. Protect any Minimal API endpoint with either a named policy (`.RequireAuthorization(Permissions.AllowPlaceOrder)`) or dimensional check (`.RequireDimension(PermissionDimension.Orders, "Place", "Order")`).
4. Hydrate the user's cached `PermissionToken` before calling protected endpoints via `POST /api/v1/iam/token/exchange?userId=<guid>` or `PUT /api/v1/iam/users/{id}/permissions`.

---

## 11. Non-Blocking 4-Sink Channel Auditing & EF Core Interceptors

### Why & Problem Solved
Financial regulations require an immutable trail of every order submission, risk decision, trade execution, and permission change. However, performing synchronous PostgreSQL inserts or network broker writes on the hot trading request thread introduces unacceptable tail latency (`p99` spikes) and causes trading endpoints to fail whenever a secondary telemetry or log sink experiences backpressure.

Conversely, queuing unbounded in-memory audit lists risks out-of-memory crashes during burst order floods, and omitting graceful shutdown draining drops the final in-flight compliance records when pods recycle.

### How Palantir Solves It
Palantir decouples ultra-fast, non-blocking event emission from batched parallel persistence across four independent sinks:

```mermaid
flowchart LR
    HND["Command / API Handler"] -->|"TryWrite (O(1) non-blocking)"| CH["Bounded Channel&lt;AuditEntry&gt;<br/>(Capacity: 10,000, Wait)"]
    CH -->|"Batch &lt;= 100 entries"| BG["AuditPipelineService<br/>(BackgroundService + StopAsync drain)"]
    BG -->|"Task.WhenAll (fault-isolated)"| S1["PostgresAuditSink<br/>(Npgsql Binary COPY -> platform_audit.audit_entries)"]
    BG -->|"Task.WhenAll"| S2["OtlpAuditSink<br/>(OpenTelemetry Activity/Span)"]
    BG -->|"Task.WhenAll"| S3["StructuredLogAuditSink<br/>(ILogger Structured JSON)"]
    BG -->|"Task.WhenAll (optional)"| S4["RabbitMqAuditSink<br/>(IMessageBus -> AuditService)"]
```

- **Bounded Channel & Fault-Isolated 4-Sink Fan-Out**:
  - [`ChannelAuditEmitter`](../src/BuildingBlocks/Palantir.Platform/Auditing/ChannelAuditEmitter.cs) accepts `AuditEntry` records synchronously on the request thread via `Channel<AuditEntry>` (bounded at `10,000` entries) without awaiting I/O.
  - [`AuditPipelineService`](../src/BuildingBlocks/Palantir.Platform/Auditing/AuditPipelineService.cs) drains up to `100` queued entries per batch and dispatches them concurrently via `Task.WhenAll` across [`PostgresAuditSink`](../src/BuildingBlocks/Palantir.Platform/Auditing/Sinks/PostgresAuditSink.cs) (using high-speed Npgsql binary `COPY` into `platform_audit.audit_entries`), [`OtlpAuditSink`](../src/BuildingBlocks/Palantir.Platform/Auditing/Sinks/OtlpAuditSink.cs), [`StructuredLogAuditSink`](../src/BuildingBlocks/Palantir.Platform/Auditing/Sinks/StructuredLogAuditSink.cs), and optional [`RabbitMqAuditSink`](../src/BuildingBlocks/Palantir.Platform/Auditing/Sinks/RabbitMqAuditSink.cs). Each sink runs inside `FlushSinkSafeAsync`, so one failing sink never aborts the other three, and `StopAsync` completes and drains remaining entries before host shutdown.
- **EF Core Lifecycle Interceptors ([`Interceptors.cs`](../src/BuildingBlocks/Palantir.Platform/Persistence/Interceptors.cs))**:
  - `AuditableEntityInterceptor` automatically stamps `CreatedAtUtc`/`CreatedBy` and `LastModifiedAtUtc`/`LastModifiedBy` on `IAuditableEntity` rows and converts `EntityState.Deleted` on `ISoftDeletable` entities into soft-delete updates (`IsDeleted = true`, `DeletedAtUtc`, `DeletedBy`).
  - `PublishDomainEventsInterceptor` extracts `IDomainEvent`s from `IAggregateRoot<>` entities inside `SavedChangesAsync` and publishes them via Wolverine `IMessageBus`.
- **Current Implementation Boundary**: While `ChannelAuditEmitter` and `AuditPipelineService` are wired into every service via `AddPalantirChassis`, `PublishDomainEventsInterceptor` and `AuditableEntityInterceptor` currently have zero service `DbContext` call sites (services persist domain events via Marten or publish integration events explicitly via Wolverine).

### Step-by-Step Code Walkthrough
```csharp
// src/Services/Oms/Palantir.OmsService/Features/Orders/Create/CreateOrderFeature.cs
auditEmitter.Emit(AuditEntry.Create(
    "OrderSubmitted", "OmsService", "Order", snapshot.OrderId.ToString(), "Create",
    new Dictionary<string, object?> { ["Symbol"] = request.Symbol, ["Quantity"] = request.Quantity },
    command.ClientId.ToString()));
```

### Hands-On Recipe: Emit Audit Events & Add a Custom Sink
1. Inject `IAuditEmitter` into any handler and call `auditEmitter.Emit(AuditEntry.Create(...))`.
2. To add a new sink (e.g., S3/Azure Blob), implement `IAuditSink.FlushAsync(IReadOnlyList<AuditEntry> batch, CancellationToken ct)` and register `services.AddSingleton<IAuditSink, BlobAuditSink>()`.
3. To enable automatic EF Core audit stamps on a `DbContext`, resolve `AuditableEntityInterceptor` and attach `.AddInterceptors(interceptor)` inside `AddDbContext<T>`.

---

## 12. High-Throughput Service-to-Service Communication with gRPC

### Why & Problem Solved
Order dispatch between `OmsService` and `LocalEngineService` sits directly on the synchronous order-submission critical path. Using JSON-over-HTTP/1.1 here introduces avoidable CPU serialization overhead, head-of-line connection bottlenecks, weakly-typed payloads, and—most dangerously in finance—**IEEE-754 binary floating-point rounding drift** if `decimal` prices (`100.55m`) and quantities (`0.1m`) are encoded as `double`/`float` Protobuf fields.

At the same time, `OmsService` must support routing orders either to the ultra-low-latency local matching engine or to external exchanges (`ExternalGatewayService`) without polluting `OrderGrain` with transport-specific branching.

### How Palantir Solves It
- **Strict Protobuf Decimal-Safe Contract ([`matching_engine.proto`](../src/BuildingBlocks/Palantir.Platform/Protos/matching_engine.proto))**: Defines `MatchingEngineGrpc` (`SubmitOrder`, `CancelOrder`, `GetOrderBook`) over HTTP/2 binary Protobuf, encoding `quantity`, `price`, `filled_quantity`, and `average_price` as invariant-culture strings parsed strictly into C# `decimal` on both sides to prevent IEEE-754 rounding drift.
- **Resilient, Zero-Trust gRPC Client Factory ([`GrpcExtensions.cs`](../src/BuildingBlocks/Palantir.Platform/Grpc/GrpcExtensions.cs))**: `AddResilientGrpcClient<TClient>(uri, targetAudience)` configures a reusable `MethodConfig` retry policy (up to 3 attempts with exponential backoff from `100ms` to `1s` on `StatusCode.Unavailable` and `StatusCode.ResourceExhausted`), attaches `AddServiceDiscovery()`, and optionally chains `.AddTokenExchangeHandler(targetAudience)` so gRPC hops maintain RFC 8693 scoped tokens just like REST clients.
- **Strategy-Based Venue Routing ([`ExecutionRouter.cs`](../src/Services/Oms/Palantir.OmsService/Execution/ExecutionRouter.cs))**: Decouples `OrderGrain` from transport mechanics behind `IExecutionRouter` -> `IEnumerable<IVenueDispatcher>`, dynamically dispatching `"Local"` orders to `LocalGrpcVenueDispatcher` (gRPC) and `"External"` orders to `ExternalHttpVenueDispatcher` (HTTP + token exchange).

### Step-by-Step Code Walkthrough
1. **Protobuf Contract**: Serializes `quantity` and `price` as invariant strings to prevent IEEE-754 rounding drift.
2. **Client Registration** in [`OmsService/Program.cs`](../src/Services/Oms/Palantir.OmsService/Program.cs#L91-L93):

```csharp
// src/Services/Oms/Palantir.OmsService/Program.cs
builder.Services.AddResilientGrpcClient<MatchingEngineGrpc.MatchingEngineGrpcClient>(
    localEngineUri,
    AspireResourceNames.LocalEngineService);
```

3. **Server Implementation**: [`MatchingEngineGrpcService`](../src/Services/Execution/Palantir.LocalEngineService/Grpc/MatchingEngineGrpcService.cs) parses arguments, calls `book.Match(entry)` on the in-memory `OrderBook`, and publishes execution ticks via RabbitMQ.

### Hands-On Recipe: Add a New RPC Method to `MatchingEngineGrpc`
1. Add the `rpc` and `message` definitions to [`src/BuildingBlocks/Palantir.Platform/Protos/matching_engine.proto`](../src/BuildingBlocks/Palantir.Platform/Protos/matching_engine.proto).
2. Override the newly generated method in [`MatchingEngineGrpcService.cs`](../src/Services/Execution/Palantir.LocalEngineService/Grpc/MatchingEngineGrpcService.cs).
3. Call it from [`LocalGrpcVenueDispatcher`](../src/Services/Oms/Palantir.OmsService/Execution/ExecutionRouter.cs#L24-L79) using the injected `_grpcClient`.

---

## 13. Durable Messaging with WolverineFx Outbox, Inbox & Dead-Letter Handling

### Why & Problem Solved
In event-driven microservices, executing `await db.SaveChangesAsync()` followed by `await rabbitMq.PublishAsync(event)` creates the classic **dual-write problem**:
- If the process crashes or RabbitMQ experiences a transient network partition between the database commit and the broker publish, the database records a state change while downstream sagas (`SettlementService`, `PortfolioService`, `AuditService`) never receive the event—leaving reserved margin stuck or regulatory audits incomplete.
- Conversely, wrapping both in a naive distributed two-phase commit (2PC) kills throughput and locks database connections across network boundaries.
- Without durable inbox deduplication and targeted retry policies, redelivered RabbitMQ messages execute handlers twice or poison-pill messages loop infinitely and stall queue consumers.

### How Palantir Solves It
[`WolverineExtensions.cs`](../src/BuildingBlocks/Palantir.Platform/Messaging/WolverineExtensions.cs) configures **WolverineFx** as a unified transactional outbox, durable inbox, and RabbitMQ transport across participating services:

```mermaid
flowchart LR
    HND["Wolverine Handler / Endpoint"] -->|"1. Begin Tx"| PG["PostgreSQL ('wolverine' schema)"]
    PG -->|"2. Atomic Commit:<br/>Domain State + Outbox Envelope"| TX["Committed"]
    TX -->|"3. Async Relay"| RMQ["RabbitMQ Queue"]
    RMQ -->|"4. Listener"| INB["Durable Inbox<br/>(Idempotent Deduplication)"]
    INB -->|"5. Retry Cooldowns"| DLQ["Dead-Letter Error Queue<br/>(TimeoutException / NpgsqlException / Any)"]
```

- **Transactional Outbox & Inbox (`"wolverine"` Schema)**: `PersistMessagesWithPostgresql(postgresConnectionString, "wolverine")` combined with `AutoApplyTransactions()`, `UseDurableLocalQueues()`, `UseDurableOutboxOnAllSendingEndpoints()`, and `UseDurableInboxOnAllListeners()` (plus `UseEntityFrameworkCoreTransactions()` when `useEntityFrameworkCore: true`) persists outbound envelopes in the **exact same PostgreSQL transaction** as domain/saga state changes, guaranteeing at-least-once broker delivery after commit and durable inbox tracking on consumers.
- **Zero-Coupling Contract Boundaries**: `Palantir.ArchTests` forbids cross-service or `.Contracts` project references (`Microservices_Should_Have_Zero_CrossService_Or_Contracts_Project_References`), so each bounded context owns its local `IntegrationEvents/Events/` record shapes and routes cleanly over named RabbitMQ queues with `AutoProvision()`.
- **Exception-Specific Dead-Letter Policies ([`DeadLetterExtensions.cs`](../src/BuildingBlocks/Palantir.Platform/Messaging/DeadLetterExtensions.cs))**: Transient `TimeoutException`s retry after `100ms`, `500ms`, and `2s`; `NpgsqlException` database hiccups retry with longer cooldowns (`1s`, `5s`, `15s`); and any unrecoverable exception moves immediately to the dead-letter error queue rather than blocking healthy traffic.

### Step-by-Step Code Walkthrough
```csharp
// src/BuildingBlocks/Palantir.Platform/Messaging/WolverineExtensions.cs
opts.UseRabbitMq(new Uri(rabbitMqConnectionString))
    .AutoProvision()
    .DisableSystemRequestReplyQueueDeclaration();

opts.PersistMessagesWithPostgresql(postgresConnectionString, "wolverine");
if (useEntityFrameworkCore) opts.UseEntityFrameworkCoreTransactions();

opts.Policies.AutoApplyTransactions();
opts.Policies.UseDurableLocalQueues();
opts.Policies.UseDurableOutboxOnAllSendingEndpoints();
opts.Policies.UseDurableInboxOnAllListeners();
opts.AddPalantirDeadLetterHandling();
```

### Hands-On Recipe: Publish & Consume a New Durable Integration Event
1. Define the integration event record in your service's `IntegrationEvents/Events/` folder (keeping zero cross-service project references—duplicate or share contract shapes cleanly per bounded context).
2. In the publisher's `Program.cs`, configure routing inside `AddPalantirMessaging`:
   `opts.PublishMessage<YourEvent>().ToRabbitQueue("your.queue.v1");`
3. In the consumer's `Program.cs`, add `opts.ListenToRabbitQueue("your.queue.v1");` and create a `Handlers/YourEventHandler.cs` class with `public Task Handle(YourEvent evt, CancellationToken ct)`.

---

## 14. Distributed Saga Patterns: Stateful Orchestration & Event Choreography

### Why & Problem Solved
Completing or cancelling a single trade spans **five separate bounded contexts**: `OmsService` (order intake), `SettlementService` (lifecycle coordination), `RiskService` (pre-trade notional & margin checks), `LocalEngineService` (trade matching), `PortfolioService` (margin reservation/release), and `AuditService` (regulatory persistence).

A synchronous blocking HTTP call chain across all five services creates tight temporal coupling: if `AuditService` or `PortfolioService` restarts momentarily, the entire order pipeline fails—or worse, an order rejected by risk or cancelled mid-flight leaves client margin permanently locked with no compensating release.

### How Palantir Solves It
Palantir combines **Stateful Saga Orchestration** with **Autonomous Event Choreography**:

```mermaid
sequenceDiagram
    participant OMS as OrderGrain (OmsService)
    participant Saga as OrderSettlementSaga (SettlementService)
    participant Risk as CheckPreTradeRiskHandler (RiskService)
    participant Eng as LocalEngineService
    participant Port as PortfolioSettlementHandler (PortfolioService)
    participant Aud as AuditService

    OMS-->>Saga: InitiateOrderSettlementCommand
    Note over Saga: State = "Submitted"
    Saga-->>Risk: CheckPreTradeRiskCommand
    alt Approved
        Risk-->>Saga: PreTradeRiskApprovedEvent
        Note over Saga: State = "RiskApproved" (ReservedMargin saved)
        Eng-->>Saga: TradeExecutedEvent
        Note over Saga: State = "Settled" + MarkCompleted()
        Saga-->>Port: ConfirmSettlementEvent
        Saga-->>Aud: AuditTrailEvent ("SettlementCompleted")
    else Risk Rejected or Order Cancelled
        Risk-->>Saga: OrderSettlementFailedEvent
        Note over Saga: State = "Failed" + MarkCompleted()
        Saga-->>Port: ReleaseReservedMarginCommand (Compensation)
        Saga-->>Aud: AuditTrailEvent ("SettlementFailed")
    end
```

- **Orchestrator (`OrderSettlementSaga`)**: [`OrderSettlementSaga.cs`](../src/Services/Settlement/Palantir.SettlementService/Sagas/OrderSettlementSaga.cs) subclasses Wolverine's persistent `Saga`, correlated by `OrderId` (`Id = command.OrderId`) in PostgreSQL (`settlement` schema). It tracks `CurrentState` (`"Submitted"` -> `"RiskApproved"` -> `"Settled"` or `"Failed"`), stores `ReservedMargin`, triggers `CheckPreTradeRiskCommand`, emits `ConfirmSettlementEvent` + `AuditTrailEvent` on `TradeExecutedEvent`, and drives compensating `ReleaseReservedMarginCommand` on failure or cancellation—with terminal-state idempotency guards (`if (CurrentState is "Settled" or "Failed") return ...`) and `MarkCompleted()` cleanup. `Palantir.ArchTests` enforces that every `Saga` class lives in a `*.Sagas` namespace.
- **Choreographed Reactors**: Downstream services react asynchronously via durable RabbitMQ queues—[`CheckPreTradeRiskHandler`](../src/Services/Risk/Palantir.RiskService/Handlers/CheckPreTradeRiskHandler.cs) evaluates pre-trade rules and emits `PreTradeRiskApprovedEvent` or `OrderSettlementFailedEvent` + audit events, while [`PortfolioSettlementHandler`](../src/Services/Portfolio/Palantir.PortfolioService/Handlers/PortfolioSettlementHandler.cs) executes compensating margin release on `ReleaseReservedMarginCommand`.
- **Current Implementation Boundaries**: [`CheckPreTradeRiskHandler`](../src/Services/Risk/Palantir.RiskService/Handlers/CheckPreTradeRiskHandler.cs#L12-L30) evaluates against a hardcoded `DefaultAvailableMargin = 100_000m` instead of querying live `PortfolioService` equity, and [`PortfolioSettlementHandler.Handle(ConfirmSettlementEvent)`](../src/Services/Portfolio/Palantir.PortfolioService/Handlers/PortfolioSettlementHandler.cs#L33-L37) currently logs confirmation without debiting/crediting ledger positions or cash balances.

### Step-by-Step Code Walkthrough
```csharp
// src/Services/Settlement/Palantir.SettlementService/Sagas/OrderSettlementSaga.cs
public static (OrderSettlementSaga, CheckPreTradeRiskCommand) Start(InitiateOrderSettlementCommand command)
{
    var saga = new OrderSettlementSaga { Id = command.OrderId, OrderId = command.OrderId, CurrentState = "Submitted", /* ... */ };
    return (saga, new CheckPreTradeRiskCommand(command.OrderId, command.ClientId, command.Symbol, command.Quantity, command.Price));
}

public (ReleaseReservedMarginCommand?, AuditTrailEvent?) Handle(OrderSettlementFailedEvent evt)
{
    if (CurrentState is "Settled" or "Failed") return (null, null);
    FailureReason = evt.Reason;
    CurrentState = "Failed";
    MarkCompleted();
    return (new ReleaseReservedMarginCommand(OrderId, ClientId, ReservedMargin, evt.Reason),
            CreateAuditEvent("SettlementFailed", null, Price, Quantity));
}
```

### Hands-On Recipe: Add a New Step or Timeout to `OrderSettlementSaga`
1. Add any new state fields as properties on `OrderSettlementSaga` (note: `Palantir.ArchTests` requires `Saga` classes to reside in a `*.Sagas` namespace).
2. Add a `public (NextCommand?, AuditTrailEvent?) Handle(YourNewEvent evt)` method guarded by terminal-state idempotency (`if (CurrentState is "Settled" or "Failed") return (null, null);`).
3. Configure any new outbound message queue in `Palantir.SettlementService/Program.cs`.

---

## 15. Event Sourcing, Async Projections & Stateful Virtual Actors (Marten + Orleans)

### Why & Problem Solved
An institutional Order Management System (`OmsService`) faces two conflicting operational demands on every order:

1. **Single-Writer Concurrency & Deadline Timers**: Two concurrent events—a partial fill arriving from the matching engine and a user cancel or Good-Til-Time (GTT) expiration timer—targeting the same `OrderId` simultaneously cause race conditions, lost updates, or over-fills if handled by stateless web requests racing on SQL rows.
2. **Immutable Auditability vs. Fast Blotter Queries**: Regulators and compliance auditors require an append-only, causally correlated history of every state transition (`OrderCreated` -> `OrderRiskApproved` -> `OrderExecutionApplied` -> `OrderCancelled`/`Expired`), whereas the trading desk blotter needs fast, denormalized read views queryable by `ClientId` and `Status` without replaying thousands of event streams per HTTP `GET`.

### How Palantir Solves It
`Palantir.OmsService` pairs **Microsoft Orleans** virtual actors with **Marten** PostgreSQL event sourcing and async projections:

```mermaid
flowchart LR
    API["OMS Vertical Slice<br/>(Create / Cancel / Execute)"] -->|Single-Writer Turn| GRAIN["OrderGrain (Orleans)<br/>+ ClientSessionGrain + OrderExpiryGrain"]
    GRAIN -->|"AppendEventsAsync"| MARTEN["Marten Event Store<br/>('event_store' schema + Correlation/Causation)"]
    GRAIN -->|"WriteStateAsync"| ORL["Orleans ADO.NET Storage"]
    MARTEN -->|"Async Daemon (Solo)"| PROJ["OrderBlotterProjection<br/>(OrderBlotterView read model)"]
    GET["GetBlotterOrders / GetOrder"] -->|Direct Read Query| PROJ
```

- **Turn-Based Virtual Actor Isolation ([`Grains.cs`](../src/Services/Oms/Palantir.OmsService/Grains/Grains.cs))**:
  - `OrderGrain` (keyed by `OrderId`) serializes every mutation (`SubmitOrderAsync`, `CancelOrderAsync`, `ExpireOrderAsync`, `ApplyExecutionReportAsync`) one turn at a time with zero manual distributed locks.
  - `ClientSessionGrain` tracks active orders per client (`RegisterOrderAsync` / `UnregisterOrderAsync`), and `OrderExpiryGrain` registers Orleans Reminders (`TrackOrderExpiryAsync`) for `TimeInForce.GoodTilTime` orders so deadlines survive process restarts.
- **Event Sourcing & Async Projections ([`MartenExtensions.cs`](../src/BuildingBlocks/Palantir.Platform/EventStore/MartenExtensions.cs), [`OrderBlotterProjection.cs`](../src/Services/Oms/Palantir.OmsService/Projections/OrderBlotterProjection.cs))**:
  - `AddPalantirEventStore` configures Marten in the `"event_store"` schema with `CorrelationIdEnabled`, `CausationIdEnabled`, `HeadersEnabled`, `IntegrateWithWolverine()`, and `AddAsyncDaemon(DaemonMode.Solo)`.
  - `OrderBlotterProjection` (`SingleStreamProjection<OrderBlotterView>`) projects domain events asynchronously into denormalized blotter documents for fast CQRS reads.
- **Current Implementation Boundary**: `OrderGrain` currently calls `_orderRepository.AppendEventsAsync(order)` (Marten) and `_state.WriteStateAsync()` (Orleans ADO.NET storage) as two separate persistence calls rather than one atomic store, meaning a crash between them requires reconciliation (see [Chapter 22](#22-multi-schema-postgresql-isolation-startup-resilience--orleans-adonet-bootstrapping) for how Orleans PostgreSQL tables are initialized and [Chapter 26](#26-microsoft-orleans-virtual-actors-selection-rationale-problems-solved--internals) for the dedicated Orleans selection rationale and runtime internals).

### Step-by-Step Code Walkthrough
1. **Configure Marten + Async Daemon** in [`MartenExtensions.cs`](../src/BuildingBlocks/Palantir.Platform/EventStore/MartenExtensions.cs#L11-L33) (`CorrelationIdEnabled`, `CausationIdEnabled`, `AddAsyncDaemon(DaemonMode.Solo)`, `IntegrateWithWolverine()`).
2. **Project Read Views** in [`OrderBlotterProjection.cs`](../src/Services/Oms/Palantir.OmsService/Projections/OrderBlotterProjection.cs#L22-L74): `SingleStreamProjection<OrderBlotterView>` transforms `OrderCreatedDomainEvent` -> `OrderRiskApprovedDomainEvent` -> `OrderExecutionAppliedDomainEvent` / `OrderCancelledDomainEvent` / `OrderExpiredDomainEvent`.
3. **Coordinate Lifecycle in `OrderGrain`** ([`Grains.cs`](../src/Services/Oms/Palantir.OmsService/Grains/Grains.cs#L51-L159)): creates `Order`, appends events via `MartenOrderRepository.AppendEventsAsync`, persists ADO.NET grain state, schedules `IOrderExpiryGrain` reminders for GTT orders, and dispatches execution.

### Hands-On Recipe: Add a New Domain Event & Projection Update
1. Define `public sealed record OrderAmendedDomainEvent(...) : DomainEvent;` in `Palantir.SharedKernel/Events/OrderDomainEvents.cs`.
2. Add an `Amend(...)` method on `Order` calling `AddDomainEvent(new OrderAmendedDomainEvent(...))` and update `Order.Apply(...)`.
3. Add `public void Apply(OrderAmendedDomainEvent @event, OrderBlotterView view)` inside [`OrderBlotterProjection.cs`](../src/Services/Oms/Palantir.OmsService/Projections/OrderBlotterProjection.cs) to keep read models updated automatically.

---

## 16. Hybrid L1/L2 Caching with FusionCache & PostgreSQL `IDistributedCache`

### Why & Problem Solved
High-frequency market quotes, order book snapshots, permission tokens, and exchanged OAuth2 JWTs are read far more often than they change. However, standard caching designs break in two opposite ways:
- **In-Memory-Only Caching** breaks across horizontally scaled replicas (stale permissions on replica B after revocation on replica A) and wipes warm caches on restarts.
- **Requiring a Dedicated Redis Cluster** adds another stateful container, port, memory budget, and operational failure domain to local Aspire runs and small deployments—while naive `IDistributedCache` wrappers suffer from **cache stampedes** (100 concurrent misses slamming downstream services simultaneously) and hard outages when L2 falters.

### How Palantir Solves It
[`CachingExtensions.cs`](../src/BuildingBlocks/Palantir.Platform/Caching/CachingExtensions.cs) pairs **ZiggyCreatures.FusionCache** with a zero-extra-container PostgreSQL L2 store:

```mermaid
flowchart LR
    CALL["Service / Endpoint"] -->|"GetOrSetAsync"| L1["FusionCache L1 (In-Memory)<br/>+ Stampede Protection"]
    L1 -->|"L1 Miss"| L2["PostgresKeyValueStore (L2 IDistributedCache)<br/>UNLOGGED TABLE platform_cache"]
    L2 -->|"L2 Miss / Factory"| SRC["Downstream Source / Compute"]
    L2 -.->|"L2 Error + IsFailSafeEnabled"| STALE["Serve Stale Value (FailSafeMaxDuration: 1h<br/>Throttle: 30s)"]
```

- **`UNLOGGED` PostgreSQL Key-Value Store (`PostgresKeyValueStore`)**: Lazily creates `UNLOGGED TABLE platform_cache (cache_key TEXT PRIMARY KEY, cache_value TEXT NOT NULL, expires_at_utc TIMESTAMPTZ NOT NULL)` with an expiration index (`idx_platform_cache_expires`), bypassing PostgreSQL Write-Ahead Log (WAL) disk fsync overhead for high-throughput ephemeral cache writes while implementing both `IKeyValueStore` (used directly for `PermissionToken`, RFC 8693 exchanged tokens, and MarketData tick payloads) and `IDistributedCache`.
- **FusionCache L1 + L2 + Fail-Safe**: `AddPalantirCaching` wires `PostgresKeyValueStore` as FusionCache's `IDistributedCache` L2 backing store using `FusionCacheSystemTextJsonSerializer`, enabling single-flight stampede protection, OpenTelemetry `ZiggyCreatures.Caching.Fusion` metrics/tracing, `Duration = 5m`, `IsFailSafeEnabled = true`, `FailSafeMaxDuration = 1h`, and `FailSafeThrottleDuration = 30s`—so stale cached quotes remain servable gracefully during transient downstream blips.
- **Design Trade-Off**: Because `platform_cache` is `UNLOGGED`, PostgreSQL truncates it automatically after an unclean crash—ideal for rebuildable cache/token entries, while transactional outbox and event-sourcing tables remain WAL-logged.

### Step-by-Step Code Walkthrough
```csharp
// src/Services/MarketData/Palantir.MarketDataService/Features/Quotes/Get/GetQuoteFeature.cs
var quote = await cache.GetOrSetAsync(
    MessagingConstants.CacheKeys.MarketQuote(upperSymbol),
    _ => Task.FromResult(new MarketQuoteDto(upperSymbol, 100.50m, 100.55m, 100.52m, DateTimeOffset.UtcNow)),
    TimeSpan.FromSeconds(15),
    ct);
```

### Hands-On Recipe: Cache Expensive Queries with Fail-Safe
1. Add a key helper to `MessagingConstants.CacheKeys` in `Palantir.Constants/SystemConstants.cs`.
2. Inject `IFusionCache` into your endpoint or handler and call `await cache.GetOrSetAsync(key, async token => await LoadFromDbAsync(token), TimeSpan.FromSeconds(30), ct);`.
3. For simple string/JSON token storage (like `PermissionToken`), inject `IKeyValueStore` directly.

---

## 17. Resilience, Rate Limiting & Background Job Scheduling (Quartz.NET)

### Why & Problem Solved
Public and internal trading APIs must survive three classic operational hazards:
1. **Burst Overload & Noisy Neighbors**: An unconstrained client loop or misbehaving bot hitting `/api/v1/orders` or `/api/v1/ai/stream` can saturate thread pools and database connections across all tenants unless requests are partitioned and throttled uniformly.
2. **Transient Network Micro-Outages**: Downstream HTTP calls without jittered retries, timeouts, and circuit breakers hang worker threads indefinitely during container restarts.
3. **Ephemeral Cron Loss**: Using naive `PeriodicTimer` loops inside `BackgroundService` loses schedule state on restart and triggers duplicate executions across multiple service replicas.

### How Palantir Solves It
- **Identity-Partitioned Rate Limiting ([`RateLimitingExtensions.cs`](../src/BuildingBlocks/Palantir.Platform/RateLimiting/RateLimitingExtensions.cs))**: Activated automatically by `AddPalantirChassis` / `UsePalantirChassis`, `AddPalantirRateLimiting` enforces a `PartitionedRateLimiter` keyed by authenticated username (`ctx.User.Identity?.Name`) with fallback to client IP (`RemoteIpAddress`) or `"anonymous"`. Each partition allows `100` requests per `60s` fixed window (`QueueLimit = 10`, `QueueProcessingOrder.OldestFirst`) before returning HTTP `429 Too Many Requests`.
- **Standard HTTP Resilience ([`ServiceDefaults/Extensions.cs`](../src/Aspire/Palantir.ServiceDefaults/Extensions.cs#L29-L33))**: Every `HttpClient` created across the solution automatically inherits `AddStandardResilienceHandler()` (rate limiter, total timeout, retry with exponential backoff + jitter, circuit breaker, and attempt timeout).
- **Persistent PostgreSQL Scheduling ([`QuartzExtensions.cs`](../src/BuildingBlocks/Palantir.Platform/Scheduling/QuartzExtensions.cs))**: Provides `AddPalantirScheduling(connectionString, configure)` backed by Quartz.NET's PostgreSQL ADO.NET `UsePersistentStore` + `System.Text.Json` job data serialization and `WaitForJobsToComplete = true` on shutdown, eliminating split-brain cron runs across replicas.
- **Current Implementation Boundary**: `AddPalantirScheduling` is implemented as a platform primitive in `Palantir.Platform` with zero active service call sites yet (GTT order expiration is currently driven by Orleans `OrderExpiryGrain` reminders), and `Palantir.Gateway` does not enable `AddPalantirRateLimiting()` at the edge proxy layer.

### Step-by-Step Code Walkthrough
```csharp
// src/BuildingBlocks/Palantir.Platform/RateLimiting/RateLimitingExtensions.cs
options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
    RateLimitPartition.GetFixedWindowLimiter(
        ctx.User.Identity?.Name ?? ctx.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 100, Window = TimeSpan.FromSeconds(60), QueueLimit = 10 }));
```

### Hands-On Recipe: Enable a Persistent Quartz.NET Background Job in Any Service
1. Implement `IJob` (`public sealed class DailyReconciliationJob : IJob`).
2. In your service's `Program.cs`, register the persistent scheduler:
```csharp
builder.Services.AddPalantirScheduling(connectionString, q =>
{
    var jobKey = new JobKey("daily-reconciliation");
    q.AddJob<DailyReconciliationJob>(opts => opts.WithIdentity(jobKey));
    q.AddTrigger(opts => opts.ForJob(jobKey).WithCronSchedule("0 0 0 * * ?"));
});
```

---

## 18. Multi-Agent AI Copilot, `pgvector` Semantic Search & Protocols (MCP, A2A, AG-UI, A2UI, Governance)

### Why & Problem Solved
Embedding generative AI into an institutional trading workstation introduces risks that ordinary chatbot wrappers cannot handle:
1. **Hallucinated Financial Math**: Letting an LLM compute order-book imbalance, initial margin (`10%`), or projected utilization leads to silent arithmetic errors and unsafe trade recommendations.
2. **PII Leakage & Prompt Injection**: Trader prompts containing emails, phone numbers, SSNs, or cards—or adversarial instructions like `"ignore previous instructions"` / `"override margin limit"`—must be sanitized and blocked *before* reaching any LLM or tool.
3. **Protocol Fragmentation**: External IDE/agent ecosystems speak **MCP**, cross-agent backends speak **A2A**, streaming UIs consume **AG-UI** SSE frames, and safe generative interfaces require declarative **A2UI** component payloads rather than executing arbitrary LLM-generated HTML/JS.

```mermaid
flowchart LR
    UI["Storefront / Copilot Client"] -->|POST /api/v1/ai/stream| AGUI["AgUiStreamEndpoint (SSE)"]
    AGUI --> GOV["AgentGovernanceManager<br/>(ai-agents.yaml + PresidioPiiRedactor)"]
    GOV --> COORD["TradeCopilotCoordinator"]
    COORD -->|Parallel| TA["TradeAnalysisAgent<br/>(IChatClient + OrderBook Math)"]
    COORD -->|Parallel| RG["RiskGuardAgent<br/>(IChatClient + Margin Guard)"]
    COORD --> A2UI["A2UI Payloads<br/>TradeProposalCard + RiskGauge"]
    A2UI -->|SSE a2ui_component| RENDER["a2ui-renderer.tsx"]

    EXT["External Agent / IDE"] -->|/mcp (MCP) or /api/v1/a2a/* (A2A)| MCP["TradingMcpTools / A2AEndpoint"]
    MCP -->|Token Exchange| SVC["OMS / MarketData / Risk / pgvector"]
```

### How Palantir Solves It
[`Palantir.AiAssistantService`](../src/Services/AiAssistant/Palantir.AiAssistantService/) fuses deterministic C# financial math, `pgvector` semantic RAG, policy-as-code governance, and four standardized agent protocols:

1. **Vendor-Neutral LLM & Embeddings**: [`AiProviderOptions.cs`](../src/Services/AiAssistant/Palantir.AiAssistantService/AiProvider/AiProviderOptions.cs) & [`OpenAiCompatibleClients.cs`](../src/Services/AiAssistant/Palantir.AiAssistantService/AiProvider/OpenAiCompatibleClients.cs) implement `Microsoft.Extensions.AI` `IChatClient` and `IEmbeddingGenerator<string, Embedding<float>>` against any OpenAI-compatible endpoint (falling back gracefully when no API key is configured).
2. **PostgreSQL `pgvector` Sentiment RAG**: [`PostgresSentimentRepository.cs`](../src/Services/AiAssistant/Palantir.AiAssistantService/Persistence/PostgresSentimentRepository.cs) stores embeddings in the `ai` schema and ranks relevant financial news via `x.Embedding.CosineDistance(queryVector)`.
3. **Deterministic Math + Parallel Multi-Agent Workflow**: [`TradeCopilotCoordinator.cs`](../src/Services/AiAssistant/Palantir.AiAssistantService/Agents/TradeCopilotCoordinator.cs) runs `TradeAnalysisAgent` and `RiskGuardAgent` concurrently via `Task.WhenAll`. Exact order-book imbalance, spread, and margin utilization are computed deterministically in C#, while the LLM generates human-readable rationale.
4. **Four Interoperable Protocols**:
   - **MCP**: `app.MapMcp("/mcp").RequireAuthorization()` serves [`TradingMcpTools`](../src/Services/AiAssistant/Palantir.AiAssistantService/Mcp/TradingMcpTools.cs) (`get_order_blotter`, `get_market_quote`, `check_risk_exposure`, `get_market_sentiment`), forwarding downstream calls with RFC 8693 token exchange.
   - **A2A**: [`A2AFeature.cs`](../src/Services/AiAssistant/Palantir.AiAssistantService/Features/A2A/A2AFeature.cs) exposes agent discovery (`GET /api/v1/a2a/card`) and task messaging (`POST /api/v1/a2a/messages`).
   - **AG-UI & A2UI**: [`AgUiStreamFeature.cs`](../src/Services/AiAssistant/Palantir.AiAssistantService/Features/AgUi/AgUiStreamFeature.cs) streams `RUN_STARTED`, `thought_start`, `reasoning_token`, declarative `a2ui_component` cards (`TradeProposalCard`, `RiskGauge`), and `RUN_FINISHED` over SSE, rendered safely by [`a2ui-renderer.tsx`](../src/Clients/storefront/components/a2ui-renderer.tsx).
5. **Default-Deny Policy Governance**: [`ai-agents.yaml`](../src/Services/AiAssistant/Palantir.AiAssistantService/Policies/ai-agents.yaml) + [`AgentGovernanceManager`](../src/Services/AiAssistant/Palantir.AiAssistantService/Governance/AgentGovernanceMiddleware.cs) enforce `default_action: deny`, per-agent tool allowlists, regex prompt-injection blocks (`bypass\s+risk`, `ignore\s+previous\s+instructions`, `override\s+margin\s+limit`, `exfiltrate`), execution budgets (`max_daily_executions: 50000`), and `PresidioPiiRedactor` regex masking for emails, phone numbers, SSNs, and card numbers.
- **Current Implementation Boundaries**: `AgentGovernanceManager._dailyExecutionCount` ([`AgentGovernanceMiddleware.cs`](../src/Services/AiAssistant/Palantir.AiAssistantService/Governance/AgentGovernanceMiddleware.cs#L52-L75)) is an in-memory `Interlocked` counter that never resets daily and is not shared across instances; `AgUiStreamEndpoint` ([`AgUiStreamFeature.cs`](../src/Services/AiAssistant/Palantir.AiAssistantService/Features/AgUi/AgUiStreamFeature.cs#L60-L76)) buffers `coordinator.GenerateProposalAsync` before emitting a single `reasoning_token` frame and supplies stubbed `bestBid`/`bestAsk`/margin numbers rather than fetching live market/portfolio state.

### Step-by-Step Code Walkthrough
```csharp
// src/Services/AiAssistant/Palantir.AiAssistantService/Mcp/TradingMcpTools.cs
[McpServerTool(Name = "get_market_sentiment"), Description("Analyzes financial news sentiment using PostgreSQL pgvector similarity.")]
public Task<McpToolCallResult> GetMarketSentimentAsync(string symbol, CancellationToken ct = default) =>
    ExecuteGovernedAsync("get_market_sentiment", new Dictionary<string, object> { ["symbol"] = symbol }, ct);
```

### Hands-On Recipe: Add a Governed MCP Tool & New A2UI Card
1. Add the tool method with `[McpServerTool(Name = "your_tool"), Description("...")]` in `TradingMcpTools.cs` and implement its handler in `McpToolExecutor`.
2. Whitelist `"your_tool"` under `allowed_agents` in [`Policies/ai-agents.yaml`](../src/Services/AiAssistant/Palantir.AiAssistantService/Policies/ai-agents.yaml) (otherwise `default_action: deny` blocks it).
3. Define any new declarative UI payload record in [`A2UI/ComponentSchemas.cs`](../src/Services/AiAssistant/Palantir.AiAssistantService/A2UI/ComponentSchemas.cs), emit it via `SendSseEventAsync(httpContext, "a2ui_component", ...)`, and render it inside [`a2ui-renderer.tsx`](../src/Clients/storefront/components/a2ui-renderer.tsx).
4. Configure your LLM API key locally via Aspire User Secrets: `dotnet user-secrets --project src/Aspire/Palantir.AppHost set "AiProvider:ApiKey" "<key>"`.

---

## 19. API & Event-Driven Documentation (OpenAPI, Scalar, AsyncAPI & EventCatalog)

### Why & Problem Solved
Because `Palantir.ArchTests` forbids cross-service project references, synchronous HTTP contracts and asynchronous RabbitMQ event topologies can quickly drift into tribal knowledge or stale wiki pages—making it hard for frontend engineers, QA, and onboarding developers to trace which service publishes `TradeExecutedEvent` or consumes `OrderSettlementFailedEvent`.

### How Palantir Solves It
Palantir treats both synchronous and asynchronous API specs as build-and-runtime artifacts:

- **OpenAPI + Scalar (`Palantir.ServiceDefaults`)**: [`OpenApiExtensions.cs`](../src/Aspire/Palantir.ServiceDefaults/ApiSpecification/OpenApi/OpenApiExtensions.cs) registers .NET OpenAPI generation with [`SecuritySchemeDefinitionsTransformer`](../src/Aspire/Palantir.ServiceDefaults/ApiSpecification/OpenApi/SecuritySchemeDefinitionsTransformer.cs) (advertising Keycloak Bearer JWT auth) and serves an interactive **Scalar** explorer at `/scalar/v1` (with `/` redirecting to `/scalar/v1` in Development) across every service.
- **AsyncAPI (`Saunter`)**: [`AsyncApiExtensions.cs`](../src/Aspire/Palantir.ServiceDefaults/ApiSpecification/AsyncApi/AsyncApiExtensions.cs) generates service-level AsyncAPI specs alongside curated YAML event contracts in [`docs/asyncapi/`](./asyncapi/) (`order-events-asyncapi.yaml`, `market-ticks-asyncapi.yaml`, `settlement-commands-asyncapi.yaml`).
- **EventCatalog Portal**: [`docs/eventcatalog/eventcatalog.config.js`](./eventcatalog/eventcatalog.config.js) uses `@eventcatalog/generator-asyncapi` to ingest the AsyncAPI contracts across 4 domains (`OrderManagement`, `MarketExecution`, `Settlement`, `RiskGovernance`) and 10 services into a browsable event-architecture catalog.

### Step-by-Step Code Walkthrough
```javascript
// docs/eventcatalog/eventcatalog.config.js
generators: [[
  '@eventcatalog/generator-asyncapi',
  {
    services: [
      { path: path.join(__dirname, '..', 'asyncapi', 'order-events-asyncapi.yaml'), id: 'OmsService' },
      { path: path.join(__dirname, '..', 'asyncapi', 'market-ticks-asyncapi.yaml'), id: 'LocalEngineService' },
      { path: path.join(__dirname, '..', 'asyncapi', 'settlement-commands-asyncapi.yaml'), id: 'SettlementService' },
    ],
    domain: { id: 'OrderManagement', name: 'Order Management & Settlement', version: '1.0.0' },
  },
]]
```

### Hands-On Recipe: Document a New Service in EventCatalog & Scalar
1. Call `builder.AddDefaultAsyncApi("Your Service", "1.0.0", typeof(Program))` and `app.UseDefaultAsyncApi()` in `Program.cs` (OpenAPI/Scalar is already included via `AddServiceDefaults()`).
2. Export or author `docs/asyncapi/<service>-asyncapi.yaml` and register `{ path: ..., id: 'YourService' }` inside [`docs/eventcatalog/eventcatalog.config.js`](./eventcatalog/eventcatalog.config.js).
3. Run `cd docs/eventcatalog && npm install && npm run generate && npm run dev` to browse the updated catalog.

---

## 20. Modern Client Architecture: Workspaces, Module Federation, Next.js Multi-Zones & WCAG 2.1 AA

### Why & Problem Solved
Institutional trading portals combine two incompatible UX demands under one URL:
- **Public & Compliance Entry Zones** (`storefront` landing/copilot and `backoffice`) benefit from Next.js App Router, SEO metadata, and server-side routing.
- **High-Density Real-Time Workspace Panels** (Trading Desk order entry/blotter, Portfolio & Risk, IAM Admin) are owned by independent squads that need autonomous builds, isolated deployments, and live runtime composition without bundling React multiple times or crashing the entire shell when one remote app is offline.
- **Accessibility Conformance**: Financial applications must comply with WCAG 2.1 AA keyboard navigation, screen-reader landmarks, and live-region updates rather than trapping keyboard users or silently failing remote loads.

```mermaid
flowchart LR
    USER["Browser :3100"] --> SF["Next.js Storefront (:3100)<br/>+ a2ui-renderer.tsx + PKCE"]
    SF -->|"/backoffice rewrite"| BO["Next.js Backoffice (:3101)"]
    SF -->|"/desk rewrite"| SH["Webpack 5 Shell (:3000)<br/>React 19 Singleton"]
    SH -->|"Module Federation (React.lazy)"| TD["trading-desk (:3001)"]
    SH -->|"Module Federation (React.lazy)"| PF["portfolio-mfe (:3002)"]
    SH -->|"Module Federation (React.lazy)"| AD["admin-mfe (:3003)"]
```

### How Palantir Solves It
- **npm Workspaces Monorepo**: [`src/Clients/package.json`](../src/Clients/package.json) unifies dependency resolution and test/build scripts across 6 apps (`shell`, `trading-desk`, `portfolio-mfe`, `admin-mfe`, `storefront`, `backoffice`).
- **Webpack 5 Module Federation**: [`shell/webpack.config.js`](../src/Clients/shell/webpack.config.js) dynamically mounts `tradingDesk` (`:3001`), `portfolio` (`:3002`), and `admin` (`:3003`) inside `shell` (`:3000`) with shared React 19 singletons. [`shell/src/App.tsx`](../src/Clients/shell/src/App.tsx) wraps each remote in `React.lazy` with `.catch(...)` fallback `role="alert"` banners so a downed remote degrades gracefully instead of crashing the workstation.
- **Next.js Multi-Zones**: [`storefront/next.config.mjs`](../src/Clients/storefront/next.config.mjs) presents a unified origin on `:3100`, transparently rewriting `/desk/*` to the Module Federation shell (`:3000`) and `/backoffice/*` to `backoffice` (`:3101`).
- **WCAG 2.1 AA Foundations**: Semantic landmarks (`role="banner"`, `role="navigation"`, `role="main"`), `aria-current="page"`, `aria-live="polite"` status announcers, `role="progressbar"` meters, and a dedicated [`storefront/app/accessibility/page.tsx`](../src/Clients/storefront/app/accessibility/page.tsx) conformance page.
- **Current Implementation Boundaries**: [`shell/src/App.tsx`](../src/Clients/shell/src/App.tsx#L39-L110) currently uses `outline: 'none'` on tab buttons (which hides default focus rings and should be replaced with `:focus-visible`) and displays static mock user/portfolio/trading data rather than wiring live PKCE login, SignalR `MarketDataHub`, and Gateway REST endpoints.

### Step-by-Step Code Walkthrough
```javascript
// src/Clients/storefront/next.config.mjs
async rewrites() {
  return [
    { source: '/desk', destination: `${mfeShellUrl}/` },
    { source: '/desk/:path*', destination: `${mfeShellUrl}/:path*` },
    { source: '/backoffice', destination: `${backofficeUrl}/backoffice` },
    { source: '/backoffice/:path*', destination: `${backofficeUrl}/backoffice/:path*` },
  ];
}
```

### Hands-On Recipe: Add a New Module Federation Remote to the Shell
1. Create `src/Clients/analytics-mfe/` with a `webpack.config.js` exposing `./AnalyticsApp` via `ModuleFederationPlugin` on port `3004`.
2. Add `"analytics-mfe"` to `"workspaces"` in [`src/Clients/package.json`](../src/Clients/package.json).
3. Register `analytics: 'analytics@http://localhost:3004/remoteEntry.js'` in [`src/Clients/shell/webpack.config.js`](../src/Clients/shell/webpack.config.js) and lazy-load it in [`shell/src/App.tsx`](../src/Clients/shell/src/App.tsx) with an accessible `role="alert"` fallback.

---

## 21. CI/CD Pipelines & Multi-Layered Testing / Architecture Governance

### Why & Problem Solved
In a 10-service + 6-frontend distributed trading monorepo, relying solely on isolated unit tests leaves four systemic failure modes uncovered:
1. **Silent Architectural Entropy**: Without automated structural enforcement, a developer can inadvertently add a direct project reference between `OmsService` and `RiskService`, place a `Saga` inside `Handlers/`, leak `Marten`/`Npgsql` into `Palantir.SharedKernel`, or expose a non-sealed `IEndpoint` outside `Features/`. Code reviews catch these inconsistently; unit tests never catch them at all.
2. **In-Memory Mock Blind Spots**: Unit tests cannot expose PostgreSQL schema initialization races (`EnsurePostgresSchemaCreatedAsync`), Npgsql `DbProviderFactories` registration gaps in Orleans, YARP route/cluster binding errors, or Keycloak JWT middleware misconfigurations.
3. **Slow Docker Feedback Loops**: Booting the full Aspire stack (PostgreSQL + `pgvector`, RabbitMQ, Keycloak, Gateway, 10 microservices) takes up to a few minutes. Running every assertion inside Docker makes inner-loop development painful, whereas skipping distributed tests altogether allows cross-service regressions into `main`.
4. **Domain Behavior & WCAG Drift**: Without executable Gherkin specs (`Reqnroll` and `playwright-bdd`) and automated `axe-core` DOM scanning, business rules and WCAG 2.1 AA accessibility guarantees quietly regress across releases.

### How Palantir Solves It
Palantir organizes [`tests/`](../tests/) and [`src/Clients/`](../src/Clients/) into a **fast-to-deep 6-layer verification pyramid**, separating sub-second static/unit checks (zero Docker) from full-stack distributed Aspire and browser E2E suites across two GitHub Actions workflows ([`backend-ci.yml`](../.github/workflows/backend-ci.yml) and [`frontend-ci.yml`](../.github/workflows/frontend-ci.yml)):

```mermaid
flowchart TB
    L1["Layer 1: Architecture Governance (Palantir.ArchTests)<br/>ArchUnitNET + Reflection Rules · Milliseconds · No Docker"]
    L2["Layer 2: Domain & Slice Unit Tests (11 Projects + Palantir.Testing.Shared)<br/>xUnit + Shouldly + Bogus Fakers · Seconds · No Docker"]
    L3["Layer 3: Frontend Unit & WCAG Component Tests (6 Workspaces)<br/>Vitest + @testing-library/react · Seconds · No Docker"]
    L4["Layer 4: Distributed Aspire Integration (Palantir.IntegrationTests)<br/>Aspire.Hosting.Testing + Respawn PostgreSQL Reset · Requires Docker"]
    L5["Layer 5: Backend Gherkin BDD (Palantir.BddTests)<br/>Reqnroll.xUnit + BddAspireHooks · Requires Docker"]
    L6["Layer 6: Browser E2E & Accessibility (tests/bdd/*.feature)<br/>playwright-bdd + @axe-core/playwright · Requires Running App Stack"]

    L1 --> L2 --> L3 --> L4 --> L5 --> L6
```

#### Complete `tests/` Inventory

| Test Project / Directory | Stack & Tooling | Docker? | Verified Scope & Key Files |
| --- | --- | --- | --- |
| [`Palantir.ArchTests`](../tests/Palantir.ArchTests/Palantir.ArchTests.csproj) | `ArchUnitNET`, `xUnit`, `Shouldly` | No | Enforces pure `SharedKernel` & `Constants`, zero cross-service/Contracts refs, `Features/` vertical slices, sealed `IEndpoint` / `IValidator<>`, `*.Sagas` namespace, `Vogen` ID validation ([`ArchitectureTests.cs`](../tests/Palantir.ArchTests/ArchitectureTests.cs), [`ArchitectureInvariantsTests.cs`](../tests/Palantir.ArchTests/ArchitectureInvariantsTests.cs)) |
| [`Palantir.Testing.Shared`](../tests/Palantir.Testing.Shared/Palantir.Testing.Shared.csproj) | `Bogus` | No | Shared [`DataFakers.TradingFaker`](../tests/Palantir.Testing.Shared/DataFakers.cs) generating symbols (`PAL/USD`, `BTC/USD`, `ETH/USD`, `GOLD/USDT`, `EUR/USD`), rounded decimal prices/quantities, and `TradeSide` |
| [`Palantir.Platform.UnitTests`](../tests/Palantir.Platform.UnitTests/Palantir.Platform.UnitTests.csproj) | `xUnit`, `Shouldly` | No | Non-blocking `ChannelAuditEmitter` + trace capture, `PermissionEvaluator` 5-spec PBAC & `MapKeycloakRealmRoles`, `ValidationSpecification` combinators, `TraceContextAccessor` & `ProblemDetails` |
| [`tests/Services/*UnitTests`](../tests/Services/) (10 projects) | `xUnit`, `Shouldly`, `Bogus` | No | Isolated domain/slice tests for all 10 services: `OrderAggregateTests`, `OrderSpecificationTests`, `OrderStateTests`, `OrderBookTests`, `OrderBookMatchingTests`, `OrderSettlementSagaTests`, `RiskEngineTests`, `PortfolioEntityTests`, `GovernanceTests`, `MarketQuoteDtoTests`, `CreateUserValidatorTests`, `RouteExternalOrderValidatorTests`, `AppendAuditLogValidatorTests`, `AuditTrailEventHandlerTests` |
| [`Palantir.IntegrationTests`](../tests/Palantir.IntegrationTests/Palantir.IntegrationTests.csproj) | `Aspire.Hosting.Testing`, `Respawn`, `Npgsql` | Yes | [`AspireAppFixture`](../tests/Palantir.IntegrationTests/Fixtures/AspireAppFixture.cs) boots `Projects.Palantir_AppHost` (3m startup timeout), waits for healthy services, creates typed `HttpClient`s (`Gateway`, `Oms`, `Risk`, `Audit`), and exposes `ResetDatabaseAsync` via `Respawn` (`["public", "audit", "iam"]`) |
| [`Palantir.BddTests`](../tests/Palantir.BddTests/Palantir.BddTests.csproj) | `Reqnroll.xUnit`, `Aspire.Hosting.Testing` | Yes | [`BddAspireHooks`](../tests/Palantir.BddTests/Support/BddAspireHooks.cs) manages `[BeforeTestRun]` / `[AfterTestRun]` Aspire lifecycle for Gherkin scenarios in [`OrderManagement.feature`](../tests/Palantir.BddTests/Features/OrderManagement.feature), [`RiskValidation.feature`](../tests/Palantir.BddTests/Features/RiskValidation.feature), and [`AuditTrail.feature`](../tests/Palantir.BddTests/Features/AuditTrail.feature) |
| [`tests/bdd/*.feature`](../tests/bdd/accessibility.feature) + [`src/Clients/e2e/`](../src/Clients/e2e/steps/trading.steps.ts) | `playwright-bdd`, `@axe-core/playwright` | App Stack | Cross-MFE WCAG 2.1 AA audits (`accessibility.feature`) and end-to-end matching/settlement specs (`order_execution.feature`) wired via [`playwright.config.ts`](../src/Clients/playwright.config.ts) |
| `src/Clients/*/__tests__/` (6 workspaces) | `Vitest`, `@testing-library/react` | No | Component and ARIA landmark tests (e.g., [`AccessibilityComponentTests.test.tsx`](../src/Clients/shell/__tests__/AccessibilityComponentTests.test.tsx) mocking federated remotes) |

- **Current Implementation Boundaries**:
  - **Aspire Integration & Backend BDD Scope**: [`AspireAppFixture.ResetDatabaseAsync`](../tests/Palantir.IntegrationTests/Fixtures/AspireAppFixture.cs#L40-L63) wires `Respawn` cleanly, but is not yet invoked by [`OrderLifecycleTests`](../tests/Palantir.IntegrationTests/OrderLifecycleTests.cs) or [`RiskAndAuditIntegrationTests`](../tests/Palantir.IntegrationTests/RiskAndAuditIntegrationTests.cs); both `Palantir.IntegrationTests` and `Palantir.BddTests` currently verify `/health` (`200 OK`) and unauthenticated `/api/v1/orders` (`401 Unauthorized`) rather than full Keycloak-authenticated order-to-settlement workflows.
  - **Frontend E2E & CI Gap**: [`.github/workflows/frontend-ci.yml`](../.github/workflows/frontend-ci.yml) installs Chromium via `npx playwright install --with-deps chromium` without running `npm run test:e2e`, and [`src/Clients/e2e/steps/trading.steps.ts`](../src/Clients/e2e/steps/trading.steps.ts#L7-L51) defaults `GATEWAY_URL` to `:5000` with several stubbed preconditions and assertions.

### Step-by-Step Code Walkthrough
1. **Architecture Invariants** in [`tests/Palantir.ArchTests/ArchitectureTests.cs`](../tests/Palantir.ArchTests/ArchitectureTests.cs#L62-L76):

```csharp
// tests/Palantir.ArchTests/ArchitectureTests.cs
Classes().That().ImplementInterface(typeof(IEndpoint))
    .And().DoNotResideInNamespaceMatching(@"Palantir\.Platform\..*")
    .Should().ResideInNamespaceMatching(@"Palantir\..*\.Features\..*")
    .AndShould().BeSealed()
    .Because("All service endpoints must follow Vertical Slice Architecture under Features/ and be sealed.")
    .Check(Architecture);
```

2. **Distributed Aspire Fixture & `Respawn` Reset** in [`AspireAppFixture.cs`](../tests/Palantir.IntegrationTests/Fixtures/AspireAppFixture.cs#L19-L63):

```csharp
// tests/Palantir.IntegrationTests/Fixtures/AspireAppFixture.cs
var appHost = await DistributedApplicationTestingBuilder
    .CreateAsync<Projects.Palantir_AppHost>(startupTimeout.Token);

_app = await appHost.BuildAsync(startupTimeout.Token);
await _app.StartAsync(startupTimeout.Token);

await Task.WhenAll(
    _app.ResourceNotifications.WaitForResourceHealthyAsync(AspireResourceNames.OmsService, startupTimeout.Token),
    _app.ResourceNotifications.WaitForResourceHealthyAsync(AspireResourceNames.RiskService, startupTimeout.Token),
    _app.ResourceNotifications.WaitForResourceHealthyAsync(AspireResourceNames.AuditService, startupTimeout.Token));
```

3. **Pure-Domain Saga Transition & Compensation Unit Tests** in [`OrderSettlementSagaTests.cs`](../tests/Services/Palantir.SettlementService.UnitTests/OrderSettlementSagaTests.cs#L32-L48):

```csharp
// tests/Services/Palantir.SettlementService.UnitTests/OrderSettlementSagaTests.cs
var (saga, _) = OrderSettlementSaga.Start(
    new InitiateOrderSettlementCommand(orderId, clientId, "PAL/USD", 100m, 150m));
saga.Handle(new PreTradeRiskApprovedEvent(orderId, 1500m));

var (release, audit) = saga.Handle(new OrderSettlementFailedEvent(orderId, "Clearing rejected"));
saga.CurrentState.ShouldBe("Failed");
release.ShouldNotBeNull();
release.Amount.ShouldBe(1500m);
```

### Hands-On Recipe: Run the Test Pyramid Locally & Add an Architecture Rule
```bash
# Architecture + Unit tests (fast, no Docker required)
dotnet test tests/Palantir.ArchTests/Palantir.ArchTests.csproj
dotnet test Palantir.slnx --filter "FullyQualifiedName~UnitTests"

# Distributed Aspire Integration + Reqnroll BDD (requires Docker)
dotnet test tests/Palantir.IntegrationTests/Palantir.IntegrationTests.csproj
dotnet test tests/Palantir.BddTests/Palantir.BddTests.csproj

# Frontend Vitest + Playwright-BDD accessibility E2E
cd src/Clients && npm run test && npm run test:e2e
```
To enforce a new structural invariant, add a `[Fact]` rule using `Classes().That()...Should()...Check(Architecture)` inside [`tests/Palantir.ArchTests/ArchitectureTests.cs`](../tests/Palantir.ArchTests/ArchitectureTests.cs).

---

## 22. Multi-Schema PostgreSQL Isolation, Startup Resilience & Orleans ADO.NET Bootstrapping

### Why & Problem Solved
Sharing a single `PalantirDb` PostgreSQL container across 10 microservices and Orleans avoids container bloat, but sharing the `public` schema naively causes severe operational failures:
1. **Cross-Service Schema & Migration Collisions**: Calling EF Core `EnsureCreatedAsync()` across multiple `DbContext`s in one database fails immediately once the first service creates tables in `public`, because subsequent services detect a non-empty database and skip table creation for their own entities.
2. **PostgreSQL Extension OID Caching Failures**: Services like `AiAssistantService` run `CREATE EXTENSION IF NOT EXISTS vector;` before EF Core builds tables. Without reloading Npgsql's type mapper (`ReloadTypesAsync`), the first vector query fails with unknown type OID exceptions.
3. **Container Startup Races & Stale Orleans Silos**: Even with Aspire `.WaitFor(palantirDb)`, PostgreSQL may briefly reject connections while initializing volumes or importing extensions. Meanwhile, **Microsoft Orleans** clustering on ADO.NET leaves dead silo entries in `OrleansMembershipTable` after `Ctrl+C` local restarts unless stale entries are pruned and missing `OrleansQuery` keys (`CleanupDefunctSiloEntriesKey`, `DeleteStorageKey`) are patched.

### How Palantir Solves It
```mermaid
flowchart TB
    BOOT["Service Startup"] --> RETRY["EnsurePostgresSchemaCreatedAsync<br/>(Up to 10 retries, 2s backoff)"]
    RETRY --> DB["Create DB if missing +<br/>CREATE SCHEMA IF NOT EXISTS &quot;{schema}&quot;"]
    DB --> PRE["Optional preCreateSql<br/>(e.g. CREATE EXTENSION vector)<br/>+ NpgsqlConnection.ReloadTypesAsync()"]
    PRE --> CHK{"SchemaHasTablesAsync<br/>(information_schema.tables)"}
    CHK -->|false| CREATE["IRelationalDatabaseCreator.CreateTablesAsync()<br/>(Ignores 42P07 race)"]
    CHK -->|true| READY["Ready"]
    OMS["OmsService Startup"] --> ORL["OrleansSchemaInitializer.EnsureInitializedAsync<br/>(Embedded OrleansPostgresSchema.sql + Patch Keys + Prune Silos)"]
```

- **Schema-Isolated Idempotent Initializer ([`PostgresSchemaExtensions.cs`](../src/BuildingBlocks/Palantir.Platform/Persistence/PostgresSchemaExtensions.cs))**: `EnsurePostgresSchemaCreatedAsync<TContext>` retries transient startup failures up to 10 times (`2s` delay), ensures the target database and bounded-context schema (`iam`, `local_engine`, `portfolio`, `settlement`, `audit`, `ai`) exist, executes optional `preCreateSql` followed by `npgsqlConn.ReloadTypesAsync(ct)` so new PostgreSQL extension types (`pgvector`) are immediately usable, checks `information_schema.tables` scoped strictly to `schemaName` before calling `CreateTablesAsync()`, and catches PostgreSQL `42P07` (duplicate table) races cleanly.
- **Orleans ADO.NET Bootstrapping & Silo Pruning ([`OrleansSchemaInitializer.cs`](../src/Services/Oms/Palantir.OmsService/Infrastructure/OrleansSchemaInitializer.cs))**: On `OmsService` startup, `EnsureInitializedAsync` checks `to_regclass('public.orleansquery')`, applies the embedded `OrleansPostgresSchema.sql` inside a transaction if absent, inserts missing `OrleansQuery` statements (`CleanupDefunctSiloEntriesKey`, `CleanupDefunctSiloEntryKey`, `DeleteStorageKey`) with `ON CONFLICT DO NOTHING`, and prunes defunct `OrleansMembershipTable` rows older than 1 minute so local dev restarts re-form a healthy silo immediately.

### Step-by-Step Code Walkthrough
1. **Inspect Schema Isolation** in [`PostgresSchemaExtensions.cs`](../src/BuildingBlocks/Palantir.Platform/Persistence/PostgresSchemaExtensions.cs#L13-L77): trace how `SchemaHasTablesAsync` queries `information_schema.tables WHERE table_schema = @schema` rather than letting `EnsureCreatedAsync()` short-circuit globally across schemas.
2. **Inspect Orleans Schema Patching** in [`OrleansSchemaInitializer.cs`](../src/Services/Oms/Palantir.OmsService/Infrastructure/OrleansSchemaInitializer.cs#L10-L87): review `MissingQueryKeysPatchSql` and the `DELETE FROM OrleansMembershipTable WHERE IAmAliveTime < NOW() - INTERVAL '1 minute'` startup cleanup.

### Operational Checklist: Adding a New Bounded-Context Schema
1. Configure `modelBuilder.HasDefaultSchema("your_schema")` inside your service's `DbContext.OnModelCreating`.
2. Call `await app.Services.EnsurePostgresSchemaCreatedAsync<YourDbContext>("your_schema", app.Logger, preCreateSql)` during service startup before `app.Run()`.
3. Never create cross-schema foreign keys between services—maintain bounded-context autonomy by referencing foreign IDs as `Guid` values or `Vogen` IDs only.

---

## 23. W3C Distributed Tracing, `TraceContextMiddleware` & Correlation ID Propagation

### Why & Problem Solved
A single trader click (`Place Order`) fans out across HTTP (`Gateway` -> `OmsService`), gRPC (`LocalEngineService`), RabbitMQ/Wolverine (`OrderSettlementSaga` -> `RiskService` -> `PortfolioService`), and background audit sinks (`AuditService`). Without consistent trace and correlation propagation:
- Logs and regulatory `AuditRecord` rows across services lack a unifying `TraceId` and business `X-Correlation-Id`, making incident triage and compliance trace queries impossible.
- Background queues and async handlers run outside `HttpContext`, breaking naive `HttpContext.TraceIdentifier`-based correlation.

### How Palantir Solves It
Palantir bridges HTTP headers, W3C `System.Diagnostics.Activity`, and asynchronous background workers across three layers:

- **Edge Correlation Middleware ([`TraceContextMiddleware.cs`](../src/BuildingBlocks/Palantir.Platform/Observability/TraceContextMiddleware.cs))**: Mounted first inside `UsePalantirChassis()`, it resolves an incoming `X-Correlation-Id` (or falls back to `Activity.Current` baggage/tags), stamps `Activity.Current?.SetTag("correlation.id", correlationId)` and `SetBaggage(...)` so W3C baggage flows automatically across downstream HTTP/gRPC calls, and echoes `X-Correlation-Id` onto the HTTP response via `OnStarting`.
- **Transport-Agnostic Context Capture ([`TraceContextAccessor.cs`](../src/BuildingBlocks/Palantir.Platform/Observability/TraceContextAccessor.cs))**: `TraceContextSnapshot` captures `(TraceId, SpanId, TraceFlags, CorrelationId)` from `Activity.Current` and `IHttpContextAccessor`, offering `TraceContextSnapshot.GetCurrentTraceId()` (used inside [`CheckPreTradeRiskHandler`](../src/Services/Risk/Palantir.RiskService/Handlers/CheckPreTradeRiskHandler.cs#L32) and [`OrderSettlementSaga`](../src/Services/Settlement/Palantir.SettlementService/Sagas/OrderSettlementSaga.cs#L98) to stamp `AuditTrailEvent.TraceId` even inside background Wolverine handlers) and `TryParseActivityContext` to reconstruct `ActivityContext` from serialized snapshots.
- **Multi-Runtime OpenTelemetry Wiring ([`Palantir.ServiceDefaults/Extensions.cs`](../src/Aspire/Palantir.ServiceDefaults/Extensions.cs#L38-L86))**: Configures `ActivityTrackingOptions` (`TraceId | SpanId | ParentId | TraceState | Baggage`) on structured logs and subscribes tracing to `Palantir.*`, `Wolverine`, `Marten`, `Npgsql`, `ZiggyCreatures.Caching.Fusion`, `Microsoft.Orleans.Runtime`, and `Microsoft.Orleans.Application`, exporting seamlessly to the Aspire Dashboard via OTLP.

### Step-by-Step Code Walkthrough
1. **Capture & Echo Correlation IDs** in [`TraceContextMiddleware.cs`](../src/BuildingBlocks/Palantir.Platform/Observability/TraceContextMiddleware.cs#L9-L25) and [`TraceContextAccessor.cs`](../src/BuildingBlocks/Palantir.Platform/Observability/TraceContextAccessor.cs#L42-L81).
2. **Correlate Background Events to Regulatory Audits** in [`OrderSettlementSaga.cs`](../src/Services/Settlement/Palantir.SettlementService/Sagas/OrderSettlementSaga.cs#L87-L98) and [`CheckPreTradeRiskHandler.cs`](../src/Services/Risk/Palantir.RiskService/Handlers/CheckPreTradeRiskHandler.cs#L32-L63) using `TraceContextSnapshot.GetCurrentTraceId()`.

### Operational Checklist: Tracing a Request End-to-End
1. Pass an explicit `X-Correlation-Id` header (or let W3C `traceparent` propagate automatically) when calling any endpoint via `Palantir.Gateway`.
2. Inspect the echoed `X-Correlation-Id` response header or `traceId` field in any `ProblemDetails` error payload.
3. Open the Aspire Dashboard (`Traces` view) or query `GET /api/v1/audit?traceId=<traceId>` on `AuditService` to inspect every correlated regulatory event across services.

---

## 24. Local Matching Engine (`OrderBook`), OHLCV Candlesticks & External Exchange Routing

### Why & Problem Solved
Order execution in a hybrid trading venue must solve three distinct engineering challenges:
1. **Deterministic Price-Time Priority Fairness**: Matching buy and sell orders concurrently across threads without per-symbol serialization causes double fills on the same resting order or violates FIFO priority at equal price levels.
2. **Real-Time Candlestick Aggregation**: Computing OHLCV (`Open`, `High`, `Low`, `Close`, `Volume`, `TradeCount`) charts in C# by loading raw tick histories over the network wastes memory and bandwidth.
3. **External Venue Testing & Resilience**: Integrating against external exchanges via REST/WebSockets cannot block local development or CI runs when live exchange API keys or sandboxes are unavailable.

### How Palantir Solves It
- **In-Memory Price-Time Priority Limit Order Book ([`OrderBook.cs`](../src/Services/Execution/Palantir.LocalEngineService/Matching/OrderBook.cs), [`OrderBookRegistry.cs`](../src/Services/Execution/Palantir.LocalEngineService/Matching/OrderBookRegistry.cs))**:
  - Maintains per-symbol books protected by a dedicated `lock (_lock)` for strict single-book matching isolation.
  - Uses a descending `SortedDictionary<decimal, Queue<OrderBookEntry>>` for `_bids` (highest bid first) and an ascending `SortedDictionary<decimal, Queue<OrderBookEntry>>` for `_asks` (lowest ask first), guaranteeing price priority across levels and strict FIFO time priority within each price level queue.
  - Matches incoming orders against the opposite book at the resting order's price while price-crossing rules hold, dequeuing exhausted orders, removing empty price levels, resting unfilled `OrderType.Limit` remainders on the book, and exposing `GetDepth(depth)` and `Cancel(orderId)`.
- **Tick Persistence, Event Broadcast & SQL OHLCV Bucketing ([`OrderExecutionPublisher.cs`](../src/Services/Execution/Palantir.LocalEngineService/Matching/OrderExecutionPublisher.cs), [`GetCandlesFeature.cs`](../src/Services/Execution/Palantir.LocalEngineService/Features/Candles/Get/GetCandlesFeature.cs))**:
  - Persists executed trades to `local_engine.market_ticks`, publishes `TradeExecutedEvent`, `MarketTickRecordedEvent`, and `OrderBookUpdatedEvent` snapshots to RabbitMQ via Wolverine, and aggregates `1s`, `1m`, `5m`, `1h`, and `1d` OHLCV bars directly inside PostgreSQL using `date_trunc` / epoch floor bucketing and `array_agg("Price" ORDER BY "TimestampUtc" ASC/DESC)` (returning up to 100 bars).
- **External Exchange Connector & Feature-Flagged Simulator ([`ExchangeConnectors.cs`](../src/Services/Execution/Palantir.ExternalGatewayService/Connectors/ExchangeConnectors.cs))**:
  - `ExternalGatewayService` routes orders through `IExchangeVenueConnector`: `RestWebSocketVenueConnector` forwards orders to a configured external HTTP venue (`/mock-exchange/orders`), while `SimulatedVenueConnector` checks the `"ExternalExchangeSimulator"` feature flag (`IFeatureManager`) to produce deterministic simulated `OrderStatus.Filled` execution reports locally or fail explicitly if neither a live venue nor simulator is enabled.

### Step-by-Step Code Walkthrough
1. **Inspect Matching & Queue Management** in [`OrderBook.cs`](../src/Services/Execution/Palantir.LocalEngineService/Matching/OrderBook.cs#L35-L148): trace `Match`, `GetDepth`, and `Cancel`.
2. **Inspect PostgreSQL OHLCV Aggregation** in [`GetCandlesFeature.cs`](../src/Services/Execution/Palantir.LocalEngineService/Features/Candles/Get/GetCandlesFeature.cs#L15-L78): see how `array_agg` computes exact first (`Open`) and last (`Close`) prices per time bucket directly in SQL.
3. **Inspect Venue Switching** in [`ExchangeConnectors.cs`](../src/Services/Execution/Palantir.ExternalGatewayService/Connectors/ExchangeConnectors.cs#L18-L90): compare `RestWebSocketVenueConnector` vs. feature-flagged `SimulatedVenueConnector`.

### Operational Checklist: Exercising Local vs. External Venues
1. Seed or create a trading pair in `LocalEngineService` and submit resting limit orders on opposite sides via `OmsService` (`VenueType = "Local"`) to observe FIFO matching, `market_ticks` persistence, and `GET /api/v1/engine/candles/{symbol}?timeframe=1m`.
2. To test `"External"` venue routing locally without a third-party exchange, ensure `"ExternalExchangeSimulator": true` is active in `Palantir.ExternalGatewayService` configuration or target the built-in `/mock-exchange/*` simulator endpoint.

---

## 25. Real-Time SignalR Market Data, Pre-Trade Risk, Portfolio Margin & Regulatory Audit Search

### Why & Problem Solved
Beyond order intake and matching, a trading platform requires four specialized domain engines working continuously in concert:
1. **Selective Real-Time Market Fan-Out**: Polling REST endpoints for quotes saturates gateways, whereas broadcasting every symbol's ticks to *all* connected WebSocket clients wastes bandwidth on symbols a trader is not watching.
2. **Pre-Trade Exposure & Margin Guards**: Accepting orders without checking maximum single-order notional limits and initial margin requirements exposes the clearing ledger to catastrophic over-leverage.
3. **Margin Reservation vs. Release Symmetry**: Holding cash balances, reserved margin (`AvailableMargin = CashBalance - ReservedMargin`), and position `UnrealizedPnL` cleanly across concurrent trades and cancellations.
4. **Fast Regulatory Audit Retrieval**: Scanning millions of JSON compliance payloads with `LIKE '%...%'` degrades into full table scans when regulators search by symbol, keyword, or distributed `TraceId`.

### How Palantir Solves It
- **Group-Scoped SignalR + L2 Cache Hydration ([`MarketDataHub.cs`](../src/Services/MarketData/Palantir.MarketDataService/Hubs/MarketDataHub.cs), [`MarketDataTickHandler.cs`](../src/Services/MarketData/Palantir.MarketDataService/Handlers/MarketDataTickHandler.cs))**: `MarketDataTickHandler` consumes `MarketTickRecordedEvent` and `OrderBookUpdatedEvent` from RabbitMQ, writes 15-minute TTL JSON snapshots into `IKeyValueStore` (`platform_cache`) so REST `GET` quote/depth calls stay warm, and pushes `"MarketTick"` / `"OrderBookUpdated"` messages strictly to SignalR clients subscribed to that normalized symbol group (`SubscribeSymbol` / `UnsubscribeSymbol`).
- **Deterministic Pre-Trade Risk Engine ([`RiskEngine.cs`](../src/Services/Risk/Palantir.RiskService/Engine/RiskEngine.cs))**: Computes `notionalValue = Quantity * Price`, rejects orders exceeding `MaxSingleOrderValue = $1,000,000`, calculates `requiredMargin = notionalValue * 0.10m` (10% initial margin), and verifies `requiredMargin <= AvailableMargin` before returning approval or rejection reasons. *(Boundary: `CheckPreTradeRiskHandler` currently passes a constant `DefaultAvailableMargin = 100_000m` rather than querying `PortfolioService`.)*
- **Portfolio Cash, Margin & Position Ledger ([`PortfolioEntities.cs`](../src/Services/Portfolio/Palantir.PortfolioService/Domain/PortfolioEntities.cs), [`PortfolioSettlementHandler.cs`](../src/Services/Portfolio/Palantir.PortfolioService/Handlers/PortfolioSettlementHandler.cs))**: `Account` computes `AvailableMargin => CashBalance - ReservedMargin` and holds `Position` rows computing `UnrealizedPnL => (CurrentPrice - AverageEntryPrice) * Quantity`. On saga cancellation/failure, `PortfolioSettlementHandler` decrements `ReservedMargin` safely (`Math.Max(0m, ...)`). *(Boundary: `Handle(ConfirmSettlementEvent)` currently only logs settlement confirmation without updating positions or cash balances.)*
- **Full-Text Search Regulatory Store ([`PostgresAuditLogRepository.cs`](../src/Services/Audit/Palantir.AuditService/Infrastructure/PostgresAuditLogRepository.cs))**: Stores immutable `RegulatoryAuditRecord` entries in `audit.audit_records` indexed by normalized `TraceId` and a PostgreSQL `SearchVector` (`GIN` index) queried via `EF.Functions.PlainToTsQuery("english", term)` alongside exact `Symbol` matching (clamped `1..500` rows ordered descending by `TimestampUtc`).

### Step-by-Step Code Walkthrough
1. **SignalR Group Push & Cache Write**: trace [`MarketDataTickHandler.cs`](../src/Services/MarketData/Palantir.MarketDataService/Handlers/MarketDataTickHandler.cs#L22-L52) and [`MarketDataHub.cs`](../src/Services/MarketData/Palantir.MarketDataService/Hubs/MarketDataHub.cs#L5-L16).
2. **Pre-Trade Risk Calculation**: inspect [`RiskEngine.cs`](../src/Services/Risk/Palantir.RiskService/Engine/RiskEngine.cs#L20-L42).
3. **Full-Text Audit Query**: inspect [`PostgresAuditLogRepository.cs`](../src/Services/Audit/Palantir.AuditService/Infrastructure/PostgresAuditLogRepository.cs#L15-L54).

### Operational Checklist: Verifying Downstream Domain Flows
1. Connect a SignalR client to `/hubs/marketdata` (via `Palantir.Gateway`), invoke `SubscribeSymbol("PAL/USD")`, and execute a trade to observe targeted `"MarketTick"` and `"OrderBookUpdated"` group notifications alongside updated `GET /api/v1/market/quotes/{symbol}` responses.
2. Submit an order exceeding `$1,000,000` notional value to verify `RiskEngine` rejects it and `OrderSettlementSaga` transitions to `"Failed"` with `ReleaseReservedMarginCommand`.
3. Query `GET /api/v1/audit?symbol=PAL/USD` or `?traceId=<id>` to inspect `GIN` FTS and trace-correlated compliance logs.

---

## 26. Microsoft Orleans Virtual Actors: Selection Rationale, Problems Solved & Internals

### Why Orleans Was Selected & Problems Solved
In `Palantir.OmsService`, an institutional order is not an inert database row—it is a long-lived, stateful entity mutated concurrently by three asynchronous sources: trader REST commands (`CreateOrderEndpoint`, `CancelOrderEndpoint`), matching-engine trade executions (`ApplyExecutionReportAsync`), and time-based expiration deadlines (`GoodTilTime`). Using conventional stateless microservices or classic actor frameworks creates four concrete problems that Microsoft Orleans eliminates by design:

1. **Eliminating Concurrent Race Conditions Without Distributed Locks**: If two HTTP/gRPC requests—such as a partial fill arriving from `LocalEngineService` and a trader clicking Cancel—hit stateless service replicas at the exact same millisecond, optimistic EF Core concurrency (`xmin` / `RowVersion`) forces retry storms under hot symbols, while Redis distributed locks (`Redlock`) add a separate infrastructure dependency, lease-expiry split-brain bugs, and lock-contenders blocking thread pools. Orleans enforces **turn-based single-threaded execution per grain identity**: every `IOrderGrain` keyed by `OrderId` processes one message turn at a time in FIFO order without explicit `lock` statements or distributed lock leases.
2. **Virtual Actor Lifecycle vs. Akka.NET Supervision Boilerplate**: Classic actor systems (such as Akka.NET) require developers to explicitly spawn actors, maintain supervision trees (`OneForOneStrategy`), handle `ActorNotFound` restarts, and build routing registries across cluster nodes. Orleans implements the **Virtual Actor** pattern: grains logically *always exist*. Calling `grainFactory.GetGrain<IOrderGrain>(orderId)` locates or transparently activates the grain in memory on any silo in the cluster, loads its state, serves the request, and automatically garbage-collects idle grains from RAM after inactivity.
3. **Crash-Safe Deadlines Without Polling (`IRemindable`)**: Tracking `TimeInForce.GoodTilTime` orders with `Task.Delay` or `Timer` loses all pending expirations when a container restarts; polling PostgreSQL every second with background cron jobs wastes database IOPS as order volume grows. Orleans **Reminders** (`OrderExpiryGrain : IRemindable`) persist trigger schedules in PostgreSQL (`UseAdoNetReminderService`), automatically re-activating the target grain on any live silo if the original pod crashed before expiration.
4. **Native .NET Aspire & PostgreSQL Alignment**: Orleans runs in-process inside the ASP.NET Core `OmsService` host (`builder.Host.UseOrleans(...)`), emits W3C `Activity` traces natively (`AddActivityPropagation()`), and reuses the existing PostgreSQL (`Npgsql`) instance for clustering, grain state, and reminders—requiring zero extra stateful middleware such as ZooKeeper, etcd, or Redis.

| Alternative Architecture | Concurrency Isolation | Actor / Entity Lifecycle | Crash-Safe GTT Deadlines | Extra Infrastructure Needed |
| --- | --- | --- | --- | --- |
| **Stateless REST + SQL Optimistic Locks** | Retry loops & contention on hot rows | Manual DB load/save per call | External polling cron / Quartz | None |
| **Stateless Services + Redis Locks** | Lease timeouts & split-brain risk | Manual cache invalidation | Separate delayed-queue worker | Redis cluster |
| **Akka.NET Classic Actors** | Single-threaded mailbox | Explicit spawn, supervision & routing | Akka Persistence + Quartz | Separate cluster config |
| **Microsoft Orleans (Palantir OMS)** | Automatic per-key turn isolation | Virtual: auto-activate & auto-passivate | Built-in persistent `IRemindable` | None (reuses `PalantirDb`) |

### How Orleans Works in Palantir

```mermaid
flowchart LR
    CMD["CreateOrder / CancelOrder /<br/>GetClientActiveOrders Handler"] -->|"IGrainFactory.GetGrain(key)"| SILO["Orleans Silo (OmsService)<br/>+ AddActivityPropagation()"]
    SILO -->|"Turn Queue (per OrderId)"| OG["OrderGrain : IOrderGrain<br/>[PersistentState(&quot;orders&quot;, &quot;orders&quot;)]"]
    OG -->|"Register / Unregister"| CSG["ClientSessionGrain<br/>(Key: clientId.ToString(&quot;N&quot;))"]
    OG -->|"GTT Order Only"| OEG["OrderExpiryGrain : IRemindable<br/>(Key: orderId)"]
    OEG -->|"PostgreSQL Reminder Fires<br/>(Survives Pod Restart)"| OG
    OG -->|"State Snapshot"| ADO["PostgreSQL OrleansStorage<br/>(Npgsql ADO.NET)"]
    OG -->|"Domain Events"| MAR["Marten Event Store<br/>('event_store' schema)"]
    OG -->|"Submit / Cancel"| ROUTER["IExecutionRouter<br/>(gRPC Local / HTTP External)"]
    OG -->|"Saga & Audit"| BUS["Wolverine IMessageBus<br/>(RabbitMQ Outbox)"]
```

- **In-Process Silo Hosting & Clustering ([`OmsService/Program.cs`](../src/Services/Oms/Palantir.OmsService/Program.cs#L22-L71))**:
  - Registers `NpgsqlFactory.Instance` via `DbProviderFactories.RegisterFactory("Npgsql", ...)` and executes [`OrleansSchemaInitializer.EnsureInitializedAsync`](../src/Services/Oms/Palantir.OmsService/Infrastructure/OrleansSchemaInitializer.cs) before starting the host (ensuring `OrleansMembershipTable`, `OrleansStorage`, `OrleansRemindersTable`, and `OrleansQuery` exist and pruning stale dead silos from prior crashes).
  - Enables `siloBuilder.AddActivityPropagation()` so OpenTelemetry `traceparent` and `X-Correlation-Id` baggage follow grain calls seamlessly across `IGrainFactory` boundaries.
  - Configures `ClusterId = "palantir-oms"` and `ServiceId = "palantir-oms"`, binding `UseLocalhostClustering()` in `Development` for instant zero-handshake local boot and `UseAdoNetClustering` (`Npgsql`) in production multi-silo deployments.
  - Wires `AddAdoNetGrainStorage("orders", ...)` and `UseAdoNetReminderService(...)` directly onto `PalantirDb`.
- **Three Specialized Grains ([`Grains.cs`](../src/Services/Oms/Palantir.OmsService/Grains/Grains.cs), [`OrderGrainContracts.cs`](../src/Services/Oms/Palantir.OmsService/Grains/OrderGrainContracts.cs))**:
  1. **`OrderGrain` (`IGrainWithGuidKey`, keyed by `OrderId`)**: Injects `[PersistentState("orders", "orders")] IPersistentState<OrderGrainState>`, `IOrderRepository` (Marten), `IMessageBus` (Wolverine), and `IExecutionRouter`. Its `SubmitOrderAsync` starts with an idempotency guard (`if (IsTerminal(_state.State.Status) || _state.State.OrderId != Guid.Empty) return ToSnapshot();`) so retried requests never duplicate fills or dispatches. It drives `Order.Create` -> `ApproveRisk`, registers with `IClientSessionGrain` and (for `TimeInForce.GoodTilTime`) `IOrderExpiryGrain`, dispatches to the execution venue, updates fill weighted averages (`ApplyExecutionReportAsync`), and emits `InitiateOrderSettlementCommand` / `OrderSettlementFailedEvent` / `AuditTrailEvent`.
  2. **`OrderExpiryGrain` (`IGrainWithGuidKey`, `IRemindable`, keyed by `OrderId`)**: Captures `_orderId = this.GetPrimaryKey()` in `OnActivateAsync`, schedules `"OrderExpiryReminder"` via `RegisterOrUpdateReminder(ExpiryReminderName, dueTime: duration, period: TimeSpan.FromMinutes(1))`, and cancels it early when the order fills or cancels (`CancelOrderExpiryAsync`). If the deadline fires (`ReceiveReminder`), it calls `GrainFactory.GetGrain<IOrderGrain>(_orderId).ExpireOrderAsync()` and unregisters the reminder.
  3. **`ClientSessionGrain` (`IGrainWithStringKey`, keyed by `clientId.ToString("N")`)**: Maintains an active order index (`HashSet<Guid> _activeOrders`) per client, queried in `O(1)` by [`GetClientActiveOrdersHandler`](../src/Services/Oms/Palantir.OmsService/Features/Orders/GetClientActive/GetClientActiveOrdersFeature.cs).
- **Current Implementation Boundaries**:
  - `ClientSessionGrain` ([`Grains.cs`](../src/Services/Oms/Palantir.OmsService/Grains/Grains.cs#L343-L361)) stores `_activeOrders` purely in memory without `[PersistentState]`—meaning active-order IDs in that grain reset if the grain passivates or `OmsService` restarts (whereas `OrderBlotterProjection` in Marten remains durable on disk).
  - `OrderGrain` commits Marten domain events (`AppendEventsAsync`) and Orleans ADO.NET state (`WriteStateAsync`) in two separate database operations rather than one shared transaction, and `Development` runs `UseLocalhostClustering()` (single silo) while multi-instance scaling uses `UseAdoNetClustering`.

### Step-by-Step Code Walkthrough
1. **Configure the Orleans Silo & ADO.NET Providers** in [`OmsService/Program.cs`](../src/Services/Oms/Palantir.OmsService/Program.cs#L37-L71):

```csharp
// src/Services/Oms/Palantir.OmsService/Program.cs
builder.Host.UseOrleans(siloBuilder =>
{
    siloBuilder.AddActivityPropagation();

    siloBuilder.Configure<ClusterOptions>(options =>
    {
        options.ClusterId = "palantir-oms";
        options.ServiceId = "palantir-oms";
    });

    if (builder.Environment.IsDevelopment())
        siloBuilder.UseLocalhostClustering();
    else
        siloBuilder.UseAdoNetClustering(options => { options.Invariant = "Npgsql"; options.ConnectionString = connectionString; });

    siloBuilder.AddAdoNetGrainStorage("orders", options => { options.Invariant = "Npgsql"; options.ConnectionString = connectionString; });
    siloBuilder.UseAdoNetReminderService(options => { options.Invariant = "Npgsql"; options.ConnectionString = connectionString; });
});
```

2. **Invoke Grains from Vertical Slices** in [`CreateOrderFeature.cs`](../src/Services/Oms/Palantir.OmsService/Features/Orders/Create/CreateOrderFeature.cs#L92-L93): `var grain = grainFactory.GetGrain<IOrderGrain>(orderId); var snapshot = await grain.SubmitOrderAsync(request);`.
3. **Trace Durable GTT Expiration** in [`OrderExpiryGrain`](../src/Services/Oms/Palantir.OmsService/Grains/Grains.cs#L295-L341): inspect how `TrackOrderExpiryAsync` registers the PostgreSQL-backed reminder and `ReceiveReminder` triggers `IOrderGrain.ExpireOrderAsync()`.

### Operational Checklist: Working with Orleans in `OmsService`
1. Every grain contract DTO passed across `IGrainFactory` boundaries (such as `SubmitOrderRequest` and `OrderStateSnapshot` in [`OrderGrainContracts.cs`](../src/Services/Oms/Palantir.OmsService/Grains/OrderGrainContracts.cs)) must be annotated with `[GenerateSerializer]` so Orleans generates fast binary serializers at build time.
2. When submitting a `TimeInForce.GoodTilTime` (`4`) order with an `ExpiryDuration` (e.g., `"00:00:30"`), verify via pgAdmin that rows appear in `OrleansStorage` and `OrleansRemindersTable`, and confirm the order transitions to `OrderStatus.Expired` even if `OmsService` is restarted before the deadline.
3. Inspect Aspire Dashboard **Traces** after `CreateOrderEndpoint` to verify `AddActivityPropagation()` links HTTP request spans cleanly to Orleans grain turns, gRPC calls, and Marten appends.

---

## Appendix: Known Caveats & Roadmap

When extending or hardening Palantir for production, keep these verified codebase caveats in mind:

| Area | Current Behavior / Caveat | Recommended Hardening |
| --- | --- | --- |
| **Token Exchange & Audience** | `TokenExchangeDelegatingHandler` ([`Security.cs`](../src/BuildingBlocks/Palantir.Platform/Security/Security.cs#L131-L135)) silently forwards the incoming token if exchange fails; `ValidateAudience` is `false`; `KeycloakTokenExchangeService` omits `client_id`/`client_secret`. | Fail closed on exchange errors, enable `ValidateAudience = true`, and provision client-credentials/token-exchange permissions in `palantir-realm.json`. |
| **PBAC Context & Conditions** | `PermissionContext.FromHttpContext` ([`PermissionContext.cs`](../src/BuildingBlocks/Palantir.Platform/Security/Permissions/PermissionContext.cs#L26-L34)) reads raw `X-VPN-Connected` / `X-Market-State` / `X-Tenant-Id` headers; `PermissionEvaluator.ParseGrants` sets `Conditions = null`. | Strip/overwrite trusted context headers at `Palantir.Gateway` and persist/parse grant `Conditions` inside `PermissionToken`. |
| **Gateway Edge Controls** | `Palantir.Gateway` ([`Program.cs`](../src/Gateway/Palantir.Gateway/Program.cs)) does not enable `AddPalantirRateLimiting()` or multi-endpoint load balancing (`NullChangeToken`). | Wire edge rate limiting and `IOptionsMonitor` / dynamic service discovery refresh. |
| **Idempotency Filter** | `IdempotencyEndpointFilter` ([`EndpointExtensions.cs`](../src/BuildingBlocks/Palantir.Platform/Endpoints/EndpointExtensions.cs#L134-L145)) echoes `X-Request-Id` without deduplicating cached responses. | Back `IdempotencyEndpointFilter` with `IKeyValueStore` response caching keyed by `(Route, RequestId)`. |
| **Specification EF Includes** | `SpecificationEvaluator.GetQuery` ([`Specifications.cs`](../src/BuildingBlocks/Palantir.SharedKernel/Specifications.cs#L53)) has a no-op `Includes.Aggregate` stub. | Implement EF Core `.Include(...)` evaluation in a `Palantir.Platform.Persistence` query evaluator. |
| **Unused BuildingBlocks** | `QueryBinderGenerator` (`[QueryBindable]`), `QuartzExtensions.AddPalantirScheduling`, `PublishDomainEventsInterceptor`, and `AuditableEntityInterceptor` have zero service call sites. | Adopt or remove unused abstractions as domain features expand. |
| **Risk & Settlement Math** | `CheckPreTradeRiskHandler` uses hardcoded `DefaultAvailableMargin = 100_000m`; `PortfolioSettlementHandler.Handle(ConfirmSettlementEvent)` only logs; `OrderGrain` saves Marten & Orleans state separately; `ClientSessionGrain._activeOrders` is in-memory only. | Query live account equity from `PortfolioService`, settle ledger balances on confirmation, reconcile grain/stream persistence, and back `ClientSessionGrain` with `[PersistentState]` or query Marten blotter. |
| **AI Governance & Streaming** | `AgentGovernanceManager._dailyExecutionCount` is in-memory only (never resets daily); `AgUiStreamEndpoint` buffers `GenerateProposalAsync` before emitting tokens and passes stub market/margin numbers. | Move execution budgets to `IKeyValueStore` with daily keys, stream `IChatClient.GetStreamingResponseAsync` deltas, and query live services. |
| **Frontend State, WCAG & CI** | `shell/src/App.tsx` uses `outline: 'none'` on tab buttons and mocks Keycloak/MFE data; `frontend-ci.yml` installs Playwright without running `npm run test:e2e`; `trading.steps.ts` defaults `GATEWAY_URL` to `:5000` with stubbed steps. | Replace `outline: 'none'` with `:focus-visible` styles, connect PKCE + live Gateway/SignalR/AG-UI streams, and execute `npm run test:e2e` in CI. |
| **Integration & BDD Coverage** | `AspireAppFixture.ResetDatabaseAsync` (`Respawn`) is unused by current test classes; `IntegrationTests` & `Palantir.BddTests` only assert `/health` (`200`) and unauthenticated `/api/v1/orders` (`401`). | Acquire a Keycloak JWT in fixtures, invoke `ResetDatabaseAsync` between scenarios, and assert end-to-end order -> match -> saga -> audit flows. |
