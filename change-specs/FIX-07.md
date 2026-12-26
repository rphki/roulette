# FIX-07 · Hidden numbers, broken receipts and a stale history

## Source

Found by hand in the browser while testing CS-29 to CS-33. All three are older than those tickets.

## Finding 1: The last row of the table is cut off

On a desktop screen with a low window, the numbers 34, 35 and 36 are partly or fully outside the table and cannot be used. This affects both versions.

**Evidence:** Seen at 1200 × 800 and 1200 × 700 pixels. At 1200 × 900 everything is visible. In `styles.css` the wheel takes `30vh` and the number grid `58vh`. With the page header, the table name and the phase line this is more than the window, and `.table-pane` hides the rest.

**Change:** The wheel and the number grid share the height that is really left. In a low window the wheel shrinks first. The bet column keeps a width at which "Ungerade", the coin piles and the button stay readable. If the window is too low even for that, the table area scrolls instead of hiding fields. The layout for narrow screens in `demo.css` stays as it is.

## Finding 2: The receipt link shows an error

In the microservices version, the receipt icon in the history opens a page with HTTP 401.

**Evidence:** `receiptCell` in `app.js` is a plain link to `/api/rounds/{roundId}/receipt`. A link sends no bearer token, and the route needs one. The same request with the token returns 200.

**Change:** The icon becomes a button. The page loads the receipt with the token, like every other request, and shows it in a dialog like the help from CS-32: table, round ID, start and end, winning number, rules version, the player's own bets with acceptance time, stake and score, and the ledger entries. An error appears as a message in the log. The route does not change, and the token never goes into a URL. All texts are in `texts.js`, in English and German.

## Finding 3: The history does not update after a round

In the microservices version, "Your history" is loaded only after login, after a top-up and when the language changes. A finished bet is missing until then.

**Evidence:** `loadTable` in `app.js` calls `loadHistory` only in the demo.

**Change:** The page loads the history again when a round has finished at any table, in both versions. The lobby, which is polled every second, shows when that happens. The history is no longer loaded every second in the demo.

## Acceptance

- At 1200 × 800, 1200 × 700 and 1200 × 600 pixels, all numbers from 0 to 36, the four outside fields, the coin piles and the bet button are fully visible or can be reached by scrolling the table area. At 800 and 700 pixels no scrolling is needed. This holds in English and German, in both versions.
- At 1200 × 900 pixels and at a width of 375 pixels the page looks as before.
- The receipt button opens the receipt of that round, with the own bets and their ledger entries only. It works with the keyboard, and the dialog closes like the help.
- No request puts the token into a URL.
- A finished bet appears in the history within two seconds after the result, without a login or reload, also when it was placed at the table that is not open.
- An automated test in `ServiceIntegrationTests` places a bet as `alice` and checks the receipt route: 401 without a token, 200 with it, and only bets and ledger entries of `alice`.
- `ci/check.sh fast` and `dotnet format --verify-no-changes` pass.
