# Retail Platform: System Design and Cart Service

This repository holds the two deliverables for the assignment:

1. **System design document** (`docs/design.md`): the architecture for a global,
   high-traffic, multi-channel online retail platform (web, mobile, marketplace, B2B)
   built by two cross-functional teams. This is the primary deliverable.
2. **Cart service** (`src/CartService`): a small, runnable ASP.NET Core 8 Web API that
   implements the shopping cart and demonstrates the platform's correctness, scalability,
   real-time, and monitoring concerns on a focused slice.

## Repository layout

```
docs/design.md                     the system design document (start here)
src/CartService/
  Cart.Domain/                     the ShoppingCart aggregate and its invariants (no dependencies)
  Cart.Infrastructure/             EF Core + Postgres, migrations, the outbox
  Cart.Api/                        endpoints, validation, messaging, health
tests/CartService.Tests/           xUnit, acceptance tests against real Postgres
docker-compose.yml                 api + postgres + rabbitmq
.github/workflows/ci.yml           restore, build, test
```

## What the cart demonstrates

The brief asks the cart to implement some of the platform requirements of our choice.
We picked the ones where a cart is the natural place to show real depth:

| Platform requirement | How the cart shows it |
| --- | --- |
| Secure, correct transactions | Idempotency keys (no duplicate apply on retry) and optimistic concurrency (no lost update) |
| Scalability, high traffic | Stateless service, all state in the database, retries are safe by construction |
| Real-time processing | Checkout emits an integration event over RabbitMQ through a transactional outbox |
| Monitoring, healthcheck | Liveness (`/alive`) and readiness (`/health`) split |

## Running it

### Prerequisites
- Docker (the test suite and the compose stack both need a running Docker engine)
- .NET 8 SDK (only to run the tests or the service outside Docker)

### Start the stack
```
docker compose up --build
```
This builds the API image and starts Postgres and RabbitMQ. The API waits for both to be
healthy, applies its database migrations on startup, and listens on `http://localhost:8080`.

### Try it
```
# create a cart
curl -s -X POST localhost:8080/carts -H 'content-type: application/json' \
  -d '{"customerId":"cust-1"}'

# add an item (capture the cart id from the create response)
curl -s -X POST localhost:8080/carts/<cartId>/items -H 'content-type: application/json' \
  -H 'Idempotency-Key: 11111111-1111-1111-1111-111111111111' \
  -d '{"productId":"P1","quantity":2,"unitPrice":500}'

# check out (watch the API logs: the relay publishes CartCheckedOut and the consumer handles it once)
curl -s -X POST localhost:8080/carts/<cartId>/checkout

# health
curl -s localhost:8080/health    # readiness (db + broker)
curl -s localhost:8080/alive     # liveness
```

### Run the tests
```
dotnet test
```
The integration tests run against a real Postgres started by Testcontainers, so Docker must
be running. The messaging test uses MassTransit's in-memory harness and needs no broker.

## API

| Method | Path | Purpose | Codes |
| --- | --- | --- | --- |
| POST | `/carts` | create a cart | 201 |
| GET | `/carts/{id}` | read a cart | 200, 404 |
| POST | `/carts/{id}/items` | add a product (merges on an existing one) | 200, 400, 404, 409 |
| PUT | `/carts/{id}/items/{productId}` | set a line's quantity | 200, 400, 404, 409 |
| DELETE | `/carts/{id}/items/{productId}` | remove a line | 200, 404, 409 |
| DELETE | `/carts/{id}/items` | clear the cart | 200, 404, 409 |
| POST | `/carts/{id}/checkout` | check out and emit the event | 200, 400, 404, 409 |
| GET | `/health` | readiness (all checks) | 200, 503 |
| GET | `/alive` | liveness (live-tagged checks only) | 200 |

Add carries an optional `Idempotency-Key` header. Update carries the client's last-known
`version` in the body for optimistic concurrency.

## Correctness mechanisms

- **Optimistic concurrency.** Every cart change advances a `version`. Updates carry the
  client's base version; the server enforces it with the version as an EF concurrency token,
  so a stale update is a 409 and the cart is left unchanged.
- **Idempotency.** A mutating add may carry an `Idempotency-Key`. The same key with the same
  body replays the first response; the same key with a different body is a 409. The key record
  is written in the same transaction as the cart change, so a retry never applies the add twice.
- **Transactional outbox.** Checkout writes the cart state change and a `CartCheckedOut` outbox
  row in one transaction. A background relay forwards unpublished rows to RabbitMQ. The consumer
  dedups on the event's `MessageId`. The result is at-least-once delivery with effectively-once
  processing; we do not claim exactly-once.
- **Liveness vs readiness.** `/alive` reflects only live-tagged checks, so a dependency outage
  does not restart the process; `/health` reflects all checks, so the instance is pulled from
  the load balancer while a dependency is down.

## Documented decisions and scope

These are choices made on purpose, drawn where the line is, so they read as deliberate rather
than missed:

- **The cart code uses Postgres; the design doc describes the production cart as Redis-ephemeral.**
  The cart service has no catalog of its own, so it stores the caller-supplied price snapshot
  and the order context re-prices at checkout. The relational model here makes the concurrency
  and idempotency mechanics concrete; the design doc owns the production storage choice.
- **Idempotency is wired on the add endpoint only.** The pattern generalizes to the other
  mutations; add is where the assignment exercises it.
- **An add with no key is processed at-least-once.** The client owns retry safety by sending a
  key; without one, a network retry can apply twice.
- **The cart lock is enforced at the API boundary** (a 409 on the mutation endpoints once a cart
  is checked out); the aggregate also guards `Checkout()`.
- **The update's base version travels in the body.** An `If-Match` header carrying the version as
  an ETag is the more REST-mature alternative.
- **Consumer dedup is in-memory for the demo.** The production form is a durable inbox table
  written in the consume transaction; that table is design-doc only here.
- **Migrations are applied on startup** for a one-command demo. In production this is a separate,
  gated deployment step so instances do not race to migrate.

### Out of scope (deliberately not built)

- Guest-to-user cart merge on login.
- Commutative-merge refinement beyond summing quantities for the same product.
- Authoritative checkout re-pricing (the cart stores a display snapshot; re-pricing belongs to
  the order/pricing context).
- Saga orchestration and compensations (design-doc only; the cart proves the delivery guarantee,
  not the coordination pattern).

## Testing approach

The acceptance criteria were written first, from the brief, as Given/When/Then scenarios; the
tests assert those scenarios and the production code was written to pass them. Integration tests
run end to end against a real Postgres (Testcontainers), so constraints and row-versioning behave
exactly as in production. The idempotent-consumer test uses MassTransit's in-memory harness.

## Tech stack

ASP.NET Core 8 (.NET 8 LTS), EF Core + Npgsql (PostgreSQL), MassTransit + RabbitMQ,
FluentValidation, xUnit + WebApplicationFactory + Testcontainers.
