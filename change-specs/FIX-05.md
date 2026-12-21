# FIX-05 · Send X-Content-Type-Options: nosniff from Game.Api

## Source

ZAP baseline report: `/Users/me/workspace/workbench/runtime/scans/20261217-143528121-zap/report.json`

## Finding

X-Content-Type-Options Header Missing

No Game.Api response sends X-Content-Type-Options: nosniff, so browsers may MIME-sniff responses. That includes proxied bodies whose Content-Type comes from an upstream service, and status-only error responses with no Content-Type.

## Evidence

ZAP 10021 (Low/Medium) on GET /, /?bet=even, /app.js and /styles.css. src/Game.Api/Program.cs:63-67 returns the Identity.Api body with upstream.Content.Headers.ContentType?.MediaType, and Program.cs:93 returns a bare status code. No middleware in Program.cs sets nosniff.

## Triage

Fix. Some Game.Api responses take their Content-Type from elsewhere. /api/auth/login copies the upstream Identity.Api type (Program.cs:63-67), and error or empty responses may have no type at all. nosniff makes browsers trust the declared type, so a response can't be sniffed into script or HTML. It is a one-line, zero-risk hardening.

## Change

In src/Game.Api/Program.cs, in the same response-header middleware that runs before UseDefaultFiles/UseStaticFiles, set X-Content-Type-Options: nosniff on every response, including static files, API results and error responses.

## Acceptance

The automated regression test ServiceIntegrationTests.GameApi_Responses_SendNoSniff starts Game.Api with WebApplicationFactory<Program>, using a temp SQLite path. It asserts that GET /app.js, GET /styles.css and GET /api/me (401 without a token) all return X-Content-Type-Options: nosniff. dotnet test and dotnet format --verify-no-changes pass.