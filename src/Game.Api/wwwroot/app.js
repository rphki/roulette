const red = new Set([1, 3, 5, 7, 9, 12, 14, 16, 18, 19, 21, 23, 25, 27, 30, 32, 34, 36]);
// Set by the browser demo (src/Roulette.Web), which answers the same requests without a server.
const demo = window.rouletteDemo ?? null;
const send = demo ? demo.send : (url, options) => fetch(url, options);
let token = localStorage.getItem("roulette-token");
let currentTable = null;
let currentRound = null;
let phase = null;
let phaseEndsAtMs = null;
let bettingOpen = false;
let clockOffset = 0;
let revealedNumber = null;
let spinningSeconds = 8;
let wheelNumber = null;
let lobbyHtml = null;
let lobbyRounds = null;
const phases = ["place-bets", "last-bets", "rien-ne-va-plus", "spinning", "result", "settled"];
const phaseLabel = status => phases.includes(status) ? t(`phase.${status}`) : status;
const $ = id => document.getElementById(id);
const auth = () => token ? { Authorization: `Bearer ${token}` } : {};
const esc = value => String(value).replace(/[&<>"']/g, ch => ({
  "&": "&amp;", "<": "&lt;", ">": "&gt;", "\"": "&quot;", "'": "&#39;"
}[ch]));
// Hidden texts of all phases keep the width of a lobby card constant.
const phaseGhosts = () => phases
  .map(status => `<span>${esc(t("lobby.phase", { phase: phaseLabel(status), count: "00" }))}</span>`)
  .join("");
const tableName = ({ tableId, name }) => hasText(`table.${tableId}`) ? t(`table.${tableId}`) : name;
const betValue = bet => bet.startsWith("number:") ? bet.slice("number:".length) : bet;
const betLabel = value => hasText(`bet.${value}`) ? t(`bet.${value}`) : value;
// The player ID tells who is a computer player. The name does not: a visitor may use any name.
const npcStyles = [
  { prefix: "npc-cautious-", symbol: "🐢", text: "npc.cautious" },
  { prefix: "npc-bold-", symbol: "🔥", text: "npc.bold" }
];
const playerCell = ({ playerId, playerName }) => {
  const style = npcStyles.find(({ prefix }) => playerId?.startsWith(prefix));
  const symbol = style
    ? `<span class="npc" role="img" aria-label="${esc(t(style.text))}" title="${esc(t(style.text))}">${style.symbol}</span> `
    : "";
  return `<td>${symbol}${esc(playerName)}</td>`;
};
const scoreCell = value => `<td class="num${Number(value) < 0 ? " neg" : ""}">${esc(value)}</td>`;
const betTone = value => {
  if (value === "even" || value === "odd") return "plain";
  if (value === "red" || value === "black") return value;
  const n = Number(value);
  if (n === 0) return "zero";
  return red.has(n) ? "red" : "black";
};
const betCell = bet => {
  const value = betValue(bet);
  return `<td class="bet"><span class="pill ${betTone(value)}"><span>${esc(betLabel(value))}</span></span></td>`;
};
const numberTone = number => betTone(String(number));
const resultCell = number =>
  `<td class="result"><span class="pill pill-num ${numberTone(number)}"><span>${esc(number)}</span></span></td>`;
const receiptIcon = `<svg viewBox="0 0 24 24" aria-hidden="true"><path fill="currentColor" d="M6 2h8l6 6v14a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2zm7 1.5V9h5.5L13 3.5zM8 12h8v1.5H8V12zm0 3.5h8V17H8v-1.5z"/></svg>`;
const receiptCell = roundId => demo
  ? ""
  : `<td><button type="button" class="receipt" data-receipt="${esc(roundId)}" aria-label="${esc(t("column.receipt"))}">${receiptIcon}</button></td>`;
