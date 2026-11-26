# AllianceCapital V1 — work in progress

New Windows 11 x64 offline application. There is no legacy application or production database. This is **not yet a usable application**; the desktop project has initial login, customer, motorcycle, contract and payment screens, not yet run on Windows. Do not use it with real financial data.

Implemented so far: four-layer solution skeleton, domain rules, first SQLite schema and initialization, two-account credential bootstrap and authentication primitives, a transactionally recorded payment use case, in-memory authorization sessions, initial customer and motorcycle services, and contract creation, delivery and cancellation services. See `docs/DECISIONS_AND_AUDIT.md` and `docs/ARCHITECTURE.md` for precise scope and limitations.

Build: `dotnet build AllianceCapital.sln` on Windows with .NET SDK 10.0.403. On Linux cross-build use `dotnet build AllianceCapital.sln -p:EnableWindowsTargeting=true`. Tests: `dotnet test tests/AllianceCapital.Domain.Tests` and `dotnet test tests/AllianceCapital.Infrastructure.Tests`. Windows desktop execution and Windows 11 validation have not been performed.
