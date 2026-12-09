const red = new Set([1, 3, 5, 7, 9, 12, 14, 16, 18, 19, 21, 23, 25, 27, 30, 32, 34, 36]);
let token = localStorage.getItem("roulette-token");
let currentTable = null;
let currentRound = null;
let phase = null;
let phaseEndsAtMs = null;
let bettingOpen = false;
let clockOffset = 0;
let revealedNumber = null;
const phaseLabel = status => ({
  "place-bets": "Place your bets",
  "last-bets": "Last bets",
  "rien-ne-va-plus": "Rien ne va plus",
  spinning: "Spinning",
  result: "Result",
  settled: "Settled"
})[status] || status;
const $ = id => document.getElementById(id);
const auth = () => token ? { Authorization: `Bearer ${token}` } : {};
const esc = value => String(value).replace(/[&<>"']/g, ch => ({
  "&": "&amp;", "<": "&lt;", ">": "&gt;", "\"": "&quot;", "'": "&#39;"
}[ch]));
const betLabel = bet => bet.startsWith("number:") ? bet.slice("number:".length) : bet;
const scoreCell = value => `<td class="num${Number(value) < 0 ? " neg" : ""}">${esc(value)}</td>`;
const betTone = label => {
  if (label === "even" || label === "odd") return "plain";
  if (label === "red" || label === "black") return label;
  const n = Number(label);
  if (n === 0) return "zero";
  return red.has(n) ? "red" : "black";
};
const betCell = bet => {
  const label = betLabel(bet);
  return `<td class="bet"><span class="pill ${betTone(label)}"><span>${esc(label)}</span></span></td>`;
};
const numberTone = number => betTone(String(number));
const resultCell = number =>
  `<td class="result"><span class="pill pill-num ${numberTone(number)}"><span>${esc(number)}</span></span></td>`;
const receiptIcon = `<svg viewBox="0 0 24 24" aria-hidden="true"><path fill="currentColor" d="M6 2h8l6 6v14a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2zm7 1.5V9h5.5L13 3.5zM8 12h8v1.5H8V12zm0 3.5h8V17H8v-1.5z"/></svg>`;

function showStatus(message, isError = false) {
  const status = $("status");
  status.textContent = message || "";
  status.dataset.error = isError ? "true" : "false";
}

function showNotice(message) {
  $("notice").textContent = message || "";
}

async function json(url, options = {}) {
  let response;
  try {
    response = await fetch(url, {
      ...options,
      headers: { "Content-Type": "application/json", ...auth(), ...options.headers }
    });
  } catch {
    throw new Error(`Cannot reach ${url}. Is Game.Api running, and are Identity/Wallet/Leaderboard up?`);
  }

  const body = response.status === 204 ? null : await response.json().catch(() => null);
  if (!response.ok) {
    throw new Error(body?.error || body?.title || `${response.status} ${response.statusText}`);
  }

  return body;
}

for (let n = 0; n <= 36; n++) {
  const label = document.createElement("label");
  label.className = n === 0 ? "zero" : red.has(n) ? "red" : "black";
  label.innerHTML = `<input type="radio" name="bet" form="bet-form" value="number:${n}">${n}`;
  $("number-grid").append(label);
}

$("login-form").addEventListener("submit", async event => {
  event.preventDefault();
  showStatus("Signing in…");
  try {
    const session = await json("/api/auth/login", {
      method: "POST",
      body: JSON.stringify({ username: $("username").value, password: $("password").value })
    });
    if (!session?.token) {
      throw new Error("Login response had no token. Check Identity.Api on port 5103.");
    }

    token = session.token;
    localStorage.setItem("roulette-token", token);
    await refreshMe();
    if (token) {
      showStatus("");
    }
  } catch (error) {
    token = null;
    localStorage.removeItem("roulette-token");
    await refreshMe();
    showStatus(error.message, true);
  }
});

$("logout").addEventListener("click", async () => {
  try {
    await fetch("/api/auth/logout", { method: "POST", headers: auth() });
  } catch {
    // Local logout still clears the session.
  }

  token = null;
  localStorage.removeItem("roulette-token");
  showStatus("Signed out.");
  await refreshMe();
});

$("topup").addEventListener("click", async () => {
  try {
    await json("/api/wallet/topup", { method: "POST" });
    await loadTable();
    showNotice("Topped up 50 points.");
  } catch (error) {
    showNotice(error.message);
  }
});

function renderPhase() {
  const el = $("round-status");
  if (!phase) {
    return;
  }

  el.classList.toggle("last-bets", phase === "last-bets");
  el.classList.toggle("spinning", phase === "spinning");
  el.classList.toggle("closed", phase === "rien-ne-va-plus" || phase === "spinning" || phase === "result");
  const remainMs = phaseEndsAtMs == null ? null : phaseEndsAtMs - (Date.now() + clockOffset);
  const remain = remainMs == null ? null : Math.max(0, Math.ceil(remainMs / 1000));
  const countdown = remain == null ? "" : ` · ${remain}s`;
  const result = phase === "result" && revealedNumber != null ? ` · ${revealedNumber}` : "";
  el.textContent = `${phaseLabel(phase)}${result}${countdown}`;
  const locked = !bettingOpen || (phase === "last-bets" && remainMs != null && remainMs <= 0);
  document.querySelectorAll("#number-grid input, .outside input, #bet-form input, #bet-form button")
    .forEach(control => {
      control.disabled = locked;
    });
}

