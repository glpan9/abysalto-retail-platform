# Online Retail Platform: System Design and Delivery Strategy

Author: Nikola Filip Fijan
Status: working draft

## How to read this document

This is a high-level design and implementation strategy for a global, high-traffic,
multi-channel online retail platform (web, mobile, marketplace, B2B) built by two
cross-functional teams. Read it top to bottom: the team topology comes early because the
split between the two teams drives the architecture, then the technical design, then
delivery and operations.

Mapping to the topics the brief asks for:

| Brief requirement | Where it is covered |
| --- | --- |
| Architectural view, how components communicate, technology choices | Sections 4, 6, 7 |
| Scaling strategy | Section 8 |
| Security and authentication | Section 9 |
| Key components and their responsibilities | Section 6 |
| Integration with external services (e.g. Tax Authority) | Section 10 |
| Monitoring and alerting (healthcheck) | Section 11 |
| Code delivery: CI/CD and branching strategy | Section 12 |

A minimal cart Web API accompanies this document as a runnable proof of the standards
described in sections 7, 9, and 11. See the repository README.

> This is the skeleton. Each numbered section below states what it will contain; the prose
> is written in the next pass. Section 4 already carries the architecture diagrams.

---

## 0. Executive brief

_One page, readable by a non-technical stakeholder. Will cover: the problem in one
paragraph, the two-team operating stance, the top three architectural decisions, the top
two risks, and the cost and risk posture. Written last so it reflects the finished
document._

## 1. Assumptions and non-functional requirements

_The brief says "millions of users daily" without specifics, so this section states the
numbers I am assuming and reasons from them. A non-functional requirements table:
availability target, latency budget per surface, consistency stance per context, and the
data-protection and retention obligations that constrain the design._

## 2. Team topology

_Two cross-functional teams own the platform. Team A owns the shopping experience: catalog,
search, cart, and checkout. Team B owns the order lifecycle and commerce backbone: order,
payment, inventory, and fiscalization. They meet at a single asynchronous seam, the
cart-to-order checkout handoff. This boundary is what the rest of the design follows from._

## 3. Team operating assumptions

_Kept deliberately light; the two teams are assumed already staffed and stable, so this is
not a hiring or reorganization plan. A short list of operating assumptions and the levers I
would keep an eye on as engineering manager: capacity reviewed against the roadmap (hiring
triggered only if the backlog outpaces the teams), clear ownership at the cart-to-order
seam (which team owns the event contract), and growth paths and shared engineering
standards treated as ongoing practice rather than something stood up for this project._

## 4. Architecture overview

The platform is fronted by a shared edge (CDN, WAF, API gateway) and channel-specific
backends-for-frontends. Behind them sit a small number of coarse, independently
deployable services, each owned by one of the two teams and each holding one or more
bounded contexts. Services talk to each other synchronously over REST where a caller needs
an answer now, and asynchronously over RabbitMQ where they do not. The seam between the
two teams is the checkout handoff: the Cart and Checkout service publishes a
`CartCheckedOut` event that the Order service consumes.

The prose for this section (the coarse-first stance and the named triggers that would make
us split a service, a three-line capacity sketch, and the channel-specific concerns for
each of the four channels) is written in the next pass. The two diagrams below follow the
C4 model: Level 1 (system context) and Level 2 (containers). In the container diagram, team
ownership is colored: blue for Team A, orange for Team B, and grey for shared platform and
infrastructure.

### 4.1 C4 Level 1: system context

```mermaid
flowchart TB
    shopper["Shopper<br/>(web, mobile)"]
    partner["Marketplace partner<br/>(e.g. Amazon, eBay)"]
    b2b["B2B client<br/>(procurement systems)"]
    psp["Payment Service Provider<br/>(external)"]
    tax["Tax Authority / Porezna uprava<br/>(fiscalization CIS)"]

    platform["Online Retail Platform<br/>multi-channel commerce"]

    shopper -->|browses, buys| platform
    partner -->|listings, orders| platform
    b2b -->|bulk orders, e-invoicing| platform
    platform -->|authorize, capture| psp
    platform -->|fiscalize invoices| tax

    classDef ext fill:#ededed,stroke:#888,color:#000;
    classDef core fill:#d7ecd9,stroke:#2f855a,color:#000;
    class shopper,partner,b2b,psp,tax ext;
    class platform core;
```

_Green marks the system in scope; grey marks an external actor or system._

### 4.2 C4 Level 2: containers (colored by team ownership)