const wheelOrder = [0, 32, 15, 19, 4, 21, 2, 25, 17, 34, 6, 27, 13, 36, 11, 30, 8, 23, 10, 5, 24, 16, 33, 1, 20, 14, 31, 9, 22, 18, 29, 7, 28, 12, 35, 3, 26];
const pocketSpan = 360 / wheelOrder.length;
const rotorTurns = 3;
const ballTurns = 5;
const svgNs = "http://www.w3.org/2000/svg";
const wheelRoot = $("wheel");
const wheelRotor = document.createElementNS(svgNs, "g");
const wheelBall = document.createElementNS(svgNs, "g");

function polar(cx, cy, radius, deg) {
  const rad = (deg - 90) * Math.PI / 180;
  return [cx + radius * Math.cos(rad), cy + radius * Math.sin(rad)];
}

function wedgePath(cx, cy, radius, start, end) {
  const [x0, y0] = polar(cx, cy, radius, start);
  const [x1, y1] = polar(cx, cy, radius, end);
  return `M ${cx} ${cy} L ${x0} ${y0} A ${radius} ${radius} 0 0 1 ${x1} ${y1} Z`;
}

function buildWheel() {
  const svg = document.createElementNS(svgNs, "svg");
  svg.setAttribute("viewBox", "0 0 100 100");
  const rim = document.createElementNS(svgNs, "circle");
  rim.setAttribute("cx", "50");
  rim.setAttribute("cy", "50");
  rim.setAttribute("r", "49");
  rim.setAttribute("fill", "#8a6a32");
  const bowl = document.createElementNS(svgNs, "circle");
  bowl.setAttribute("cx", "50");
  bowl.setAttribute("cy", "50");
  bowl.setAttribute("r", "46");
  bowl.setAttribute("fill", "#07140e");
  svg.append(rim, bowl, wheelRotor);
  wheelOrder.forEach((number, index) => {
    const start = index * pocketSpan;
    const mid = start + pocketSpan / 2;
    const path = document.createElementNS(svgNs, "path");
    path.setAttribute("d", wedgePath(50, 50, 36, start, start + pocketSpan));
    path.setAttribute("fill", number === 0 ? "#1fa85a" : red.has(number) ? "#8d2929" : "#111");
    path.setAttribute("stroke", "#24180c");
    path.setAttribute("stroke-width", "0.35");
    path.dataset.number = String(number);
    const holder = document.createElementNS(svgNs, "g");
    holder.setAttribute("transform", `rotate(${mid} 50 50)`);
    const label = document.createElementNS(svgNs, "text");
    label.setAttribute("x", "50");
    label.setAttribute("y", "18.5");
    label.setAttribute("text-anchor", "middle");
    label.setAttribute("dominant-baseline", "middle");
    label.setAttribute("fill", "#f4f7f2");
    label.setAttribute("font-size", "3.5");
    label.setAttribute("font-weight", "700");
    label.setAttribute("transform", `rotate(${-mid} 50 18.5)`);
    label.textContent = String(number);
    holder.append(label);
    wheelRotor.append(path, holder);
  });
  const track = document.createElementNS(svgNs, "circle");
  track.setAttribute("cx", "50");
  track.setAttribute("cy", "50");
  track.setAttribute("r", "41.5");
  track.setAttribute("fill", "none");
  track.setAttribute("stroke", "#0a0a0a");
  track.setAttribute("stroke-width", "5");
  const hub = document.createElementNS(svgNs, "circle");
  hub.setAttribute("cx", "50");
  hub.setAttribute("cy", "50");
  hub.setAttribute("r", "7");
  hub.setAttribute("fill", "#c6a15a");
  const ball = document.createElementNS(svgNs, "circle");
  ball.setAttribute("cx", "50");
  ball.setAttribute("cy", "8.5");
  ball.setAttribute("r", "2.15");
  ball.setAttribute("fill", "#f7f4ee");
  ball.dataset.ball = "true";
  wheelBall.append(ball);
  svg.append(track, hub, wheelBall);
  wheelRoot.replaceChildren(svg);
}

