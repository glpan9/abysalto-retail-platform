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
| Architectural view, how components communicate, technology choices | Sections 3, 5, 6 |
| Scaling strategy | Section 7 |
| Security and authentication | Section 8 |
| Key components and their responsibilities | Section 5 |
| Integration with external services (e.g. Tax Authority) | Section 9 |
| Monitoring and alerting (healthcheck) | Section 10 |
| Code delivery: CI/CD and branching strategy | Section 11 |

A minimal cart Web API accompanies this document as a runnable proof of the standards
described in sections 6, 8, and 10. See the repository README.

---

## 0. Executive brief

The client needs a global, high-traffic online retail platform that sells through four
channels (web, mobile, marketplace, B2B), handles secure transactions and data protection,
and processes data in real time, built by two cross-functional teams.

**The operating stance.** The design starts from the two teams, not the technology. Team A
owns the shopping experience (browse to buy); Team B owns the order lifecycle (an order
existing through to paid, fiscalized, and fulfilled). They meet at one asynchronous seam, the
checkout handoff. The architecture, the service boundaries, and the deploy boundaries all
follow from that split.

**Top three decisions.**

1. Coarse-first services aligned to the two teams, split only on explicit triggers, so two
   teams move fast with low coordination cost.
2. RabbitMQ for messaging with a transactional outbox and idempotent consumers, an honest
   at-least-once delivery guarantee, with Kafka held in reserve for named triggers.
3. An orchestrated checkout saga for the one money-critical, compensation-heavy flow, while
   the rest of the system stays loosely coupled through events.

**Top two risks.** The checkout saga is the highest-value failure surface and gets the most
testing and observability; and Croatian fiscalization's 2026 regulatory detail is built at
the integration-pattern level and validated against the final specification before launch.

**Cost and risk posture.** The design leans on managed infrastructure (edge, broker) and a
single broker until a trigger justifies more, keeps PCI scope minimal by delegating payment,
and defers complexity (Kafka, multi-region, full flash-sale handling) behind named triggers
rather than building it speculatively. It favors what two teams can own and defend over
breadth.

## 1. Assumptions and non-functional requirements

The brief says "millions of users daily" but gives no exact figures, so this section states
the numbers the design assumes and reasons from. They are assumptions to validate with the
client, not given facts.

Assumed scale:

- Around 5 million daily active users, globally distributed.
- Read-heavy traffic: roughly 100 browse or search actions for every purchase, so the read
  path carries the bulk of the load and the write path carries the money.
- On the order of hundreds of thousands of orders per day, peaking an order of magnitude
  higher during sales events.
- A catalog in the millions of SKUs.

Non-functional requirements:

| Requirement | Target | Driven by / notes |
| --- | --- | --- |
| Availability | 99.95% on the buying path (browse, cart, checkout), 99.9% elsewhere | about 22 minutes of monthly downtime budget on the critical path; drives redundancy and multi-zone deployment |
| Latency (p95) | browse and search under 200 ms, add-to-cart under 200 ms, checkout submit under 1.5 s | checkout is slower on purpose: it does real work (payment, fiscalization). Measured at p95/p99, not average |
| Consistency | strong for order, payment, and stock; read-your-writes for the cart; eventual for catalog and search | set per bounded context, see Section 5 |
| Durability | no acknowledged order or payment is ever lost | transactional outbox plus idempotent consumers, see Section 6 |
| Scalability | absorb roughly 10x normal peak on the read path; protect the write path under spikes | caching and replicas for reads; backpressure and rate limiting for writes, see Section 7 |
| Security and compliance | PCI SAQ A scope, GDPR, Croatian fiscalization | Sections 8 and 9 |
| Data protection and retention | personal data classified by lawful basis; accounting records retained per Croatian law (up to 11 years) and stored within the EU | Sections 8 and 9 |

## 2. Team topology

Two cross-functional teams own the platform end to end.

Team A, Shopping Experience, owns everything from a shopper arriving to a shopper pressing
buy: the web and mobile backends-for-frontends, the storefront (catalog, search, product),
and the cart and checkout. Its work is customer-facing, experiment-heavy, and
read-dominated.

