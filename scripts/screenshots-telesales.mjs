import { existsSync, mkdirSync } from "node:fs";
import { spawnSync } from "node:child_process";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const image = "mcr.microsoft.com/playwright:v1.65.2-noble";
const repo = resolve(dirname(fileURLToPath(import.meta.url)), "..");
const base = process.env.BASE_URL ?? "http://127.0.0.1:5213";
const key = process.env.PLAT_KEY ?? "dev-key-telesales-0123456789";
const extra = process.env.EXTRA_SHOTS ?? "";
const out = join(repo, "docs", "screenshots");

if (!existsSync("/ms-playwright")) {
  const uid = process.getuid?.() ?? 0;
  const gid = process.getgid?.() ?? 0;
  const run = spawnSync(
    "docker",
    ["run", "--rm", "--network", "host", "--user", `${uid}:${gid}`, "-e", "HOME=/tmp", "-e", `BASE_URL=${base}`, "-e", `PLAT_KEY=${key}`, "-e", `EXTRA_SHOTS=${extra}`, "-v", `${repo}:/repo`, "-w", "/repo", image, "node", "scripts/screenshots-telesales.mjs"],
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

  await page.goto(`${base}/sign-in`);
  await page.getByLabel("Operator key").fill(key);
  await page.getByRole("button", { name: "Sign in with the key" }).click();
  await page.getByRole("heading", { name: "Switchboard" }).waitFor();
  await page.getByText("Live", { exact: true }).waitFor({ timeout: 10000 }).catch(() => problems.push(`${scheme}: stream not live`));

  await page.goto(`${base}/telesales?a2ui=1`);
  await page.getByRole("button", { name: "Next lead" }).waitFor();
  await page.getByRole("button", { name: "Next lead" }).click();
  await page.getByRole("heading", { name: "Ada Byron" }).first().waitFor();
  await page.getByRole("button", { name: "Start timer" }).click();
  await page.getByText("Busy, call back after lunch").first().waitFor();
  await page.locator(".a2ui-host").getByText("Ada Byron").waitFor();
  await page.waitForTimeout(3200);
  await shot(page, "telesales-01-desk", scheme, { fullPage: true });

  await page.goto(`${base}/telesales/leads`);
  await page.getByRole("table").waitFor();
  await page.getByText("Joan Clarke").waitFor();
  await shot(page, "telesales-02-leads", scheme, { fullPage: true });

  await page.goto(`${base}/telesales/panel`);
  await page.getByRole("heading", { name: "Agents" }).waitFor();
  await page.locator("figure svg").waitFor();
  await shot(page, "telesales-03-panel", scheme, { fullPage: true });

  await page.goto(`${base}/telesales/leads`);
  await page.getByRole("button", { name: "Add lead" }).waitFor();
  await page.getByLabel("Name", { exact: true }).fill("Nobody");
  await page.getByLabel("Phone", { exact: true }).fill("call me");
  await page.getByRole("button", { name: "Add lead" }).click();
  await page.getByText(/A phone number is 3 to 32 characters/).waitFor();
  await page.getByLabel("Phone", { exact: true }).scrollIntoViewIfNeeded();
  await shot(page, "telesales-04-field-error", scheme);

  if (extra !== "") {
    for (const path of ["/telesales?wiring=1", "/telesales/campaigns?wiring=1", "/telesales/audit", "/"]) {
      await page.goto(`${base}${path}`);
      await page.waitForTimeout(1500);
      await shot(page, `tmp-telesales-${path.replace(/[^a-z]+/g, "-")}`, scheme, { fullPage: true });
    }
  }

  await context.close();
}

await browser.close();
console.log(shots.join("\n"));
if (problems.length > 0) {
  console.log("\nBrowser problems:\n" + problems.join("\n"));
  process.exitCode = 2;
}
