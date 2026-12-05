import { existsSync, mkdirSync } from "node:fs";
import { spawnSync } from "node:child_process";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const image = "mcr.microsoft.com/playwright:v1.65.2-noble";
const repo = resolve(dirname(fileURLToPath(import.meta.url)), "..");
const base = process.env.BASE_URL ?? "http://127.0.0.1:5211";
const key = process.env.PLAT_KEY ?? "dev-key-0123456789";
const out = join(repo, "docs", "screenshots");

if (!existsSync("/ms-playwright")) {
  const uid = process.getuid?.() ?? 0;
  const gid = process.getgid?.() ?? 0;
  const run = spawnSync(
    "docker",
    ["run", "--rm", "--network", "host", "--user", `${uid}:${gid}`, "-e", "HOME=/tmp", "-e", `BASE_URL=${base}`, "-e", `PLAT_KEY=${key}`, "-v", `${repo}:/repo`, "-w", "/repo", image, "node", "scripts/screenshots-office.mjs"],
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
  await page.getByRole("heading", { name: "Switchboard", exact: true }).waitFor();
  await page.getByText("leave requests waiting").first().waitFor();

  await page.goto(`${base}/office`);
  await page.getByRole("link", { name: "Frida Sol" }).waitFor();
  await page.getByRole("button", { name: "Add person" }).waitFor();
  await shot(page, "office-01-people", scheme);

  await page.goto(`${base}/office/leave?a2ui=1`);
  await page.getByRole("button", { name: "Approve leave for Bob Lund" }).waitFor();
  await page.getByRole("heading", { name: "What an agent sees" }).waitFor();
  await page.locator("section", { has: page.locator("#agent-title") }).getByText("Alice Ng").waitFor();
  await shot(page, "office-02-leave", scheme, { fullPage: true });

  await page.goto(`${base}/office/assets?history=LT-002`);
  await page.getByRole("heading", { name: "History of LT-002" }).waitFor();
  await page.getByText("Holds it now").waitFor();
  await shot(page, "office-03-assets", scheme);

  await page.goto(`${base}/office`);
  await page.getByRole("button", { name: "Add person" }).waitFor();
  await page.getByLabel("Account", { exact: true }).fill("gus");
  await page.getByLabel("Display name", { exact: true }).fill("Gus Lie");
  await page.getByLabel("Team", { exact: true }).fill("Ops");
  await page.getByLabel("Email", { exact: true }).fill("gus at example");
  await page.getByRole("button", { name: "Add person" }).click();
  await page.getByText("An email address is one '@'").waitFor();
  await shot(page, "office-04-field-error", scheme);

  await page.goto(`${base}/office/people/alice?wiring=1`);
  await page.getByText("Family visit").waitFor();
  await page.getByRole("heading", { name: "Wiring behind this page" }).waitFor();
  await shot(page, "office-05-person-wiring", scheme, { fullPage: true });

  await context.close();
}

await browser.close();
console.log(shots.join("\n"));
if (problems.length > 0) {
  console.log("\nBrowser problems:\n" + problems.join("\n"));
  process.exitCode = 2;
}