Team B, Order Lifecycle and Commerce Platform, owns everything from an order existing to it
being paid, fiscalized, and fulfilled: the order service and its checkout saga, payments,
fiscalization, inventory, and the marketplace and B2B integrations. Its work is
transactional, compliance-bound, and integration-heavy.

The two teams meet at a single asynchronous seam. When a shopper checks out, Team A's cart
publishes a CartCheckedOut event and Team B's order service consumes it; that one event
schema is the whole contract between them. Because the seam is asynchronous, either team can
deploy, slow down, or briefly fail without breaking the other, and each releases on its own
cadence.

The edge (CDN, WAF, gateway) and the message broker are shared platform that both teams
depend on and neither owns as product work. They run as managed infrastructure that each
team configures for its own services, rather than being handed to one team to operate on
behalf of the other.

## 3. Architecture overview

The platform is fronted by a shared edge (CDN, WAF, API gateway) and channel-specific
backends-for-frontends. Behind them sit a small number of coarse, independently
deployable services, each owned by one of the two teams and each holding one or more
bounded contexts. Services talk to each other over REST synchronously and over RabbitMQ
asynchronously. The seam between the two teams is the checkout handoff: the Cart and Checkout
service publishes a `CartCheckedOut` event that the Order service consumes.

The diagrams below are C4 Level 1 (system context) and Level 2 (containers); the coarse-first
rationale, technology choices, channels, and a capacity sketch follow them.

### 3.1 C4 Level 1: system context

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

### 3.2 C4 Level 2: containers (colored by team ownership)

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
tabulated in Section 5._

### 3.3 Coarse-first, with explicit split triggers

At launch the platform runs as the small set of coarse, independently deployable services
shown above, each holding several bounded contexts, rather than a fine-grained service per
context. Two teams can own and operate a handful of services with far less coordination cost
than dozens, and it avoids committing to boundaries before they are proven. A service is
split out only when a concrete trigger appears: a context inside it needs a different scaling
profile (search outgrowing the rest of the storefront, for example), a context moves to a
different team's ownership, or a context's deploy cadence or failure domain needs to be
isolated. Until a trigger fires, contexts stay co-deployed behind clean internal boundaries.

### 3.4 Main technology choices

