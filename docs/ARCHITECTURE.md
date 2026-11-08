# Architecture

> **Status:** planning. This document describes the intended design and is updated as each phase is built. Sections marked _(planned)_ are not implemented yet.

## 1. Purpose

AI Receptionist handles calls a small business cannot answer. When a call is missed, the caller receives a text message. An LLM agent then continues the conversation: it answers questions from the business's own documents and books, reschedules, or cancels appointments against the availability stored in the app's calendar. When it cannot help, it hands the conversation to a human.

The project is also a portfolio piece aimed at AI engineering. It is meant to demonstrate:

- A tool-calling agent loop with explicit stop conditions
- Retrieval-augmented generation (RAG) over per-tenant documents
- Guardrails, per-tenant tool permissions, and an audit log
- An evaluation suite that measures agent quality across models
- Production concerns: multi-tenancy, idempotent webhooks, observability, CI

### Goals

- Run fully locally using free and open-source tools.
- Keep telephony, model provider, and calendar behind interfaces so each can be swapped.
- Make quality measurable (evals), not anecdotal.

### Non-goals (for now)

- Real-time voice calls (speech-to-text and text-to-speech are a stretch goal)
- Billing, payments, or a public sign-up flow
- Syncing with external calendars (optional stretch goal)
- Handling protected health information or other regulated data

## 2. System context

```mermaid
flowchart LR
    Caller([Caller]) -- "missed call / SMS" --> Telephony
    subgraph Telephony["Telephony provider (interface)"]
        Sim[Simulator]
        Twilio[Twilio adapter - optional]
    end
    Telephony -- webhooks --> API
    subgraph Core["Receptionist system"]
        API[".NET API<br/>tenants, auth, booking, audit"]
        Agent["Python agent service<br/>(FastAPI)"]
        DB[("PostgreSQL<br/>+ pgvector")]
    end
    API <--> DB
    API <-- "chat + tool calls" --> Agent
    Agent -- "LLM + embeddings" --> Ollama[Ollama - local models]
    Owner([Business owner]) --> Dashboard[Dashboard]
    Dashboard --> API
```

## 3. Components

### 3.1 .NET API (`src/Receptionist.Api`)

Owns all business data and rules. The agent never touches the database directly.

- **Auth and tenancy:** registration, login, JWT issuing and validation, tenant resolved from token claims
- **Booking engine:** business hours, slot generation, buffer times, double-booking prevention, cancel and reschedule
- **Webhooks:** missed-call and inbound-SMS endpoints with signature validation and idempotency
- **Conversation store:** conversations, messages, hand-off flags
- **Audit log:** every agent tool call is recorded
- **Telephony abstraction:** `ITelephonyProvider` with `SimulatorProvider` and (optional) `TwilioProvider`

### 3.2 Agent service (`agent/`)

A stateless Python (FastAPI) service that turns a caller's message into a reply.

- Runs the agent loop (section 5)
- Calls the .NET API for every tool, using a short-lived token scoped to one tenant
- Calls Ollama for chat completions and embeddings
- Exposes `POST /chat` taking `{tenant_id, conversation_id, message}`

### 3.3 Database

PostgreSQL with the `pgvector` extension. EF Core manages the schema through migrations.

### 3.4 Dashboard and simulator

- **Simulator page:** fire fake missed calls, send fake replies, view outgoing texts. Used for development, tests, and demos.
- **Owner dashboard:** missed calls, conversations, bookings recovered, hand-offs awaiting attention, FAQ upload.

### 3.5 Local model runtime

Ollama serves models over a local HTTP API. Model names are configuration, not code, so the same eval suite can run against different models.

## 4. Key flows

### 4.1 Missed call to booking

