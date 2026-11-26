# AllianceCapital V1 — architecture baseline

New application: no legacy source or production data. Four layers: Desktop calls Application; Application references Domain. Infrastructure implements Application/Domain abstractions and references inward. Desktop references Infrastructure only for composition. Domain has no UI or storage dependencies.

## Implemented foundations
- Domain rules for integer-FCFA payment limits, calendar-month due dates, cancellation prerequisites, reminder schedule and role inheritance.
- SQLite version 1 initialization: foreign keys, unique chassis/active motorcycle, operation ID, reference and reminder occurrence constraints; indexes; immutable payment/audit update/delete triggers; integrity check.
- Two fixed accounts bootstrapped atomically with separate user-provided passwords, random salts and PBKDF2-SHA256. No default passwords.
- Payment service checks contract state and balance; SQLite write transaction records payment and audit together and prevents duplicate operation IDs. Uses parameterized SQL.

## Essential limitations
This is not a finished application. The application-layer session service issues random in-memory tokens after successful login, expires and revokes them, and guards customer, stock and payment use cases. It is not yet a complete desktop security design: account recovery, administrative approval and security review remain. Payment correction requests use administrator-approved transactional reversal and replacement with request/decision audit history; delivery correction requests preserve old and new values. The new screens are cross-compiled but require Windows testing. Reminder handling and many other modules are missing. Expense recording and listing are implemented and have an initial UI; expense corrections and reports remain missing, and the new UI has not been tested on Windows. Contract creation, delivery and administrator cancellation use transactional stock updates with audit, but the UI and whole lifecycle have not been validated on Windows. The initial schema is not production-ready. Document storage, preview and encrypted backup do not yet exist. Initial account, customer, motorcycle, contract and payment desktop forms cross-compile but have not been executed on Windows. Never use real data.

## Planned implementation
Use application-layer authorization with two fixed roles; administrators inherit all Standard permissions. Sensitive corrections and cancellations require administrator approval and auditable decisions. Recheck balance within each financial transaction. Reminder identity is contract/type/scheduled date, and only explicit action marks it handled. Stop future generation on settlement/cancellation; retain history. Store PDF/JPG/JPEG/PNG privately with safe validation and preview, and preserve files when records are archived. Consistent SQLite and document snapshots go into authenticated-encrypted archives; administrator-controlled passphrase, integrity verification, administrator-confirmed restore, and safety copy are mandatory. Losing the passphrase makes the backup unrecoverable. The UI follows the approved design specification and must be tested on Windows 11 at 100%, 125% and 150% DPI.

Expense categories were not enumerated in the supplied specifications; choose a short predefined list and document it. The official logo was not supplied.
