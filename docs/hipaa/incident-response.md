# Incident response

Applies to a suspected leak, a stolen credential, unexpected access or a failed integrity check. Today all data is fake, so this is a rehearsal plan for the day real data is used.

## 1. Who is told, in order
1. The project owner (Narasimha) immediately.
2. The customer's privacy or security contact, within 24 hours of confirming an incident.
3. Affected vendors (Neon, Render, Vercel, Google, Brevo) if their service is involved.
4. For real patient data: the customer decides on notification to patients and regulators; the HIPAA Breach Notification Rule allows up to 60 days from discovery, but notify earlier.

## 2. Contain
- Rotate the key involved: Gemini key, Brevo key, Render deploy hook, `Seed__*` passwords, JWT signing key (this signs everyone out). Change it in Render and Vercel settings and the password manager.
- Lock accounts: set `LockoutEnd` far in the future for the user in `identity."AspNetUsers"`, and revoke refresh tokens.
- Pause AI extraction by clearing the AI key in Render if documents may be exposed.
- Do not delete anything yet.

## 3. Preserve evidence
- Export `audit_log` and `error_log` from each schema (claims, documents, identity, notifications) before any change. Audit rows are hash-chained: run the integrity check and note any break in `PrevHash`.
- Save the Render logs and the Neon query history for the period.
- Note the correlation ids of the requests involved.

## 4. Break-glass: unlock the emergency Admin
The `breakglass@summitbilling.test` account is locked for 100 years and has an unknown random password. Use it only if every normal Admin is locked out.

1. In the Neon SQL Editor (database `neondb`) clear the lock:
   ```sql
   UPDATE identity."AspNetUsers"
   SET "LockoutEnd" = NULL, "AccessFailedCount" = 0
   WHERE "Email" = 'breakglass@summitbilling.test';
   ```
2. Make a new password hash on a trusted machine. Save this as `hash.cs` outside the repo and run `dotnet run hash.cs -- "<new password>"` (a .NET 10 file-based app):
   ```csharp
   #:package Microsoft.Extensions.Identity.Core@10.0.0
   using Microsoft.AspNetCore.Identity;
   Console.WriteLine(new PasswordHasher<object>().HashPassword(new object(), args[0]));
   ```
3. Store that hash and a new security stamp:
   ```sql
   UPDATE identity."AspNetUsers"
   SET "PasswordHash" = '<hash from step 2>', "SecurityStamp" = gen_random_uuid()::text
   WHERE "Email" = 'breakglass@summitbilling.test';
   ```
4. Sign in with the new password and complete MFA setup. Every use is logged as a warning and audited as `BreakGlassUsed`.
5. After the incident, lock it again:
   ```sql
   UPDATE identity."AspNetUsers" SET "LockoutEnd" = now() + interval '100 years'
   WHERE "Email" = 'breakglass@summitbilling.test';
   ```
   and discard the password.

Rehearse steps 1 to 5 once on the local database before relying on them.

## 5. After
Write down what happened, what was exposed, how it was contained and what changes. Update [risk-analysis.md](risk-analysis.md).
