# AllianceCapital V1 — decisions and development status

## Project context
This is a new application built from scratch. No previous application, production database or legacy repository exists. The supplied specifications and binding user decisions govern the implementation.

## Binding decisions
- Windows 11 x64; one offline workstation; WinForms, SQLite, four dependency-inverted layers.
- Exactly Standard and Administrator roles; Administrator includes all Standard permissions.
- Payments cannot exceed the remaining contract balance. No customer-credit, overpayment or refund module.
- Payment, delivery and expense corrections and contract cancellation require administrator approval. Standard can request corrections; the administrator can approve or reject with a recorded reason.
- Cancellation is blocked if any payment was recorded; a delivered motorcycle must be physically returned and verified before it becomes available. Cancellation and stock update must be atomic and auditable.
- Reminders occur at J-15, J-7, J-2, J, J+1 and each seven days thereafter. Keep missed relevant occurrences separate. Only explicit handling marks one handled; retain history; stop generating future reminders on payment in full or cancellation.
- Expense recording is V1. PDF/JPG/JPEG/PNG documents are stored locally, preserved when associated records are archived, with safe preview.
- Every backup archive is encrypted before writing to its destination, with an administrator-controlled passphrase. Loss of the passphrase makes that backup unrecoverable. Verify backups; require administrator confirmation and a safety copy before restore.

## Status (current iteration)
- Solution: four-layer project; builds via Linux Windows cross-targeting. Windows 11 execution not tested.
- Domain: payment limit, due-date, cancellation prerequisite, reminder schedule and role rules, with unit tests.
- Database: initial versioned SQLite schema and integrity check; new-database integration tests exist. Schema remains under development and must not be treated as production-ready.
- Accounts: two-account bootstrap using salted PBKDF2, credential checking and in-memory random-token sessions with eight-hour expiration and logout. No account recovery or full security audit. Desktop initialization and login were cross-compiled but not executed on Windows.
- Payments: session-authorized service and SQLite repository record payment and audit together, reject excess, duplicates and cancelled contracts; concurrency and rollback tests pass. A basic payment/history UI and correction request/decision workflow are wired; the new workflow requires Windows validation.
- Customers: session-authorized create, update and search with SQLite and audit. Initial desktop forms are wired but not executed on Windows; client history, archive and design-system finishing remain.
- Motorcycles: session-authorized create, edit and search; contract creation/delivery/cancellation updates stock in transactions. Initial connected stock screen cross-compiled but not executed on Windows.
- Contracts: create, search, delivery, payment-progress queries and administrator cancellation with return verification; transactional integration tests. Initial connected contract and payment forms cross-compiled but not run on Windows. Cancellation with any recorded payment is blocked. Delivery correction request/approval is now implemented and cross-compiled, pending Windows validation.
- Expenses: initial session-protected recording and listing service with predefined categories, SQLite transactions and audit; correction approvals and reporting are not implemented. An initial recording/list UI is connected but not tested on Windows.
- Payment and delivery approval requests: submitted with reasons, reviewed, approved/rejected by administrator, with transactional correction and history. Automated integration tests pass; WinForms screens not yet tested on Windows. Expense correction approvals remain unimplemented.
- Reminder persistence, documents, backup, reports and installer: not implemented as working features.
- Windows 11 UI execution, design-system finishing and acceptance testing: not performed.

## Remaining roadmap
Complete authentication and authorization; repository and application use cases; core modules and approval workflows; reminder persistence; documents and encrypted backup/restore; UI; exports and printing; installer, documentation, security and Windows 11 validation. Test and build after each stage.

## Preliminary Windows test build
A test-only Windows x64 publish uses `%LOCALAPPDATA%/AllianceCapital-V1-TEST`, a fictional seed database, two publicly documented demo accounts, and an explicitly confirmed reset. The test build is not production-ready. Cross-compilation and service tests do not validate the Windows user interface.

## UI/UX update
The uploaded design system has been reviewed. A shared WinForms theme, persistent sidebar shell and real-data dashboard were added; existing screens remain connected to their services. Windows UI validation has not been performed and this phase is not complete. See `UI_UX_REVIEW.md`.