```mermaid
flowchart TB
    subgraph edge["Edge and platform (shared)"]
        cdn["CDN + WAF"]
        gw["API Gateway"]
    end

    subgraph teamA["Team A: Shopping Experience"]
        webbff["Web / Mobile BFF"]
        store["Storefront service<br/>catalog, search, product"]
        cart["Cart and Checkout service<br/>cart, checkout entry"]
    end

    subgraph teamB["Team B: Order Lifecycle and Commerce Platform"]
        partnerbff["Marketplace / B2B gateway"]
        order["Order service<br/>order lifecycle, checkout saga"]
        pay["Payments integration<br/>(PSP anti-corruption layer)"]
        fisc["Fiscalization ACL<br/>ZKI/JIR, e-invoicing"]
        inv["Inventory service<br/>stock, reservations"]
    end

    subgraph infra["Shared infrastructure"]
        bus["RabbitMQ<br/>integration events"]
    end

    psp["PSP (external)"]
    tax["Tax Authority (external)"]

    cdn --> gw
    gw --> webbff
    gw --> partnerbff
    webbff --> store
    webbff --> cart
    partnerbff --> order
    cart -. "CartCheckedOut (async)" .-> bus
    bus -. consume .-> order
    order --> pay
    order --> fisc
    order --> inv
    pay --> psp
    fisc --> tax

    classDef a fill:#cfe3ff,stroke:#2b6cb0,color:#000;
    classDef b fill:#ffe1c4,stroke:#c05621,color:#000;
    classDef shared fill:#e2e2e2,stroke:#666,color:#000;
    classDef ext fill:#f5f5f5,stroke:#999,color:#000,stroke-dasharray:4 3;
    class webbff,store,cart a;
    class partnerbff,order,pay,fisc,inv b;
    class cdn,gw,bus shared;
    class psp,tax ext;
```

_Blue marks Team A, orange marks Team B, grey marks shared platform or infrastructure, and
dashed grey marks an external system. Datastores are deliberately left off the Level 2
diagram to keep the team seam readable; the per-context store and consistency level are
tabulated in Section 6._

## 5. Real-time processing

_The named real-time surfaces and the latency stance for each: the B2C fiscalization
round-trip, live inventory and availability, near-real-time price and promotion
propagation, and order-status updates._

## 6. Key components and their responsibilities

_A table with one row per bounded context: owning team, responsibility, primary datastore
(this is where the polyglot persistence shows, for example cart on Redis with the order as
system of record), and consistency level._

## 7. Communication and delivery semantics

_Synchronous REST where a caller needs an immediate answer; asynchronous integration
events over RabbitMQ with a transactional outbox and idempotent consumers, framed as
at-least-once delivery with safe reprocessing rather than exactly-once. Why RabbitMQ fits
this workload, Streams for replay, and the named triggers that would move a flow to
Kafka._

## 8. Scaling strategy

_Stateless services and autoscaling; CDN and Redis caching with event-driven
invalidation, with the rule that the checkout price is never served from cache; read
replicas and partitioning; asynchronous offload and backpressure; rate limiting at the
gateway. Flash-sale handling is named as a validate-next item rather than walked through._

## 9. Security and authentication

_OAuth2/OIDC with JWT, mTLS between services, and secret management. PCI posture: payment
delegated to the PSP, card data tokenized, SAQ A scope with the 2026 script-safety
attestation caveat. GDPR posture: lawful-basis tagging, EU/EEA processing or a valid
transfer mechanism, crypto-shredding versus append-only logs, and erasure yielding to
fiscalization retention. One slice is framed as a compliance and legal collaboration._

## 10. External integration: fiscalization and tax

_Two capabilities behind one anti-corruption layer. First, B2C real-time fiscalization:
the ZKI is computed locally, the JIR comes back from the Tax Authority, and an offline
fallback applies within the legal window so fiscalization never blocks the sale. Second,
B2B and B2G e-invoicing. The integration patterns: ACL, outbox, retry and a circuit
breaker to an offline mode, and the certificate held in a secret manager. Regulatory
specifics are stated as "to validate against the final HR-FISK spec."_

## 11. Monitoring, standards and operations

_Definition of done and CI quality gates; contract tests at the team seam; health and
readiness endpoints (the cart service ships `/health` and `/alive` already); the RED and
USE signals; distributed tracing; SLOs and per-team on-call._

## 12. Code delivery: CI/CD and branching

_Pipeline stages and environment promotion; trunk-based development with short-lived
branches and pull-request review; shared pipeline templates; independent deploys per
service; contract tests at the seam; expand-and-contract database migrations._

## 13. Checkout saga

_The orchestrated checkout flow and its state transitions, the compensating actions taken
in reverse on failure, and two-phase payment. Why this one flow is orchestrated while most
inter-service communication is choreographed._

## 14. Risks and what I would validate next

_The open risks, the validate-next parking lot (Kafka, dead-letter queues, event and API
versioning, multi-region, productionizing flash sales), and a two-track 30/60/90-day plan
covering both delivery milestones and team health and standards adoption._

## 15. Decision log

_Architecture decision records captured as each decision was made, including one or two
organizational decisions (coarse-first ownership versus an early split; a shared platform
owned jointly versus a dedicated platform team)._