```mermaid
sequenceDiagram
    participant C as Caller
    participant T as Telephony provider
    participant A as .NET API
    participant G as Agent service
    participant L as Ollama

    T->>A: POST /webhooks/missed-call
    A->>A: validate signature, dedupe event
    A->>T: send opening text
    T->>C: "Sorry we missed your call..."
    C->>T: "Can I come Thursday afternoon?"
    T->>A: POST /webhooks/sms-inbound
    A->>G: POST /chat
    loop agent loop (max N steps)
        G->>L: messages + tool definitions
        L-->>G: tool call: check_availability
        G->>A: GET /availability (tenant-scoped token)
        A-->>G: open slots
    end
    G-->>A: reply text
    A->>T: send reply
    T->>C: "I have 2:00 or 3:30 pm. Which works?"
```

### 4.2 Hand-off to a human

The agent hands off when the caller asks for a person, the caller appears upset, retrieval finds nothing relevant for a question that needs facts, or the step limit is reached. The conversation is flagged in the dashboard and the agent stops replying until the owner resolves it.

### 4.3 Opt-out

An inbound `STOP` message adds the number to a per-tenant opt-out list. No further messages are sent to that number from that tenant.

## 5. Agent design

### 5.1 The loop

1. Build the prompt: tenant system prompt, conversation history, tool definitions.
2. Call the model.
3. If the model requests a tool, validate the arguments, run it, append the result, go to step 2.
4. If the model returns text, send it to the caller and stop.
5. If the step count reaches the limit (default 6), hand off to a human.

The loop is written by hand first, before considering any framework, so every stop condition is explicit and testable.

### 5.2 Tools

| Tool | Purpose |
|---|---|
| `check_availability(date_range, duration)` | List open slots from the booking engine |
| `book_appointment(slot_start, caller_name, service)` | Create an appointment for the current caller |
| `reschedule_appointment(appointment_id, new_slot_start)` | Move the caller's own appointment |
| `cancel_appointment(appointment_id)` | Cancel the caller's own appointment |
| `search_business_info(query)` | Retrieve relevant chunks from the tenant's documents |
| `handoff_to_human(reason)` | Flag the conversation for the owner |

### 5.3 Guardrails

- **Scoped authority:** the agent's token is tenant-scoped and each tenant has an allow-list of tools. A caller can act only on appointments tied to their own phone number.
- **Grounded answers:** facts about the business (hours, prices, policies) must come from retrieved text. If retrieval returns nothing relevant, the agent says someone will follow up.
- **Prompt-injection resistance:** caller text is treated as untrusted data. Authorization is enforced by the API, not by the prompt.
- **Limits:** maximum messages per conversation and per number per hour; maximum loop steps.
- **Validation:** tool arguments are validated by the API; invalid calls return an error the model can recover from.

### 5.4 Retrieval (RAG)

1. Owner uploads FAQ or policy documents (plain text or Markdown first).
2. Documents are split into chunks and embedded with a local embedding model.
3. Chunks and vectors are stored in PostgreSQL with `tenant_id`.
4. `search_business_info` embeds the query and returns the top matches for that tenant only.

## 6. Data model (initial)

| Entity | Key fields |
|---|---|
| `Tenant` | id, name, time_zone, agent_settings, allowed_tools |
| `User` | id, tenant_id, email, password_hash, role |
| `BusinessHours` | tenant_id, weekday, open, close |
| `Appointment` | id, tenant_id, caller_number, start, duration, status |
| `MissedCall` | id, tenant_id, caller_number, occurred_at, provider_event_id (unique) |
| `Conversation` | id, tenant_id, caller_number, status (`active`, `handed_off`, `closed`) |
| `Message` | id, conversation_id, direction, body, created_at |
| `KnowledgeChunk` | id, tenant_id, source, text, embedding |
| `AuditLog` | id, tenant_id, conversation_id, tool, arguments, result, created_at |
| `OptOut` | tenant_id, phone_number |

Notes:

- Every tenant-owned table carries `tenant_id`, and every query filters on it.
- Double booking is prevented by a database constraint on overlapping appointments, in addition to application checks.
- Times are stored in UTC and displayed in the tenant's time zone.

## 7. Security and tenancy

