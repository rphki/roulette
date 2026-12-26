// Every text the player sees, for both versions of the page. Each language has the same keys.
// In HTML: data-text, data-text-label (aria-label), data-text-title, data-text-placeholder.
// In scripts: t("key", { placeholder: value }).
const texts = {
  en: {
    "page.title": "Roulette",
    "page.title-demo": "Roulette · Browser demo",
    "page.heading": "Roulette",
    "language.label": "Language",
    "demo.note": "Demo in your browser: your own table, play money, a reload starts again.",
    "demo.source": "Microservices version on GitHub",
    "demo.loading": "Loading the game…",
    "demo.start-failed": "The game could not start. It needs a current browser with WebAssembly.",
    "login.hint": "Test accounts: alice/password and bob/password. Start Identity (:5103) and Wallet (:5104) with Game.",
    "login.username": "Username",
    "login.password": "Password",
    "login.submit": "Log in",
    "login.name": "Your name",
    "login.play": "Play",
    "login.logout": "Log out",
    "login.change-name": "Change name",
    "login.signing-in": "Signing in…",
    "login.signed-out": "Signed out.",
    "login.no-token": "Login response had no token. Check Identity.Api on port 5103.",
    "login.dropped": "Session dropped: {reason}. Is Wallet.Api running on port 5104?",
    "lobby.title": "Lobby",
    "lobby.phase": "{phase} · {count} bets",
    "lobby.last": "Last: {number}",
    "lobby.join": "Watch / join",
    "leaderboard.title": "Leaderboard",
    "leaderboard.unavailable": "Leaderboard unavailable",
    "npc.cautious": "Cautious: 1 point on red or black",
    "npc.bold": "Bold: 5 points on a single number",
    "player.points": "{balance} points",
    "player.topup": "Top up 50",
    "player.topped-up": "Topped up 50 points.",
    "player.open-bets": "Open bets",
    "table.label": "Table",
    "table.pick": "Pick a table.",
    "table.classic": "Classic Table",
    "table.vip": "VIP Table",
    "phase.place-bets": "Place your bets",
    "phase.last-bets": "Last bets",
    "phase.rien-ne-va-plus": "Rien ne va plus",
    "phase.spinning": "Spinning",
    "phase.result": "Result",
    "phase.settled": "Settled",
    "wheel.idle": "Roulette wheel",
    "wheel.spinning": "Wheel spinning",
    "wheel.stopped": "Wheel stopped on {number}",
    "field.even": "Even",
    "field.odd": "Odd",
    "field.red": "Red",
    "field.black": "Black",
    "bet.even": "even",
    "bet.odd": "odd",
    "bet.red": "red",
    "bet.black": "black",
    "bet.stake": "Stake",
    "bet.coin": "1 point",
    "bet.coins": "{count} points",
    "bet.submit": "Bet {stake} on {field}",
    "bet.win": "Possible win: {points}",
    "bet.accepted": "Bet accepted.",
    "column.player": "Player",
    "column.bet": "Bet",
    "column.stake": "Stake",
    "column.score": "Score",
    "column.table": "Table",
    "column.result": "Result",
    "column.receipt": "Receipt",
    "log.title": "Log",
    "log.round-bets": "Bets this round",
    "log.no-bets": "No bets yet.",
    "log.last-result": "Last result",
    "log.no-result": "No completed round yet.",
    "log.history": "Your history",
    "log.no-games": "No games yet.",
    "log.history-unavailable": "History unavailable.",
    "error.unreachable": "Cannot reach {url}. Is Game.Api running, and are Identity/Wallet/Leaderboard up?",
    "error.invalid-bet": "Use a request ID, a valid bet, and a stake from 1 to 10.",
    "error.insufficient-balance": "Insufficient balance.",
    "error.round-closed": "Round is closed.",
    "error.table-missing": "Table not found.",
    "error.invalid-name": "Use a name with 1 to 20 characters.",
    "error.name-needed": "Enter your name to play.",
    "help.label": "Help: {area}",
    "help.close": "Close",
    "help.title.page": "How it works",
    "help.page": "This is roulette with play money. Computer players bet in every round, and you can just watch.\nTo play, sign in at the top right, pick a field on the table and place your bet before time runs out.",
    "help.page-demo": "This is roulette with play money. Computer players bet in every round, and you can just watch.\nTo play, enter your name at the top right, pick a field on the table and place your bet before time runs out.\nThe game runs only in your browser. A reload starts it again and keeps only your name.",
    "help.title.lobby": "Lobby",
    "help.lobby": "All tables at a glance: what is happening now, how many bets are placed and the last winning number.\nChoose “Watch / join” to open a table. You can switch at any time. Your bets stay in place.",
    "help.title.classic": "Classic Table",
    "help.classic": "The main table. Rules and stakes are the same at every table.",
    "help.title.vip": "VIP Table",
    "help.vip": "Same rules and stakes as Classic, but its rounds start at a different time. While one table is spinning, you can often bet at the other.",
    "help.title.leaderboard": "Leaderboard",
    "help.leaderboard": "Everyone who has finished a round, ranked by score. The score is everything won minus everything lost. Topping up does not change it.\n🐢 and 🔥 mark computer players.",
    "help.title.account": "Your account",
    "help.account": "Your points and the bets still open at this table. You start with 100 points.\nOut of points? “Top up 50” gives you 50 more, as often as you like.",
    "help.title.table": "The table",
    "help.table": "1. Pick a number, or Even, Odd, Red or Black.\n2. Pick a pile of 1, 2, 5 or 10 coins and press the yellow button. You can place several bets in a round.\n3. Bets are open during “Place your bets” and “Last bets”. After “Rien ne va plus” the wheel spins.\nA correct number wins 35 times your stake. Even, Odd, Red and Black win as much as your stake. You also get your stake back. On 0, only a bet on 0 wins.",
    "help.title.log": "Log",
    "help.log": "What happened at this table: the last winning number, who bet on what, and how many points each player won or lost.\nWhen you are signed in, “Your history” lists your own finished bets at all tables.",
    "help.log-demo": "What happens at this table: the bets of the current round, the last winning number, who bet on what, and how many points each player won or lost.\nWhen you play, “Your history” lists your own finished bets at all tables."
  },
  de: {
    "page.title": "Roulette",
    "page.title-demo": "Roulette · Browser-Demo",
    "page.heading": "Roulette",
    "language.label": "Sprache",
    "demo.note": "Demo in deinem Browser: dein eigener Tisch, Spielgeld, beim Neuladen beginnt alles von vorn.",
    "demo.source": "Microservices-Version auf GitHub",
    "demo.loading": "Das Spiel wird geladen …",
    "demo.start-failed": "Das Spiel konnte nicht starten. Es braucht einen aktuellen Browser mit WebAssembly.",
    "login.hint": "Testkonten: alice/password und bob/password. Starte Identity (:5103) und Wallet (:5104) zusammen mit Game.",
    "login.username": "Benutzername",
    "login.password": "Passwort",
    "login.submit": "Anmelden",
    "login.name": "Dein Name",
    "login.play": "Mitspielen",
    "login.logout": "Abmelden",
    "login.change-name": "Name ändern",
    "login.signing-in": "Anmeldung läuft …",
    "login.signed-out": "Abgemeldet.",
    "login.no-token": "Die Antwort auf die Anmeldung enthielt kein Token. Prüfe Identity.Api auf Port 5103.",
    "login.dropped": "Sitzung beendet: {reason}. Läuft Wallet.Api auf Port 5104?",
    "lobby.title": "Lobby",
    "lobby.phase": "{phase} · {count} Einsätze",
    "lobby.last": "Letzte Zahl: {number}",
    "lobby.join": "Zusehen / mitspielen",
    "leaderboard.title": "Rangliste",
    "leaderboard.unavailable": "Rangliste nicht verfügbar",
    "npc.cautious": "Vorsichtig: 1 Punkt auf Rot oder Schwarz",
    "npc.bold": "Mutig: 5 Punkte auf eine einzelne Zahl",
    "player.points": "{balance} Punkte",
    "player.topup": "50 aufladen",
    "player.topped-up": "50 Punkte aufgeladen.",
    "player.open-bets": "Offene Einsätze",
    "table.label": "Tisch",
    "table.pick": "Wähle einen Tisch.",
    "table.classic": "Classic-Tisch",
    "table.vip": "VIP-Tisch",
    "phase.place-bets": "Bitte setzen",
    "phase.last-bets": "Letzte Einsätze",
    "phase.rien-ne-va-plus": "Nichts geht mehr",
    "phase.spinning": "Kugel rollt",
    "phase.result": "Ergebnis",
    "phase.settled": "Abgerechnet",
    "wheel.idle": "Rouletterad",
    "wheel.spinning": "Das Rad dreht sich",
    "wheel.stopped": "Die Kugel liegt auf {number}",
    "field.even": "Gerade",
    "field.odd": "Ungerade",
    "field.red": "Rot",
    "field.black": "Schwarz",
    "bet.even": "gerade",
    "bet.odd": "ungerade",
    "bet.red": "rot",
    "bet.black": "schwarz",
    "bet.stake": "Einsatz",
    "bet.coin": "1 Punkt",
    "bet.coins": "{count} Punkte",
    "bet.submit": "{stake} auf {field} setzen",
    "bet.win": "Möglicher Gewinn: {points}",
    "bet.accepted": "Einsatz angenommen.",
    "column.player": "Spieler",
    "column.bet": "Feld",
    "column.stake": "Einsatz",
    "column.score": "Punkte",
    "column.table": "Tisch",
    "column.result": "Ergebnis",
    "column.receipt": "Beleg",
    "log.title": "Verlauf",
    "log.round-bets": "Einsätze dieser Runde",
    "log.no-bets": "Noch keine Einsätze.",
    "log.last-result": "Letztes Ergebnis",
    "log.no-result": "Noch keine Runde beendet.",
    "log.history": "Deine Spiele",
    "log.no-games": "Noch keine Spiele.",
    "log.history-unavailable": "Deine Spiele sind nicht verfügbar.",
    "error.unreachable": "{url} ist nicht erreichbar. Läuft Game.Api, und laufen Identity, Wallet und Leaderboard?",
    "error.invalid-bet": "Wähle ein gültiges Feld und einen Einsatz von 1 bis 10.",
    "error.insufficient-balance": "Dein Guthaben reicht nicht.",
    "error.round-closed": "Die Runde ist geschlossen.",
    "error.table-missing": "Tisch nicht gefunden.",
    "error.invalid-name": "Der Name braucht 1 bis 20 Zeichen.",
    "error.name-needed": "Gib deinen Namen ein, um mitzuspielen.",
    "help.label": "Hilfe: {area}",
    "help.close": "Schließen",
    "help.title.page": "So funktioniert es",
    "help.page": "Das ist Roulette mit Spielgeld. Computerspieler setzen in jeder Runde, und du kannst einfach zusehen.\nZum Mitspielen meldest du dich oben rechts an, wählst ein Feld auf dem Tisch und setzt, bevor die Zeit abläuft.",
    "help.page-demo": "Das ist Roulette mit Spielgeld. Computerspieler setzen in jeder Runde, und du kannst einfach zusehen.\nZum Mitspielen gibst du oben rechts deinen Namen ein, wählst ein Feld auf dem Tisch und setzt, bevor die Zeit abläuft.\nDas Spiel läuft nur in deinem Browser. Beim Neuladen beginnt es von vorn, nur dein Name bleibt.",
    "help.title.lobby": "Lobby",
    "help.lobby": "Alle Tische auf einen Blick: was gerade passiert, wie viele Einsätze liegen und welche Zahl zuletzt gewonnen hat.\nMit „Zusehen / mitspielen“ öffnest du einen Tisch. Du kannst jederzeit wechseln, deine Einsätze bleiben liegen.",
    "help.title.classic": "Classic-Tisch",
    "help.classic": "Der Haupttisch. Regeln und Einsätze sind an allen Tischen gleich.",
    "help.title.vip": "VIP-Tisch",
    "help.vip": "Gleiche Regeln und Einsätze wie am Classic-Tisch, aber die Runden beginnen zu einer anderen Zeit. Während an einem Tisch die Kugel rollt, kannst du oft am anderen setzen.",
    "help.title.leaderboard": "Rangliste",
    "help.leaderboard": "Alle, die eine Runde beendet haben, sortiert nach Punkten. Gezählt wird alles Gewonnene minus alles Verlorene. Aufladen ändert daran nichts.\n🐢 und 🔥 stehen für Computerspieler.",
    "help.title.account": "Dein Konto",
    "help.account": "Deine Punkte und deine offenen Einsätze an diesem Tisch. Du beginnst mit 100 Punkten.\nKeine Punkte mehr? „50 aufladen“ gibt dir 50 dazu, so oft du willst.",
    "help.title.table": "Der Spieltisch",
    "help.table": "1. Wähle eine Zahl oder Gerade, Ungerade, Rot oder Schwarz.\n2. Wähle einen Haufen mit 1, 2, 5 oder 10 Münzen und drück den gelben Knopf. Du kannst in einer Runde mehrmals setzen.\n3. Setzen kannst du bei „Bitte setzen“ und „Letzte Einsätze“. Nach „Nichts geht mehr“ rollt die Kugel.\nEine richtige Zahl gewinnt das 35-Fache deines Einsatzes. Gerade, Ungerade, Rot und Schwarz gewinnen so viel wie dein Einsatz. Deinen Einsatz bekommst du dazu zurück. Bei 0 gewinnt nur, wer auf die 0 gesetzt hat.",
    "help.title.log": "Verlauf",
    "help.log": "Was an diesem Tisch passiert ist: die letzte Gewinnzahl, wer worauf gesetzt hat und wie viele Punkte alle gewonnen oder verloren haben.\nWenn du angemeldet bist, zeigt „Deine Spiele“ deine beendeten Einsätze an allen Tischen.",
    "help.log-demo": "Was an diesem Tisch passiert: die Einsätze der laufenden Runde, die letzte Gewinnzahl, wer worauf gesetzt hat und wie viele Punkte alle gewonnen oder verloren haben.\nWenn du mitspielst, zeigt „Deine Spiele“ deine beendeten Einsätze an allen Tischen."
  }
};

