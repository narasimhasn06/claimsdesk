# ClaimsDesk — project notes

- Build plan (Phase 1: 7 days, Phase 2: 10 days): https://claude.ai/artifact/A1iNvoUt2tm6Vq2et3J7QU
- Repo (to create on Day 1): github.com/narasimhasn06/claimsdesk
- Option B (booking assistant with AI voice agent) comes after ClaimsDesk.

Open decisions: hosting (Render free vs small VPS) by Day 6; payment gateway (Razorpay or Stripe, test mode) for Phase 2.

## Project documentation

| # | Document | What it covers |
|---|---|---|
| 01 | [Requirements (use cases)](01-requirements-use-cases.md) | Actors, 31 use cases, business rules, non-functional requirements, traceability |
| 02 | [High-level design](02-high-level-design.md) | Architecture, components, deployment, routing, data and security architecture |
| 03 | [Low-level design](03-low-level-design.md) | Per-service classes, endpoints, data models, algorithms, configuration, error codes |
| 04 | [Unit test cases](04-unit-test-cases.md) | Every xUnit test by project, with input and expected result, plus gaps |
| 05 | [System test cases](05-system-test-cases.md) | End-to-end test cases per feature, security and non-functional checks, E2E suite map |
| 06 | [User manual](06-user-manual.md) | How Admins, Billers and Viewers use every page, plus running the system |
| 07 | [System flow diagrams](07-system-flow-diagrams.md) | Architecture, navigation map, page-by-page flows, background flows, state diagrams |

Other documents: [architecture.svg](architecture.svg), [measured results](measured-results.md), [database portability](database-portability.md), [HIPAA pack](hipaa/), [security scans](security/), [case study](case-studies/05-claimsdesk.md).
