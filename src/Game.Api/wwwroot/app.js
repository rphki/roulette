const red = new Set([1,3,5,7,9,12,14,16,18,19,21,23,25,27,30,32,34,36]);
let token = localStorage.getItem("roulette-token");
let currentTable = null;
let currentRound = null;
const $ = id => document.getElementById(id);
const auth = () => token ? { Authorization: `Bearer ${token}` } : {};

async function json(url, options = {}) {
  const response = await fetch(url, { ...options, headers: { "Content-Type": "application/json", ...auth(), ...options.headers } });
  const body = response.status === 204 ? null : await response.json().catch(() => null);
  if (!response.ok) throw new Error(body?.error || `${response.status} ${response.statusText}`);
  return body;
}

for (let n = 0; n <= 36; n++) {
  const label = document.createElement("label");
  label.className = n === 0 ? "" : red.has(n) ? "red" : "black";
  label.innerHTML = `<input type="radio" name="bet" value="number:${n}">${n}`;
  $("number-grid").append(label);
}

$("login-form").addEventListener("submit", async event => {
  event.preventDefault();
  try {
    const session = await json("/api/auth/login", { method: "POST", body: JSON.stringify({ username: $("username").value, password: $("password").value }) });
    token = session.token;
    localStorage.setItem("roulette-token", token);
    await refreshMe();
  } catch (error) { $("notice").textContent = error.message; }
});

$("logout").addEventListener("click", async () => {
  await fetch("/api/auth/logout", { method: "POST", headers: auth() });
  token = null; localStorage.removeItem("roulette-token"); await refreshMe();
});

$("back").addEventListener("click", () => { currentTable = null; $("table-view").hidden = true; });
$("topup").addEventListener("click", async () => { await json("/api/wallet/topup", { method: "POST" }); await loadTable(); });
$("close-round").addEventListener("click", async () => {
  try {
    await json(`/api/tables/${currentTable}/close`, { method: "POST", body: JSON.stringify({ roundId: currentRound }) });
    await loadTable();
  } catch (error) { $("notice").textContent = error.message; }
});

$("bet-form").addEventListener("submit", async event => {
  event.preventDefault();
  try {
    const bet = new FormData(event.target).get("bet");
    await json(`/api/tables/${currentTable}/bets`, {
      method: "POST",
      body: JSON.stringify({ clientRequestId: crypto.randomUUID(), bet, stake: Number($("stake").value) })
    });
    $("notice").textContent = "Bet accepted.";
    await loadTable();
  } catch (error) { $("notice").textContent = error.message; }
});

async function refreshMe() {
  if (!token) {
    $("identity").textContent = "Spectating";
    $("logout").hidden = true; $("login").hidden = false; $("history-section").hidden = true;
    return;
  }
  try {
    const me = await json("/api/me");
    $("identity").textContent = `${me.playerName} · ${me.balance} points`;
    $("logout").hidden = false; $("login").hidden = true; $("history-section").hidden = false;
    await loadHistory();
  } catch { token = null; localStorage.removeItem("roulette-token"); await refreshMe(); }
}

async function loadLobby() {
  const tables = await json("/api/tables");
  $("tables").innerHTML = tables.map(table => `<article class="card"><h3>${table.name}</h3><p>${table.status} · ${table.openBetCount} bets</p><p>Last: ${table.lastWinningNumber ?? "—"}</p><button data-table="${table.tableId}">Watch / join</button></article>`).join("");
  document.querySelectorAll("[data-table]").forEach(button => button.onclick = async () => {
    currentTable = button.dataset.table; $("table-view").hidden = false; await loadTable();
  });
}

async function loadTable() {
  if (!currentTable) return;
  const state = await json(`/api/tables/${currentTable}`);
  currentRound = state.currentRound.roundId;
  $("table-name").textContent = state.table.name;
  $("round-status").textContent = `Round ${currentRound.slice(0, 8)} is ${state.currentRound.status}`;
  $("balance").textContent = state.balance == null ? "Spectator" : `Balance: ${state.balance}`;
  $("bet-form").hidden = state.balance == null;
  $("topup").hidden = state.balance == null;
  $("open-bets").innerHTML = state.ownOpenBets.map(bet => `<li>${bet.bet} · ${bet.stake}</li>`).join("") || "<li>None</li>";
  const last = state.lastRound;
  $("last-result").innerHTML = last ? `<strong>${last.winningNumber}</strong><ul>${last.bets.map(b => `<li>${b.playerName}: ${b.bet} (${b.scoreDelta >= 0 ? "+" : ""}${b.scoreDelta})</li>`).join("")}</ul>` : "No completed round yet.";
  await loadLobby(); await loadLeaderboard();
}

async function loadLeaderboard() {
  try {
    const rows = await json("/api/leaderboard");
    $("leaderboard").innerHTML = rows.map(row => `<li>${row.playerName}: ${row.score}</li>`).join("");
  } catch { $("leaderboard").innerHTML = "<li>Leaderboard unavailable</li>"; }
}

async function loadHistory() {
  try {
    const rows = await json("/api/history");
    $("history").innerHTML = rows.map(row => `<p>${row.tableId} · ${row.bet} ${row.stake} · result ${row.winningNumber} · score ${row.scoreDelta} · <a href="/api/rounds/${row.roundId}/receipt" target="_blank">receipt</a></p>`).join("") || "No games yet.";
  } catch { $("history").textContent = "History unavailable."; }
}

refreshMe(); loadLobby(); loadLeaderboard();
setInterval(() => { loadLobby(); if (currentTable) loadTable(); }, 3000);
