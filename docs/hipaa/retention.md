# Retention

ClaimsDesk holds fake data only. This note states what is kept today and the target for real data. The targets are proposals for the customer to confirm; they are not legal advice.

| Data | Kept today | Target for real data |
|---|---|---|
| Uploaded documents (encrypted) | Until deleted by an administrator; no automatic purge | Keep while the claim is open, then the period the customer's records policy sets |
| Claims and patients | Until deleted by an administrator | As above |
| Audit log | Kept; append-only; never purged | At least 6 years (HIPAA documentation period) |
| Error log | Kept; no automatic purge; carries no patient details | 90 days, then delete |
| Alert history | Kept; ids and counts only | 90 days |
| Assistant conversations (encrypted) | Until the user deletes them; no automatic purge | 90 days, then delete |
| Refresh tokens | Expire after 8 hours; revoked at sign-out | Unchanged |
| Backups | Provider's free-tier defaults | Defined retention under a paid plan with a BAA |

## Deleting a claim on request
There is no self-service delete today. An administrator does it in the database:
1. Find the claim and its source document in `claims.claims` (`SourceDocumentId`) and `documents.documents`.
2. Delete the stored file row in `documents.stored_files`, then the document row, then the claim (its lines and status history go with it).
3. Do not touch `audit_log`: it keeps the record that the data existed and was deleted. Add an audit entry for the deletion.
4. Confirm the claim no longer appears in the app.

A scheduled purge job and an admin "delete claim" action are Phase 2 items.