function pocketCenter(number) {
  const index = wheelOrder.indexOf(Number(number));
  return (index < 0 ? 0 : index + 0.5) * pocketSpan;
}

function easeOutCubic(t) {
  return 1 - (1 - t) ** 3;
}

function spinProgress() {
  if (phase === "result" && wheelNumber != null) {
    return 1;
  }

  if (phase !== "spinning" || phaseEndsAtMs == null) {
    return null;
  }

  const duration = spinningSeconds * 1000;
  const start = phaseEndsAtMs - duration;
  const now = Date.now() + clockOffset;
  return Math.min(1, Math.max(0, (now - start) / duration));
}

function wheelPose(t) {
  const rotor = t * rotorTurns * 360;
  if (wheelNumber == null) {
    return { rotor, ballAngle: -ballTurns * 360 * easeOutCubic(t), radius: 41.5 };
  }

  const center = pocketCenter(wheelNumber);
  const target = rotorTurns * 360 + center;
  const dropStart = 0.48;
  let radius = 41.5;
  if (t > dropStart) {
    const u = (t - dropStart) / (1 - dropStart);
    const eased = u * u * (3 - 2 * u);
    radius = 41.5 + (27 - 41.5) * eased;
  }

  return {
    rotor,
    ballAngle: target + ballTurns * 360 * (1 - easeOutCubic(t)),
    radius
  };
}

function renderWheel() {
  const t = spinProgress();
  const ball = wheelBall.querySelector("[data-ball]");
  if (t == null) {
    wheelRotor.setAttribute("transform", "rotate(0 50 50)");
    wheelBall.setAttribute("transform", "rotate(180 50 50)");
    ball.setAttribute("cy", "8.5");
    wheelRotor.querySelectorAll("path").forEach(path => path.classList.remove("landed"));
    return;
  }

  const pose = wheelPose(t);
  wheelRotor.setAttribute("transform", `rotate(${pose.rotor} 50 50)`);
  wheelBall.setAttribute("transform", `rotate(${pose.ballAngle} 50 50)`);
  ball.setAttribute("cy", String(50 - pose.radius));
  wheelRotor.querySelectorAll("path").forEach(path => {
    path.classList.toggle(
      "landed",
      t === 1 && wheelNumber != null && Number(path.dataset.number) === Number(wheelNumber)
    );
  });
}

function wheelLabel() {
  if (wheelNumber == null || (phase !== "spinning" && phase !== "result")) {
    return t("wheel.idle");
  }

  return phase === "result" ? t("wheel.stopped", { number: wheelNumber }) : t("wheel.spinning");
}

