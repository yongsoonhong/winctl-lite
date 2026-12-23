// Measures the published server over stdio: node tests/bench/bench.mjs [path to exe]
// Opens one small window of its own and sends F24 to it.
import { spawn } from "node:child_process";
import { createInterface } from "node:readline";

const exe = process.argv[2] ?? "publish/winctl-lite.exe";
const now = () => performance.now();
const stats = (xs) => {
  const s = [...xs].sort((a, b) => a - b);
  return `median ${s[s.length >> 1].toFixed(1)} ms, max ${s.at(-1).toFixed(1)} ms (n=${s.length})`;
};

async function start() {
  const began = now();
  const child = spawn(exe, { stdio: ["pipe", "pipe", "ignore"] });
  const waiting = new Map();
  createInterface({ input: child.stdout }).on("line", (line) => {
    const message = JSON.parse(line);
    waiting.get(message.id)?.(message);
  });
  let id = 0;
  const send = (message) => child.stdin.write(JSON.stringify({ jsonrpc: "2.0", ...message }) + "\n");
  const request = (method, params) => new Promise((resolve) => {
    waiting.set(++id, resolve);
    send({ id, method, params });
  });
  await request("initialize", { protocolVersion: "2025-06-18", capabilities: {}, clientInfo: { name: "bench", version: "1" } });
  const startup = now() - began;
  send({ method: "notifications/initialized" });
  return { child, startup, call: (name, args) => request("tools/call", { name, arguments: args }) };
}

async function time(n, action) {
  const times = [];
  for (let i = 0; i < n; i++) {
    const began = now();
    const { result, error } = await action();
    times.push(now() - began);
    if (error || result.isError) throw new Error(JSON.stringify(error ?? result));
  }
  return times;
}

const startups = [];
for (let i = 0; i < 20; i++) {
  const { child, startup } = await start();
  startups.push(startup);
  child.kill();
}

const title = `winctl bench ${process.pid}`;
const window = spawn("powershell", ["-NoProfile", "-Command",
  `Add-Type -AssemblyName System.Windows.Forms; $f = New-Object Windows.Forms.Form; $f.Text = '${title}'; [void]$f.ShowDialog()`], { stdio: "ignore" });
const server = await start();
try {
  for (let i = 0; (await server.call("switch_window", { query: title })).result.isError; i++) {
    if (i > 100) throw new Error("the bench window did not open");
    await new Promise((r) => setTimeout(r, 100));
  }
  console.log("start to initialize reply:", stats(startups));
  console.log("switch_window (list):     ", stats(await time(50, () => server.call("switch_window", {}))));
  console.log("press_shortcut (window):  ", stats(await time(50, () => server.call("press_shortcut", { keys: "F24", window: title }))));
} finally {
  window.kill();
  server.child.kill();
}
