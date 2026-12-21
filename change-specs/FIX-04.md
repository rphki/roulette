# FIX-04 · Refuse framing of Game.Api pages (X-Frame-Options: DENY)

## Source

ZAP baseline report: `/Users/me/workspace/workbench/runtime/scans/20261217-143528121-zap/report.json`

## Finding

Missing Anti-clickjacking Header

Game.Api responses have no X-Frame-Options header and no CSP frame-ancestors. Another origin can load the roulette UI in an iframe and trick a logged-in player into clicking Place bet or Top up (clickjacking).

## Evidence

ZAP 10020-1 (Medium/Medium), param x-frame-options, on GET /, / and /?bet=even. src/Game.Api/Program.cs:35-40 sets no response headers. src/Game.Api/wwwroot/index.html:16,35,64-66 has the login, top-up and bet controls, which act with the bearer token kept in localStorage (app.js:2,22).

## Triage

Fix. The game page has state-changing controls: Place bet, Top up 50 and Log out. Any site can frame it today. Nothing in SPEC.md or ARCHITECTURE.md says the UI must be embedded by another origin, so frames should be refused. X-Frame-Options: DENY also covers browsers that ignore CSP frame-ancestors.

## Change

In src/Game.Api/Program.cs, in the same response-header middleware that runs before the static files, set X-Frame-Options: DENY on every response. Keep frame-ancestors 'none' in the CSP if the CSP ticket has landed. Update ARCHITECTURE.md only if it documents embedding.

## Acceptance

The automated regression test ServiceIntegrationTests.GameApi_Responses_DenyFraming starts Game.Api with WebApplicationFactory<Program>, using a temp SQLite path. It asserts that GET / and GET /api/tables both return X-Frame-Options: DENY. dotnet test and dotnet format --verify-no-changes pass.