buildWheel();
requestAnimationFrame(function frame() {
  renderWheel();
  requestAnimationFrame(frame);
});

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
    response = await send(url, {
      ...options,
      headers: { "Content-Type": "application/json", ...auth(), ...options.headers }
    });
  } catch {
    throw new Error(t("error.unreachable", { url }));
  }

  const body = response.status === 204 ? null : await response.json().catch(() => null);
  if (!response.ok) {
    if (body?.code && hasText(`error.${body.code}`)) {
      throw new Error(t(`error.${body.code}`));
    }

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

// Points won per point staked, as in BettingRules.Payout.
const numberPayout = 35;
const outsidePayout = 1;
// Each stack: x and y of its lowest coin, number of coins. Later stacks stand in front.
const piles = [
  { stake: 1, stacks: [[23, 33, 1]] },
  { stake: 2, stacks: [[23, 33, 2]] },
  { stake: 5, stacks: [[14, 31, 3], [32, 34, 2]] },
  { stake: 10, stacks: [[23, 27, 5], [11, 34, 3], [35, 34, 2]] }
];
const stackShifts = [0, 1, -.8, .6, -.4];

function coinDrawing(x, y) {
  return `<path d="M${x - 9} ${y}v4a9 4 0 0 0 18 0v-4z" fill="#b9811f" stroke="#6b4508" stroke-width=".8"/>`
    + `<ellipse cx="${x}" cy="${y}" rx="9" ry="4" fill="#f6cc5c" stroke="#6b4508" stroke-width=".8"/>`
    + `<ellipse cx="${x}" cy="${y}" rx="5.5" ry="2.2" fill="none" stroke="#b9811f" stroke-width=".8"/>`;
}

function pileDrawing(stacks) {
  const coins = stacks.flatMap(([x, y, count]) =>
    stackShifts.slice(0, count).map((shift, level) => coinDrawing(x + shift, y - level * 4.6)));
  // All piles have the same scale, so a coin is the same size everywhere.
  return `<svg viewBox="0 0 46 43" aria-hidden="true">${coins.join("")}</svg>`;
}

$("piles").innerHTML = piles.map(({ stake, stacks }, index) =>
  `<label><input type="radio" name="stake" value="${stake}"${index === 0 ? " checked" : ""}>${pileDrawing(stacks)}<span aria-hidden="true">${stake}</span></label>`
).join("");

// Shows the selected stake on the selected field. It is not a placed bet.
const fieldCoin = document.createElement("span");
fieldCoin.className = "field-coin";
fieldCoin.setAttribute("aria-hidden", "true");

const pointsLabel = count => count === 1 ? t("bet.coin") : t("bet.coins", { count });

function renderBetChoice() {
  const field = document.querySelector("[name=bet]:checked");
  const stake = Number(document.querySelector("[name=stake]:checked").value);
  const value = betValue(field.value);
  const outside = hasText(`field.${value}`);
  $("place-bet").textContent = t("bet.submit", { stake, field: outside ? t(`field.${value}`) : value });
  $("bet-win").textContent = t("bet.win", {
    points: pointsLabel(stake * (outside ? outsidePayout : numberPayout))
  });
  fieldCoin.textContent = stake;
  field.closest("label").append(fieldCoin);
  document.querySelectorAll("[name=stake]").forEach(input => {
    input.setAttribute("aria-label", pointsLabel(Number(input.value)));
  });
}

document.querySelectorAll("[name=bet], [name=stake]").forEach(input => {
  input.addEventListener("change", renderBetChoice);
});

$("login-form").addEventListener("submit", async event => {
  event.preventDefault();
  showStatus(t("login.signing-in"));
  try {
    const session = await json("/api/auth/login", {
      method: "POST",
      body: JSON.stringify({ username: $("username").value, password: $("password")?.value })
    });
    if (!session?.token) {
      throw new Error(t("login.no-token"));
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
    await send("/api/auth/logout", { method: "POST", headers: auth() });
  } catch {
    // Local logout still clears the session.
  }

  token = null;
  localStorage.removeItem("roulette-token");
  showStatus(demo ? "" : t("login.signed-out"));
  await refreshMe();
  if (demo) {
    $("username").focus();
  }
});

$("topup").addEventListener("click", async () => {
  try {
    await json("/api/wallet/topup", { method: "POST" });
    await refreshMe();
    await loadTable();
    showNotice(t("player.topped-up"));
  } catch (error) {
    showNotice(error.message);
  }
});

function renderPhase() {
  const el = $("round-status");
  const clock = $("round-clock");
  if (!phase) {
    el.textContent = "";
    clock.textContent = "";
    return;
  }

  el.classList.toggle("last-bets", phase === "last-bets");
  el.classList.toggle("spinning", phase === "spinning");
  el.classList.toggle("closed", phase === "rien-ne-va-plus" || phase === "spinning" || phase === "result");
  const remainMs = phaseEndsAtMs == null ? null : phaseEndsAtMs - (Date.now() + clockOffset);
  const remain = remainMs == null ? null : Math.max(0, Math.ceil(remainMs / 1000));
  const result = phase === "result" && revealedNumber != null ? ` · ${revealedNumber}` : "";
  el.textContent = `${phaseLabel(phase)}${result}`;
  clock.textContent = remain == null ? "" : `${remain}s`;
  wheelRoot.setAttribute("aria-label", wheelLabel());
  renderWheel();
  const locked = !bettingOpen || (phase === "last-bets" && remainMs != null && remainMs <= 0);
  document.querySelectorAll("#number-grid input, .outside input, #bet-form input, #bet-form button")
    .forEach(control => {
      control.disabled = locked;
    });
  fieldCoin.hidden = locked || $("bet-form").hidden;
}

$("bet-form").addEventListener("submit", async event => {
  event.preventDefault();
  try {
    const choice = new FormData(event.target);
    await json(`/api/tables/${currentTable}/bets`, {
      method: "POST",
      body: JSON.stringify({
        clientRequestId: crypto.randomUUID(),
        bet: choice.get("bet"),
        stake: Number(choice.get("stake"))
      })
    });
    showNotice(t("bet.accepted"));
    await loadTable();
  } catch (error) {
    showNotice(error.message);
  }
});

const emptyOpenBets = `<tr><td class="placeholder" colspan="2"> - </td></tr>`;

function renderOpenBets(bets) {
  $("open-bets").innerHTML = bets.length
    ? bets.map(bet => `<tr>${betCell(bet.bet)}<td class="num">${esc(bet.stake)}</td></tr>`).join("")
    : emptyOpenBets;
}

// Only the demo page has this section.
function renderTableBets(bets) {
  const section = $("table-bets");
  if (!section) {
    return;
  }

  section.innerHTML = bets.length
    ? `<table class="log-table"><thead><tr><th>${esc(t("column.player"))}</th><th class="bet">${esc(t("column.bet"))}</th><th class="num">${esc(t("column.stake"))}</th></tr></thead><tbody>${bets.map(bet =>
      `<tr>${playerCell(bet)}${betCell(bet.bet)}<td class="num">${esc(bet.stake)}</td></tr>`
    ).join("")}</tbody></table>`
    : esc(t("log.no-bets"));
}

function showPlayer(name, balance) {
  $("player").hidden = false;
  $("player-name").textContent = name;
  $("player-points").textContent = t("player.points", { balance });
  if (!$("open-bets").children.length) {
    renderOpenBets([]);
  }
  $("logout").hidden = false;
  $("login").hidden = true;
  $("history-section").hidden = false;
}

function hidePlayer() {
  $("player").hidden = true;
  $("player-name").textContent = "";
  $("player-points").textContent = "";
  $("open-bets").innerHTML = "";
  $("logout").hidden = true;
  $("login").hidden = false;
  $("history-section").hidden = true;
}

async function refreshMe() {
  if (!token) {
    hidePlayer();
    return;
  }

  try {
    const me = await json("/api/me");
    showPlayer(me.playerName, me.balance);
    await loadHistory();
  } catch (error) {
    token = null;
    localStorage.removeItem("roulette-token");
    hidePlayer();
    showStatus(
      t("login.dropped", { reason: error.message }),
      true
    );
  }
}

async function loadLobby() {
  try {
    const tables = await json("/api/tables");
    // A new result or a new round at any table can settle a bet.
    const rounds = tables.map(({ roundId, status }) => `${roundId} ${status === "result"}`).join();
    if (token && lobbyRounds !== null && rounds !== lobbyRounds) {
      loadHistory();
    }
    lobbyRounds = rounds;

    const ghosts = phaseGhosts();
    const html = tables.map(table =>
      `<article class="card${table.tableId === currentTable ? " selected" : ""}"><div class="heading"><h3>${esc(tableName(table))}</h3>${helpButton(table.tableId)}</div><p class="card-phase"><span>${esc(t("lobby.phase", { phase: phaseLabel(table.status), count: table.openBetCount }))}</span>${ghosts}</p><p>${esc(t("lobby.last", { number: table.lastWinningNumber ?? "—" }))}</p><button data-table="${table.tableId}">${esc(t("lobby.join"))}</button></article>`
    ).join("");
    // Drawing an unchanged lobby again would take the focus away from its buttons.
    if (html === lobbyHtml) {
      return;
    }

    lobbyHtml = html;
    const focused = $("tables").contains(document.activeElement) ? document.activeElement.dataset : null;
    $("tables").innerHTML = html;
    if (focused) {
      const button = focused.help ? `[data-help="${focused.help}"]` : `[data-table="${focused.table}"]`;
      $("tables").querySelector(button)?.focus();
    }
    document.querySelectorAll("[data-table]").forEach(button => {
      button.onclick = () => openTable(button.dataset.table);
    });
  } catch (error) {
    showStatus(error.message, true);
  }
}

async function openTable(tableId) {
  currentTable = tableId;
  $("table-prompt").hidden = true;
  $("table-view").classList.remove("is-placeholder");
  $("table-view").inert = false;
  showNotice("");
  await loadTable();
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
    spinningSeconds = Number(state.spinningSeconds) > 0 ? Number(state.spinningSeconds) : 8;
    wheelNumber = state.phase === "spinning" || state.phase === "result"
      ? state.currentRound.winningNumber
      : null;
    revealedNumber = state.phase === "result" ? state.currentRound.winningNumber : null;
    $("table-name").textContent = tableName(state.table);
    $("bet-form").hidden = state.balance == null;
    if (state.balance != null) {
      $("player-points").textContent = t("player.points", { balance: state.balance });
    }
    renderPhase();
    renderOpenBets(state.ownOpenBets || []);
    renderTableBets(state.currentRound.bets);
    const last = state.phase === "result" && state.currentRound.winningNumber != null
      ? state.currentRound
      : state.lastRound;
    $("last-result").innerHTML = last
      ? `<div class="last-block"><div class="winning ${numberTone(last.winningNumber)}">${esc(last.winningNumber)}</div><table class="log-table"><thead><tr><th>${esc(t("column.player"))}</th><th class="bet">${esc(t("column.bet"))}</th><th class="num">${esc(t("column.score"))}</th></tr></thead><tbody>${last.bets.map(b =>
        `<tr>${playerCell(b)}${betCell(b.bet)}${scoreCell(b.scoreDelta)}</tr>`
      ).join("")}</tbody></table></div>`
      : esc(t("log.no-result"));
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
        `<tr><td class="num">${index + 1}</td>${playerCell(row)}${scoreCell(row.score)}</tr>`
      ).join("")}</tbody></table>`
      : "";
  } catch {
    $("leaderboard").textContent = t("leaderboard.unavailable");
  }
}

async function loadHistory() {
  try {
    const rows = await json("/api/history");
    const body = rows.length
      ? rows.map(row =>
        `<tr><td>${esc(row.tableId)}</td>${betCell(row.bet)}${resultCell(row.winningNumber)}${scoreCell(row.scoreDelta)}${receiptCell(row.roundId)}</tr>`
      ).join("")
      : `<tr><td colspan="5">${esc(t("log.no-games"))}</td></tr>`;
    $("history").innerHTML = `<table class="log-table"><thead><tr><th>${esc(t("column.table"))}</th><th class="bet">${esc(t("column.bet"))}</th><th class="result">${esc(t("column.result"))}</th><th class="num">${esc(t("column.score"))}</th>${demo ? "" : `<th>${esc(t("column.receipt"))}</th>`}</tr></thead><tbody>${body}</tbody></table>`;
  } catch {
    $("history").textContent = t("log.history-unavailable");
  }
}

// The demo has its own text where it differs.
const helpKey = area => demo && hasText(`help.${area}-demo`) ? `help.${area}-demo` : `help.${area}`;
const helpLabel = area => t("help.label", { area: t(`help.title.${area}`) });
const helpButton = area => hasText(helpKey(area))
  ? `<button type="button" class="help" data-help="${esc(area)}" aria-label="${esc(helpLabel(area))}">?</button>`
  : "";
const dialog = document.createElement("dialog");
dialog.className = "info-dialog";
dialog.setAttribute("aria-labelledby", "dialog-title");
dialog.innerHTML = `<div><h2 id="dialog-title"></h2><div id="dialog-content"></div><button type="button" id="dialog-close"></button></div>`;
document.body.append(dialog);
let dialogOpener = null;

// The page may draw the opener again while the dialog is open, so it is kept as a selector.
function openDialog(title, opener) {
  closeHelp();
  dialogOpener = opener;
  $("dialog-title").textContent = title;
  $("dialog-close").textContent = t("dialog.close");
  dialog.showModal();
}

// The help is a tooltip at the question mark. It shows as long as the mouse or the focus is there.
// The demo also has one at the form for the name.
const tip = document.createElement("div");
tip.id = "tip";
tip.className = "tip";
tip.setAttribute("role", "tooltip");
tip.popover = "manual";
document.body.append(tip);
let tipArea = null;

function openHelp(target) {
  const area = target.dataset.help;
  if (tipArea === area) {
    return;
  }

  closeHelp();
  tipArea = area;
  const title = document.createElement("strong");
  title.textContent = t(`help.title.${area}`);
  tip.replaceChildren(title, ...t(helpKey(area)).split("\n").map(text => {
    const paragraph = document.createElement("p");
    paragraph.textContent = text;
    return paragraph;
  }));
  (target.querySelector("input") ?? target).setAttribute("aria-describedby", tip.id);
  tip.showPopover();
  placeHelp(target);
}

function placeHelp(target) {
  const gap = 8;
  const box = target.getBoundingClientRect();
  const clamp = (value, size, space) => Math.max(gap, Math.min(value, space - size - gap));
  const below = box.top + box.bottom < innerHeight;
  tip.style.left = `${clamp((box.left + box.right - tip.offsetWidth) / 2, tip.offsetWidth, document.documentElement.clientWidth)}px`;
  tip.style.top = `${clamp(below ? box.bottom + gap : box.top - tip.offsetHeight - gap, tip.offsetHeight, innerHeight)}px`;
}

function closeHelp() {
  if (tipArea === null) {
    return;
  }

  document.querySelector(`[aria-describedby="${tip.id}"]`)?.removeAttribute("aria-describedby");
  tipArea = null;
  tip.hidePopover();
}

// While someone types the name, its help stays, wherever the mouse is.
const typing = () => document.activeElement?.closest("form[data-help]");

// On the document, because the page draws some question marks again and again.
document.addEventListener("pointerover", event => {
  if (event.pointerType === "touch") {
    return;
  }

  const target = event.target.closest("[data-help]") ?? typing();
  if (target) {
    openHelp(target);
  } else {
    closeHelp();
  }
});
document.documentElement.addEventListener("pointerleave", event => {
  if (event.pointerType !== "touch" && !typing()) {
    closeHelp();
  }
});
document.addEventListener("focusin", event => {
  const target = event.target.closest("[data-help]");
  if (target && event.target.matches(":focus-visible")) {
    openHelp(target);
  }
});
document.addEventListener("focusout", closeHelp);
document.addEventListener("scroll", () => {
  const form = typing();
  if (form && tipArea === form.dataset.help) {
    placeHelp(form); // the keyboard of a phone scrolls the page
  } else {
    closeHelp();
  }
}, true);
document.addEventListener("keydown", event => {
  if (event.key === "Escape") {
    closeHelp();
  }
});

const ledgerLabel = type => hasText(`ledger.${type}`) ? t(`ledger.${type}`) : type;
const dateTime = value => value ? new Date(value).toLocaleString(language) : "—";

// The route needs the token, so a plain link cannot open the receipt.
async function openReceipt(roundId) {
  try {
    const receipt = await json(`/api/rounds/${encodeURIComponent(roundId)}/receipt`);
    const facts = [
      ["column.table", tableName({ tableId: receipt.tableId, name: receipt.tableId })],
      ["receipt.round", receipt.roundId],
      ["receipt.opened", dateTime(receipt.openedAt)],
      ["receipt.closed", dateTime(receipt.closedAt)],
      ["receipt.number", receipt.winningNumber ?? "—"],
      ["receipt.rules", receipt.rulesVersion]
    ];
    $("dialog-content").innerHTML = `<dl class="facts">${facts.map(([key, value]) =>
      `<dt>${esc(t(key))}</dt><dd>${esc(value)}</dd>`
    ).join("")}</dl><h3>${esc(t("receipt.bets"))}</h3><table class="log-table"><thead><tr><th>${esc(t("receipt.accepted"))}</th><th class="bet">${esc(t("column.bet"))}</th><th class="num">${esc(t("column.stake"))}</th><th class="num">${esc(t("column.score"))}</th></tr></thead><tbody>${receipt.bets.map(bet =>
      `<tr><td>${esc(dateTime(bet.acceptedAt))}</td>${betCell(bet.bet)}<td class="num">${esc(bet.stake)}</td>${scoreCell(bet.scoreDelta ?? "—")}</tr>`
    ).join("")}</tbody></table><h3>${esc(t("receipt.ledger"))}</h3><table class="log-table"><thead><tr><th>${esc(t("receipt.time"))}</th><th>${esc(t("receipt.type"))}</th><th class="num">${esc(t("receipt.amount"))}</th></tr></thead><tbody>${receipt.ledgerEntries.map(entry =>
      `<tr><td>${esc(dateTime(entry.createdAt))}</td><td>${esc(ledgerLabel(entry.type))}</td>${scoreCell(entry.amount)}</tr>`
    ).join("")}</tbody></table>`;
    openDialog(t("receipt.title"), `[data-receipt="${CSS.escape(roundId)}"]`);
  } catch (error) {
    showNotice(error.message);
  }
}

document.addEventListener("click", event => {
  // Touch screens have no mouse to hover: a tap opens the help, the next one closes it.
  const target = event.target.closest("[data-help]");
  if (target && (target === typing() || !(event.pointerType === "touch" && tipArea === target.dataset.help))) {
    openHelp(target);
  } else {
    closeHelp();
  }

  const receipt = event.target.closest("[data-receipt]");
  if (receipt) {
    openReceipt(receipt.dataset.receipt);
  }
});
$("dialog-close").addEventListener("click", () => dialog.close());
// The inner element covers the whole dialog, so a click on the dialog itself is outside.
dialog.addEventListener("click", event => {
  if (event.target === dialog) {
    dialog.close();
  }
});
dialog.addEventListener("close", () => {
  document.querySelector(dialogOpener)?.focus();
});

function renderHelpLabels() {
  document.querySelectorAll("button[data-help]").forEach(button => {
    button.setAttribute("aria-label", helpLabel(button.dataset.help));
  });
}

function renderLegend() {
  $("npc-legend").innerHTML = npcStyles
    .map(({ symbol, text }) => `<span>${symbol} ${esc(t(text))}</span>`)
    .join("");
}

function refreshAll() {
  renderLegend();
  renderHelpLabels();
  renderBetChoice();
  refreshMe();
  loadLobby();
  loadLeaderboard();
}

document.addEventListener("texts-changed", () => {
  closeHelp();
  showStatus("");
  showNotice("");
  refreshAll();
  loadTable();
});

refreshAll();
if (demo) {
  openTable("classic");
}

setInterval(() => {
  loadLobby();
  if (currentTable) {
    loadTable();
  }
}, 1000);
setInterval(renderPhase, 100);