$("bet-form").addEventListener("submit", async event => {
  event.preventDefault();
  try {
    const bet = new FormData(event.target).get("bet");
    await json(`/api/tables/${currentTable}/bets`, {
      method: "POST",
      body: JSON.stringify({
        clientRequestId: crypto.randomUUID(),
        bet,
        stake: Number($("stake").value)
      })
    });
    showNotice("Bet accepted.");
    await loadTable();
  } catch (error) {
    showNotice(error.message);
  }
});

async function refreshMe() {
  if (!token) {
    $("identity").textContent = "Spectating";
    $("logout").hidden = true;
    $("topup").hidden = true;
    $("login").hidden = false;
    $("history-section").hidden = true;
    return;
  }

  try {
    const me = await json("/api/me");
    $("identity").textContent = `${me.playerName} · ${me.balance} points`;
    $("logout").hidden = false;
    $("topup").hidden = false;
    $("login").hidden = true;
    $("history-section").hidden = false;
    await loadHistory();
  } catch (error) {
    token = null;
    localStorage.removeItem("roulette-token");
    $("identity").textContent = "Spectating";
    $("logout").hidden = true;
    $("topup").hidden = true;
    $("login").hidden = false;
    $("history-section").hidden = true;
    showStatus(
      `Session dropped: ${error.message}. Is Wallet.Api running on port 5104?`,
      true
    );
  }
}

async function loadLobby() {
  try {
    const tables = await json("/api/tables");
    $("tables").innerHTML = tables.map(table =>
      `<article class="card${table.tableId === currentTable ? " selected" : ""}"><h3>${table.name}</h3><p>${esc(phaseLabel(table.status))} · ${table.openBetCount} bets</p><p>Last: ${table.lastWinningNumber ?? "—"}</p><button data-table="${table.tableId}">Watch / join</button></article>`
    ).join("");
    document.querySelectorAll("[data-table]").forEach(button => {
      button.onclick = async () => {
        currentTable = button.dataset.table;
        $("table-prompt").hidden = true;
        $("table-view").hidden = false;
        showNotice("");
        await loadTable();
      };
    });
  } catch (error) {
    showStatus(error.message, true);
  }
}

async function loadTable() {
  if (!currentTable) {
    return;
  }

  try {
    const state = await json(`/api/tables/${currentTable}`);
    currentRound = state.currentRound.roundId;
    phase = state.phase;
    phaseEndsAtMs = state.phaseEndsAt ? new Date(state.phaseEndsAt).getTime() : null;
    bettingOpen = state.bettingOpen === true;
    clockOffset = new Date(state.serverNow).getTime() - Date.now();
    revealedNumber = state.phase === "result" ? state.currentRound.winningNumber : null;
    $("table-name").textContent = state.table.name;
    $("balance").textContent = state.balance == null ? "Spectator" : `Balance: ${state.balance}`;
    $("bet-form").hidden = state.balance == null;
    renderPhase();
    $("open-bets").innerHTML = state.ownOpenBets.map(bet =>
      `<li>${bet.bet} · ${bet.stake}</li>`
    ).join("") || "<li>None</li>";
    const last = state.phase === "result" && state.currentRound.winningNumber != null
      ? state.currentRound
      : state.lastRound;
    $("last-result").innerHTML = last
      ? `<div class="last-block"><div class="winning ${numberTone(last.winningNumber)}">${esc(last.winningNumber)}</div><table class="log-table"><thead><tr><th>Player</th><th class="bet">Bet</th><th class="num">Score</th></tr></thead><tbody>${last.bets.map(b =>
        `<tr><td>${esc(b.playerName)}</td>${betCell(b.bet)}${scoreCell(b.scoreDelta)}</tr>`
      ).join("")}</tbody></table></div>`
      : "No completed round yet.";
    await loadLobby();
    await loadLeaderboard();
  } catch (error) {
    showNotice(error.message);
  }
}

async function loadLeaderboard() {
  try {
    const rows = await json("/api/leaderboard");
    $("leaderboard").innerHTML = rows.length
      ? `<table class="log-table"><tbody>${rows.map((row, index) =>
        `<tr><td class="num">${index + 1}</td><td>${esc(row.playerName)}</td>${scoreCell(row.score)}</tr>`
      ).join("")}</tbody></table>`
      : "";
  } catch {
    $("leaderboard").innerHTML = "Leaderboard unavailable";
  }
}

async function loadHistory() {
  try {
    const rows = await json("/api/history");
    const body = rows.length
      ? rows.map(row =>
        `<tr><td>${esc(row.tableId)}</td>${betCell(row.bet)}${resultCell(row.winningNumber)}${scoreCell(row.scoreDelta)}<td><a class="receipt" href="/api/rounds/${esc(row.roundId)}/receipt" target="_blank" aria-label="Receipt">${receiptIcon}</a></td></tr>`
      ).join("")
      : `<tr><td colspan="5">No games yet.</td></tr>`;
    $("history").innerHTML = `<table class="log-table"><thead><tr><th>Table</th><th class="bet">Bet</th><th class="result">Result</th><th class="num">Score</th><th>Receipt</th></tr></thead><tbody>${body}</tbody></table>`;
  } catch {
    $("history").textContent = "History unavailable.";
  }
}

refreshMe();
loadLobby();
loadLeaderboard();
setInterval(() => {
  loadLobby();
  if (currentTable) {
    loadTable();
  }
}, 1000);
setInterval(renderPhase, 100);
