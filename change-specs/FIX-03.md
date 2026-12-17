# FIX-03 · Send a strict Content-Security-Policy from Game.Api

## Source

ZAP baseline report: `/Users/me/workspace/workbench/runtime/scans/20261217-143528121-zap/report.json`

## Finding

Content Security Policy (CSP) Header Not Set

Responses from Game.Api (/, /index.html, app.js, styles.css, /api/*) have no Content-Security-Policy header. If injected markup reaches one of the innerHTML sinks in app.js, nothing stops it from running script or loading resources from another origin.

## Evidence

ZAP 10038-1 (Medium/High) on GET /, / and /?bet=even. src/Game.Api/Program.cs:38-39 runs UseDefaultFiles/UseStaticFiles with no header middleware, and no CSP is set anywhere. src/Game.Api/wwwroot/app.js:397 puts ${table.name} and data-table="${table.tableId}" into innerHTML without esc(). index.html:86 loads only <script src="app.js"> and has no inline script or style attributes.

## Triage

Fix. Game.Api serves the browser UI and sends no CSP. app.js builds a lot of markup with innerHTML, and some values go in unescaped: table.name, table.tableId and lastWinningNumber in loadLobby. A strict same-origin policy is a real XSS backstop and costs nothing, because index.html has no inline script, style or event handlers and loads only same-origin files.

## Change

In src/Game.Api/Program.cs, before UseDefaultFiles/UseStaticFiles, add a small middleware (Response.OnStarting or headers set before next()) that sets Content-Security-Policy: default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' data:; connect-src 'self'; object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'none'. The header must be on static files, API responses and error responses. Do not add 'unsafe-inline'. Then check the UI in a browser: login, lobby, table, wheel, history and receipt must load with no CSP violations in the console.

## Acceptance

The automated regression test ServiceIntegrationTests.GameApi_Responses_SendContentSecurityPolicy starts Game.Api with WebApplicationFactory<Program>, using a temp SQLite path. It requests GET / and GET /app.js and asserts that each response has a Content-Security-Policy header containing default-src 'self', script-src 'self' and frame-ancestors 'none', and no 'unsafe-inline'. dotnet test and dotnet format --verify-no-changes pass.