- Services: ASP.NET Core 8 (C#, .NET 8 LTS), a mature, well-supported stack with first-class
  async and web tooling, and a match for the team's strengths.
- Messaging: RabbitMQ, with MassTransit abstracting the transport, and RabbitMQ Streams for
  the replay cases (Section 6).
- Data: PostgreSQL as the default system-of-record store, Redis for caching and the
  ephemeral cart (Section 5).
- Edge: a managed CDN, WAF, and API gateway, so the shared platform is configuration rather
  than an operational burden on either team.
- Observability: OpenTelemetry for traces and metrics, with health and readiness endpoints
  on every service (Section 10).

### 3.5 Channels

The platform sells through four channels, and channel-specific concerns are kept at the edge
and BFF or gateway layer so the core order flow stays uniform:

- Web shop and mobile apps: interactive and latency-sensitive, token-based auth, each served
  by its BFF.
- Marketplace integrations: multi-tenant partner connections, listing synchronization,
  partner order intake, and reconciliation.
- B2B integrations: account-based pricing, bulk and scheduled order intake, mTLS-secured
  connections, and e-invoicing (eRačun).

Whatever the channel, once an order exists it converges on the same order lifecycle in
Team B.

### 3.6 Capacity sketch

At the assumed 5 million daily active users with a roughly 100-to-1 browse-to-buy ratio, the
read path (catalog, search, product) dominates and is absorbed by CDN and Redis caching,
horizontally scaled stateless services, and read replicas. The write path (cart, checkout,
orders) is a small fraction of traffic but carries the correctness and money risk, so it is
sized for peak order rate with headroom and protected by backpressure and rate limiting
rather than raw over-provisioning.

## 4. Real-time processing

The brief calls out real-time processing as a hard requirement. The platform has four
surfaces where freshness matters, and each gets a stance proportional to its cost.

- **Fiscalization round-trip (B2C).** When a sale completes, the invoice must be fiscalized:
  the ZKI is computed locally and the JIR is requested from the Tax Authority. This is the
  tightest real-time path, but it is handled so it never blocks the sale. The order
  completes, fiscalization runs against the Tax Authority within the legal window, and if
  the authority is unreachable the invoice falls back to offline mode and is reported once
  the link returns (Section 9).
- **Inventory and availability.** Stock levels propagate in near-real-time so shoppers see
  roughly accurate availability, but the authoritative check is a reservation taken during
  checkout, not the browse-time number. Browse-time availability may be a few seconds stale;
  the reservation at checkout is strongly consistent.
- **Price and promotion propagation.** Price and promotion changes propagate within seconds
  through cache-invalidation events, so the storefront reflects them quickly. The displayed
  price may lag briefly; the price charged at checkout is always recomputed fresh and never
  served from cache.
- **Order status.** Status changes (confirmed, paid, shipped) are emitted as events and
  pushed to the client in near-real-time, so the shopper sees progress without polling.

The pattern across all four is the same: the read-side view is allowed to be eventually
consistent and fast, while the one moment that touches money or the legal record is strongly
consistent and computed at the point of action.

## 5. Key components and their responsibilities

Each bounded context has one owning team, one primary store chosen for its access pattern,
and an explicit consistency level. The polyglot persistence is deliberate: the read-heavy,
cacheable contexts use stores tuned for that, while the money and stock contexts use a
strongly consistent relational store.

| Context | Team | Responsibility | Primary store | Consistency |
| --- | --- | --- | --- | --- |
| Storefront (catalog, search, product) | A | product data, search, browse | PostgreSQL as source, Redis and a search index for reads | eventual |
| Cart | A | the shopper's cart and checkout entry | Redis (ephemeral), with the placed order as system of record | read-your-writes |
| Order | B | order lifecycle and the checkout saga; system of record for orders | PostgreSQL | strong |
| Payments | B | PSP integration, authorize and capture | PostgreSQL | strong |
| Inventory | B | stock levels and reservations | PostgreSQL | strong |
| Fiscalization | B | ZKI and JIR, e-invoicing, the fiscal record | PostgreSQL (retained per Section 9) | strong |
| Marketplace and B2B integration | B | partner and B2B intake, listing sync, e-invoicing | PostgreSQL | eventual toward partners |

The cart lives in Redis rather than a relational store because it is high-write,
short-lived, and naturally expiring; durability belongs to the order once checkout completes,
not to the cart itself. The accompanying cart code uses PostgreSQL instead, a deliberate
divergence explained in the README, to keep the runnable sample dependency-light while still
demonstrating the same correctness guarantees.

## 6. Communication and delivery semantics

Services communicate over synchronous REST and asynchronous events. Synchronous REST handles
calls that need an immediate answer, such as a BFF fetching product details; it couples
caller and callee for the duration of the call, which is fine on read paths. The asynchronous
path, over RabbitMQ, carries everything else and is where the delivery semantics matter, above
all at the team seam:

- A **transactional outbox**: a service writes its state change and the outgoing event in the
  same database transaction, and a relay publishes the event from the outbox to RabbitMQ, so
  there is never a state change without its event nor an event without its state change.
- Delivery is therefore **at-least-once**, and consumers are **idempotent**, deduplicating on
  message id. That gives effectively-once processing, not a false exactly-once claim.

**Why RabbitMQ.** The platform's async traffic is mostly task handoff and event
notification, where RabbitMQ's routing and per-message delivery fit naturally, and it is
already in the organization's stack. MassTransit abstracts the transport, so application code
is not tied to the broker. For the cases that need replay, such as rebuilding a read model or
reprocessing a stream of events, RabbitMQ Streams provides a retained, replayable log without
adding a second system. Kafka would be introduced only when a concrete trigger appears: a
genuine high-volume firehose (clickstream, telemetry), large-scale event sourcing with many
independent readers, or native stream processing. Until then, a single broker keeps the
operational footprint small.

## 7. Scaling strategy

The platform scales by keeping the common path cheap and protecting the expensive path under
load.

- **Stateless services and autoscaling.** No client state in local memory, so any instance
  serves any request and the tier autoscales up or down with demand.
- **Caching with event-driven invalidation.** The CDN serves static content from near the
  user; Redis caches hot read data (catalog, product, availability), invalidated by events on
  change rather than by fixed expiry. The firm exception: the checkout price is never cached,
  it is recomputed at the point of sale.
- **Read replicas and partitioning.** Read-heavy traffic is served from database read
  replicas, freeing the primary for writes; where a dataset grows too large or too hot, it is
  partitioned by a natural key. Reads that must see the latest write go to the primary.
- **Asynchronous offload and backpressure.** Work that need not happen inside the request
  (fiscalization, notifications, downstream propagation) is offloaded to the broker, and a
  slow downstream applies backpressure (bounded queues, `429`s, gateway rate limiting).

Flash sales, where the buy rate jumps by an order of magnitude, are absorbed on the read
path by caching and on the write path by queueing and backpressure. Productionizing that
fully (queue-based admission, inventory hot-key handling) is named as a validate-next item
rather than designed in detail here.

## 8. Security and authentication

Security is layered from the edge inward, and the compliance posture is shaped by
deliberately minimizing what the platform has to hold.

**Authentication and authorization.** Users authenticate through an OAuth2/OIDC identity
provider and carry locally-verifiable JWTs. Service-to-service calls use mutual TLS.
Credentials, API keys, and certificates, including the fiscalization certificate, live in a
secret manager with access control and rotation, never in code or config.

**Payment (PCI).** Card handling is delegated to the PSP with tokenization, keeping the
platform in the lightest PCI scope (SAQ A). The 2026 caveat is noted: even hosted or iframe
payment setups now require client-side script-integrity attestation (PCI DSS v4.x,
requirements 6.4.3 and 11.6.1), so the payment page's scripts must be monitored for
tampering.

**Data protection (GDPR and retention).** Personal data is classified by its lawful basis,
which lets retention and erasure be handled automatically. Two real obligations pull against
each other and are reconciled deliberately:

- Croatian accounting law requires invoices and the records that underpin them to be retained
  (up to 11 years), and those accounting records must be stored within the EU.
- GDPR's right to erasure yields to that legal retention (Article 17(3)(b)): on an erasure
  request, data held only on consent or legitimate interest is removed, while legally
  required fiscal records are kept, their processing restricted to that purpose, and the
  person informed.

Because some stores are append-only (audit logs, event history), erasure of the deletable
data is implemented by crypto-shredding: each subject's data is encrypted with its own key,
and destroying the key renders the data permanently unreadable everywhere, including backups. Getting the erasure-versus-retention boundary right is a point
of collaboration with legal and compliance, not an engineering decision made alone.

## 9. External integration: fiscalization and tax

The platform integrates with the Croatian Tax Authority for two distinct obligations, both
placed behind a single anti-corruption layer so the authority's protocols never leak into
the core domain.

**B2C real-time fiscalization.** Every B2C sale must be fiscalized: the protective code (ZKI)
is computed locally from the invoice and the platform's certificate, and the unique
identifier (JIR) is requested from the Tax Authority's system. The integration is built so
this never blocks the sale. The order completes, the fiscalization request goes through the
ACL via the outbox with retry and a circuit breaker, and if the authority is unreachable the
invoice is issued in offline mode (ZKI only) and the JIR is reported once connectivity
returns, within the legal offline window. The fiscalization certificate lives in the secret
manager.

**B2B and B2G e-invoicing.** Structured electronic invoices (eRačun) are issued to business
and public-sector buyers per the Croatian e-invoicing rules. This is a separate track from
B2C fiscalization, with its own format and exchange, and it is also mediated by the ACL.

The integration patterns are the same for both: an anti-corruption layer translating between
the authority's model and ours, the transactional outbox so a fiscalization obligation is
never lost, retry with a circuit breaker that fails over to offline mode rather than
blocking, and certificates held in the secret manager. The exact regulatory parameters (the
offline window specifics, e-reporting SLAs, message formats) are stated as "to validate
against the final HR-FISK specification," because they are still settling for 2026 and should
not be hard-coded from memory.

## 10. Monitoring, standards and operations

Operability is a first-class requirement, enforced through shared standards rather than left
to each team's discretion.

**Engineering standards.** A shared definition of done and a set of CI quality gates (build,
tests, lint, security scan, contract tests) apply to both teams, so "done" means the same
thing across the seam. Contract tests at the team seam (Section 11) keep the two teams'
independent deploys from breaking each other.

**Health and monitoring.** Every service exposes liveness (`/alive`) and readiness
(`/health`) endpoints; the cart service ships both. Services emit the RED signals (rate,
errors, duration) for request work and the USE signals (utilization, saturation, errors) for
resources, and propagate a correlation id so a single checkout can be traced end to end
across services.

**Alerting and on-call.** Alerts fire on SLO burn, for example the buying-path availability
or latency budget from Section 1, rather than on raw metrics, to cut noise. Each team runs
on-call for the services it owns, so the people who can fix a problem are the ones paged.

## 11. Code delivery: CI/CD and branching

Delivery is set up so two teams can ship independently and often without stepping on each
other.

**Branching.** Trunk-based development with short-lived branches, pull-request review, and
feature flags for incomplete work, so merges stay small and the trunk stays releasable.

**Pipeline.** Each service has its own pipeline built from shared templates, so the gates are
consistent without each team reinventing them. A change flows through build, test (unit,
integration, contract), and security scan, then promotes through environments (dev, staging,
production) with the same artifact promoted at each step rather than rebuilt. Each service
deploys independently.

**Schema changes.** Migrations use expand-and-contract, so every step is backward-compatible
and rolling deploys across mixed running versions never break.

**The seam.** Contract tests run in CI on both sides of the cart-to-order event, so a
breaking change to the event schema fails the build instead of failing in production.

## 12. Checkout saga

Checkout spans several services, each with its own database (inventory, payment,
fiscalization, order), so it cannot be a single database transaction. It runs as a saga.

The checkout saga is **orchestrated** by the Order service, which holds the flow as an
explicit state machine. The happy path runs: order created (Started), stock reserved
(StockReserved), payment authorized (PaymentAuthorized), order confirmed (Confirmed), payment
captured (Captured), invoice fiscalized (Fiscalized). On failure the orchestrator compensates
in reverse: if authorization fails after stock is reserved, it releases the stock and marks
the order Failed; if fiscalization cannot complete, the order still finishes and sits in
FiscalizationPending for retry, because fiscalization must never block the sale. Payment is
**two-phase**: funds are authorized (held) early and captured only once the order is
confirmed and stock is secured, so a failure in between voids the hold rather than refunding
a completed charge.

This one flow is orchestrated while most inter-service communication is choreographed. The
reason is specific to checkout: it touches money, has real multi-step compensation, and
benefits from being explicit, observable, and recoverable from a single state machine. The
eShop reference is choreographed throughout; here only the checkout saga is orchestrated,
while the cross-team seam itself stays asynchronous and choreographed.

## 13. Risks and what I would validate next

**Open risks.**

- Fiscalization regulatory detail is still settling for 2026; the integration is built at the
  pattern level (Section 9) and the exact parameters are validated against the final HR-FISK
  specification before launch.
- The checkout saga is the platform's most complex flow and its highest-value failure
  surface, so it gets the most testing and the clearest observability.
- The two-team boundary assumes the cart-to-order seam stays the only coupling; if cross-team
  calls multiply, that is the signal to revisit the split.

**Validate-next parking lot** (named, not designed here): Kafka if a high-volume streaming
trigger appears (Section 6), dead-letter queues and alerting for the async paths, event and
API versioning as contracts evolve, multi-region for availability and data residency, and
full flash-sale productionization (queue-based admission, inventory hot keys).

**A two-track plan.**

- Delivery: first 30 days, the walking skeleton end to end (cart through order through
  fiscalization in a test environment) with CI gates in place; by 60 days, the buying path
  hardened to its SLOs with the saga and observability complete; by 90 days, the marketplace
  and B2B channels and the prioritized validate-next items.
- Team health and standards: first 30 days, a shared definition of done and CI gates adopted
  by both teams and contract tests live at the seam; by 60 days, on-call and SLO alerting
  running; by 90 days, the standards reviewed and adjusted with the teams rather than imposed.

