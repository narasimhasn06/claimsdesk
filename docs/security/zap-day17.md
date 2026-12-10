# Security checks: Day 17 (10 Dec 2026)

Hardening day. Passive OWASP ZAP baseline scans (ghcr.io/zaproxy/zaproxy:stable) against the live site again, plus live checks of the fixes made today. Fake data only.

## ZAP results
| Target | Fail | Warn | Report | Day 7 |
|---|---|---|---|---|
| Web (Vercel) | 0 | 8 | [zap-day17-web.html](zap-day17-web.html) | 0 fail, 8 warn |
| API (`/api/claims` through Vercel) | 0 | 8 | [zap-day17-api.html](zap-day17-api.html) | 0 fail, 1 warn |

The web warnings are the same 8 as on Day 7, all reviewed and accepted then: cache-control advice (10015, 10049, 10050), `style-src 'unsafe-inline'` in the CSP (10055, needed by the chart library's inline styles), Cross-Domain Misconfiguration (10098, Vercel's `Access-Control-Allow-Origin: *` on static files only), Modern Web Application (10109, informational), missing Cross-Origin-Embedder-Policy (90004), and one suspicious comment in the minified bundle (10027, a library comment).

The API scan shows 8 warnings instead of 1 only because the scanner, refused with 401 at `/api/claims`, went on to crawl the web pages at the same address, so the same 7 web warnings were counted again. The only API-specific warning is unchanged from Day 7: Non-Storable Content (10049) on the 401 responses, which is intended (`Cache-Control: no-store`). No new warnings, no failures.

Caveat: the scans are passive and unauthenticated. Authenticated behaviour is covered by the end-to-end tests and the checks below.

## What Day 17 added
- **Dependency scanning:** every NuGet package with a moderate, high or critical advisory fails the restore (`Directory.Build.props`, NU1902/NU1903/NU1904 as errors). Today's advisories were fixed by moving to ASP.NET Core / EF Core 10.0.16 and pinning `Microsoft.Bcl.Cryptography` 10.0.16 and `System.Text.Json` 11.0.1. `npm audit --audit-level=high` runs in CI. Dependabot opens weekly update pull requests (major .NET versions ignored).
- **Secret scanning:** gitleaks scans the whole git history in CI (33 commits, no leaks), and GitHub secret scanning with push protection is on.
- **End-to-end tests:** 5 Playwright tests run the whole app in Docker on every push, signing in as Admin, Biller (both with two-step sign-in) and Viewer.

## Live checks
1. **One correlation id:** `X-Correlation-Id` now appears once per response (it appeared twice on Day 7).
2. **Sign-in limit per visitor:** 7 wrong sign-ins through the web app returned `401 401 401 401 401 429 429`. Before today the live limit never triggered: behind Render each request came from a different Cloudflare address. The limit now uses `X-Vercel-Forwarded-For` (set by Vercel) or `CF-Connecting-IP` (set by Cloudflare).
3. **Forged headers:** a request through the web app carrying forged `X-Forwarded-For` and `X-Vercel-Forwarded-For` values still arrived with the real visitor address in `X-Vercel-Forwarded-For` (Vercel overwrites it).
4. **Status words:** error messages and the assistant's tool results say "In review" and "Partly paid", not `InReview` / `PartiallyPaid`.

## Known items
- A caller going straight to the Render URL (not through the web app) could set its own `X-Vercel-Forwarded-For` to dodge the per-address limit. Account lockout after 5 wrong passwords still applies. Accepting traffic only from Vercel would close this.
- Gemini's free tier returned HTTP 503 during the evening, so the assistant evaluation was not re-run on Day 17; the code change it covers (status labels) is checked by unit tests.
