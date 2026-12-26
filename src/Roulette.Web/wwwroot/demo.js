// Starts the C# game in this tab and gives app.js a replacement for the server.
import { dotnet } from "./_framework/dotnet.js";

const nameKey = "roulette-demo-name";
const tokenKey = "roulette-token";
const status = document.getElementById("status");

try {
  const { getAssemblyExports, getConfig } = await dotnet.create();
  const { DemoHost } = await getAssemblyExports(getConfig().mainAssemblyName);

  const send = async (url, { method = "GET", headers = {}, body = null } = {}) => {
    const [code, json] = DemoHost.Send(method, url, headers.Authorization ?? null, body);
    const response = new Response(json || null, { status: Number(code) });
    if (url === "/api/auth/login" && response.ok) {
      localStorage.setItem(nameKey, JSON.parse(json).playerName);
    }

    return response;
  };

  // The game starts new on every load, so sign in again under the remembered name.
  localStorage.removeItem(tokenKey);
  const name = localStorage.getItem(nameKey);
  if (name) {
    document.getElementById("username").value = name;
    const login = await send("/api/auth/login", {
      method: "POST",
      body: JSON.stringify({ username: name })
    });
    if (login.ok) {
      localStorage.setItem(tokenKey, (await login.json()).token);
    }
  }

  window.rouletteDemo = { send };
  const script = document.createElement("script");
  script.src = "app.js";
  script.onload = () => {
    delete status.dataset.text;
    status.textContent = "";
  };
  document.body.append(script);
} catch (error) {
  console.error(error);
  status.dataset.error = "true";
  status.dataset.text = "demo.start-failed";
  status.textContent = t("demo.start-failed");
}
