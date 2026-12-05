# 0001. Many services, one platform

Date: 2026-12-05. Status: accepted. Record: [../council/DEBATE.md](../council/DEBATE.md). Rules: [../ARCHITECTURE.md](../ARCHITECTURE.md).

## Context

The foundation (PLAN.md) was written for one product, PingPong. Dev will build many: a shop, office management software and more, on one or two small machines (a 1 vCPU / 1-2 GB VPS and a home PC), alone. The goals are modular, decoupled, nothing clashing, fast, Native AOT where possible. Measured: one Orleans host is about 160 MB RSS, Postgres about 52 MB. Orleans 10.4 and EF Core are not Native AOT ready; the CLI, Npgsql and minimal APIs are.

## Decision

- One platform monorepo; every service is a module (`modules/<X>/`: Contracts, Module, optional Domain, cli, db, tests, README).
- One host process per machine composes the modules explicitly (`IModule` with static abstract members). One Native AOT CLI compiles each module's own command files.
- One Postgres server per machine, one database per module with its own roles; a `platform` database for Orleans clustering; one named grain storage provider per module.
- Modules call each other only through facade interfaces in Contracts; no cross-module grain calls, no cross-database access. JSON events through a same-transaction outbox, built when the first consumer exists.
- Native AOT for the CLI, migrate and any extracted non-Orleans module; the Orleans host runs JIT with reflection-free endpoints and JSON.
- A module leaves for its own process, machine or repo only on a concrete trigger, which these rules keep mechanical.

## Consequences

- Positive: one upgrade PR for everything; compile-time breakage instead of run-time drift; one silo's memory instead of N; per-module data, backups and permissions; a clear extraction path.
- Negative: modules share a blast radius (a crash or a deploy affects all), one Orleans and .NET version for all, and discipline that the architecture test must enforce.
- Supersedes PLAN.md's "one repo per product" and "copy the template per project" for Dev's own services (PLAN.md sections 3 and 7 are updated). The template idea stays for unrelated products.