- JWT authentication with short-lived access tokens. Secrets come from environment variables or user-secrets and never from git.
- A test suite proves that tenant A cannot read or modify tenant B's data.
- Webhook requests are verified (signature or shared secret) and processed idempotently using the provider event ID.
- The agent service has no database access. It can only do what its scoped token allows through the API.
- Opt-out requests are honored before any outbound message.
- Message content may contain personal data. Logs avoid storing full message bodies where not needed.

## 8. Observability

- Structured logging (Serilog in .NET, standard logging in Python)
- OpenTelemetry traces across API, agent, and model calls
- Per-conversation metrics: tokens, latency, number of tool calls, outcome
- Optional self-hosted trace UI (for example Langfuse)

## 9. Evaluation _(planned)_

Quality is measured with a scripted suite in `evals/`.

- **Cases:** 30 to 50 conversations covering booking, rescheduling, cancelling, FAQ answers, unanswerable questions, ambiguous requests, hand-off triggers, and prompt-injection attempts.
- **Each case defines:** caller messages, the expected outcome, and behaviors that must not occur.
- **Scoring:** rule-based checks first (was the right appointment created, was a hand-off raised). Model-based judging may be added later for fuzzy criteria.
- **Reporting:** results are saved as a table and compared across models on success rate, latency, and failure patterns.
- The suite runs in CI on a small subset and manually on the full set.

## 10. Technology choices

| Concern | Choice | Reason |
|---|---|---|
| Backend | .NET (LTS), ASP.NET Core, EF Core | Existing strength; strong typing for business rules |
| Agent service | Python, FastAPI | Standard ecosystem for LLM work |
| Database | PostgreSQL + pgvector | One store for relational data and vectors |
| Models | Ollama with open-weight models | Free, private, reproducible |
| Telephony | Simulator, optional Twilio | Free development; real demo possible |
| Containers | Docker Compose | One command to run everything |
| CI | GitHub Actions | Free for public repositories |
| Tests | xUnit, Testcontainers, pytest | Integration tests against a real database |

## 11. Decisions

Short records of choices and the reasons for them. Add new ones as the project evolves.

1. **Plain PostgreSQL in Docker, not a managed backend.** Building tenant-aware auth directly is part of what this project demonstrates. The database stays portable and can later be pointed at a hosted Postgres.
2. **Telephony behind an interface with a simulator.** Keeps development and CI free, deterministic, and offline.
3. **Own calendar tables first.** Availability is stored in the app. External calendar sync is optional and added behind an interface later.
4. **Agent loop written by hand first.** Makes stop conditions and error handling explicit before any framework is considered.
5. **Authorization in the API, not in the prompt.** The model is never trusted to enforce permissions.
6. **Agent as a separate service.** The Python agent can change models or frameworks without touching business logic.

## 12. Repository layout

```
.
├── src/
│   └── Receptionist.Api/        # .NET API
├── tests/
│   └── Receptionist.Tests/      # xUnit tests
├── agent/                       # Python agent service
├── evals/                       # eval cases and runner
├── docs/
│   └── ARCHITECTURE.md
├── docker-compose.yml
└── .github/workflows/ci.yml
```

## 13. Running locally _(planned)_

```bash
cp .env.example .env
docker compose up -d      # PostgreSQL (and later, the full stack)
ollama pull <chat-model>
ollama pull <embedding-model>
dotnet run --project src/Receptionist.Api
```

Model names are listed in `.env.example` once chosen.

## 14. Roadmap

| Phase | Scope | Status |
|---|---|---|
| 1 | Repo, solution structure, CI | Not started |
| 2 | Database and migrations | Not started |
| 3 | Tenants and auth | Not started |
| 4 | Telephony simulator and missed-call flow | Not started |
| 5 | Booking engine | Not started |
| 6 | Agent service and tool calling | Not started |
| 7 | Retrieval over business documents | Not started |
| 8 | Guardrails and audit log | Not started |
| 9 | Evaluation suite and model comparison | Not started |
| 10 | Packaging, demo, README | Not started |

Stretch goals: voice calls (speech-to-text and text-to-speech), external calendar sync, Twilio live demo.
