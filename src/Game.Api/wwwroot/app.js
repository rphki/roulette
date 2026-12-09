const red = new Set([1, 3, 5, 7, 9, 12, 14, 16, 18, 19, 21, 23, 25, 27, 30, 32, 34, 36]);
let token = localStorage.getItem("roulette-token");
let currentTable = null;
let currentRound = null;
const $ = id => document.getElementById(id);
const auth = () => token ? { Authorization: `Bearer ${token}` } : {};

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

$("close-round").addEventListener("click", async () => {
  try {
    await json(`/api/tables/${currentTable}/close`, {
      method: "POST",
      body: JSON.stringify({ roundId: currentRound })
    });
    showNotice("Round closed.");
    await loadTable();
  } catch (error) {
    showNotice(error.message);
  }
});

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
      `<article class="card${table.tableId === currentTable ? " selected" : ""}"><h3>${table.name}</h3><p>${table.status} · ${table.openBetCount} bets</p><p>Last: ${table.lastWinningNumber ?? "—"}</p><button data-table="${table.tableId}">Watch / join</button></article>`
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
    $("table-name").textContent = state.table.name;
    $("round-status").textContent = `Round ${currentRound.slice(0, 8)} is ${state.currentRound.status}`;
    $("balance").textContent = state.balance == null ? "Spectator" : `Balance: ${state.balance}`;
    $("bet-form").hidden = state.balance == null;
    $("open-bets").innerHTML = state.ownOpenBets.map(bet =>
      `<li>${bet.bet} · ${bet.stake}</li>`
    ).join("") || "<li>None</li>";
    const last = state.lastRound;
    $("last-result").innerHTML = last
      ? `<strong>${last.winningNumber}</strong><ul>${last.bets.map(b =>
        `<li>${b.playerName}: ${b.bet} (${b.scoreDelta >= 0 ? "+" : ""}${b.scoreDelta})</li>`
      ).join("")}</ul>`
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
    $("leaderboard").innerHTML = rows.map(row =>
      `<li>${row.playerName}: ${row.score}</li>`
    ).join("");
  } catch {
    $("leaderboard").innerHTML = "<li>Leaderboard unavailable</li>";
  }
}

async function loadHistory() {
  try {
    const rows = await json("/api/history");
    $("history").innerHTML = rows.map(row =>
      `<p>${row.tableId} · ${row.bet} ${row.stake} · result ${row.winningNumber} · score ${row.scoreDelta} · <a href="/api/rounds/${row.roundId}/receipt" target="_blank">receipt</a></p>`
    ).join("") || "No games yet.";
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
}, 3000);
