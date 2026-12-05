import { existsSync, mkdirSync } from "node:fs";
import { spawnSync } from "node:child_process";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const image = "mcr.microsoft.com/playwright:v1.65.2-noble";
const repo = resolve(dirname(fileURLToPath(import.meta.url)), "..");
const base = process.env.BASE_URL ?? "http://127.0.0.1:5204";
const key = process.env.PLAT_KEY ?? "dev-key-0123456789";
const out = join(repo, "docs", "screenshots");

if (!existsSync("/ms-playwright")) {
  const uid = process.getuid?.() ?? 0;
  const gid = process.getgid?.() ?? 0;
  const run = spawnSync(
    "docker",
    ["run", "--rm", "--network", "host", "--user", `${uid}:${gid}`, "-e", "HOME=/tmp", "-e", `BASE_URL=${base}`, "-e", `PLAT_KEY=${key}`, "-v", `${repo}:/repo`, "-w", "/repo", image, "node", "scripts/screenshots.mjs"],
    { stdio: "inherit" },
  );
  process.exit(run.status ?? 1);
}

const { chromium } = await import("playwright-core");
mkdirSync(out, { recursive: true });

const browser = await chromium.launch();
const problems = [];
const expected = [/status of 401/, /status of 400/, /MarkdownDirective/];
const shots = [];

async function session(scheme) {
  const context = await browser.newContext({ colorScheme: scheme, viewport: { width: 1280, height: 820 }, deviceScaleFactor: 1, locale: "en-GB", timezoneId: "Europe/Oslo" });
  const page = await context.newPage();
  page.on("console", (message) => {
    if ((message.type() === "error" || message.type() === "warning") && !expected.some((e) => e.test(message.text()))) problems.push(`${scheme} console ${message.type()}: ${message.text()}`);
  });
  page.on("pageerror", (error) => problems.push(`${scheme} page error: ${error.message}`));
  return { context, page };
}

async function shot(page, name, scheme, options = {}) {
  await page.evaluate(() => document.fonts.ready);
  await page.waitForTimeout(300);
  const file = join(out, `${name}-${scheme}.png`);
  await page.screenshot({ path: file, fullPage: options.fullPage ?? false });
  shots.push(file.slice(repo.length + 1));
}

for (const scheme of ["light", "dark"]) {
  const { context, page } = await session(scheme);

  await page.goto(`${base}/`);
  await page.waitForURL(/\/sign-in/);
  await page.getByLabel("Operator key").waitFor();
  await shot(page, "01-sign-in", scheme);

  await page.getByLabel("Operator key").fill(key);
  await page.getByRole("button", { name: "Sign in with the key" }).click();
  await page.getByRole("heading", { name: "Switchboard" }).waitFor();
  await page.getByText("since you last looked").first().waitFor();
  await page.getByText("Live", { exact: true }).waitFor({ timeout: 10000 }).catch(() => problems.push(`${scheme}: stream not live`));
  await shot(page, "02-switchboard", scheme);

  await page.goto(`${base}/pingpong`);
  await page.getByRole("table").waitFor();
  await shot(page, "03-leaderboard", scheme);

  await page.goto(`${base}/pingpong/players/alice`);
  await page.getByText("good game").waitFor();
  await page.getByLabel("Hits", { exact: true }).fill("5000");
  await page.getByRole("button", { name: "Play rally" }).click();
  await page.getByText("Hits must be between 1 and 1000.").waitFor();
  await shot(page, "04-player-field-error", scheme);

  await page.goto(`${base}/pingpong/players/alice?wiring=1`);
  await page.getByText("good game").waitFor();
  await page.getByLabel("Message", { exact: true }).fill("nice rally");
  await page.getByRole("heading", { name: "Wiring behind this page" }).waitFor();
  await shot(page, "05-wiring-strip", scheme, { fullPage: true });

  await page.goto(`${base}/pingpong?a2ui=1`);
  await page.getByText("Ping pong leaderboard").waitFor();
  await shot(page, "06-a2ui-strip", scheme, { fullPage: true });

  await context.close();
}

await browser.close();
console.log(shots.join("\n"));
if (problems.length > 0) {
  console.log("\nBrowser problems:\n" + problems.join("\n"));
  process.exitCode = 2;
}