const languageKey = "roulette-language";
let language = localStorage.getItem(languageKey);
if (!Object.hasOwn(texts, language)) {
  language = navigator.language.toLowerCase().startsWith("de") ? "de" : "en";
}

const hasText = key => Object.hasOwn(texts[language], key);

// A missing key shows up as the key itself.
function t(key, values = {}) {
  const text = hasText(key) ? texts[language][key] : key;
  return text.replace(/\{(\w+)\}/g, (placeholder, name) => values[name] ?? placeholder);
}

function applyTexts() {
  document.documentElement.lang = language;
  document.querySelectorAll("[data-text]").forEach(element => {
    element.textContent = t(element.dataset.text);
  });
  for (const [data, attribute] of [["label", "aria-label"], ["title", "title"], ["placeholder", "placeholder"]]) {
    document.querySelectorAll(`[data-text-${data}]`).forEach(element => {
      element.setAttribute(attribute, t(element.getAttribute(`data-text-${data}`)));
    });
  }
  document.querySelectorAll("[data-language]").forEach(button => {
    button.setAttribute("aria-pressed", String(button.dataset.language === language));
  });
}

document.querySelectorAll("[data-language]").forEach(button => {
  button.addEventListener("click", () => {
    language = button.dataset.language;
    localStorage.setItem(languageKey, language);
    applyTexts();
    // app.js draws the parts that depend on the game again.
    document.dispatchEvent(new Event("texts-changed"));
  });
});
applyTexts();
