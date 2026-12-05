import { existsSync, mkdirSync } from "node:fs";
import { spawnSync } from "node:child_process";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const image = "mcr.microsoft.com/playwright:v1.65.2-noble";
const repo = resolve(dirname(fileURLToPath(import.meta.url)), "..");
const base = process.env.BASE_URL ?? "http://127.0.0.1:5230";
const key = process.env.PLAT_KEY ?? "allweb-operator-key-0123";
const out = join(repo, "docs", "screenshots");

if (!existsSync("/ms-playwright")) {
  const uid = process.getuid?.() ?? 0;
  const gid = process.getgid?.() ?? 0;
  const run = spawnSync(
    "docker",
    ["run", "--rm", "--network", "host", "--user", `${uid}:${gid}`, "-e", "HOME=/tmp", "-e", `BASE_URL=${base}`, "-e", `PLAT_KEY=${key}`, "-v", `${repo}:/repo`, "-w", "/repo", image, "node", "scripts/screenshots-all.mjs"],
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
  const context = await browser.newContext({ colorScheme: scheme, viewport: { width: 1280, height: 860 }, deviceScaleFactor: 1, locale: "en-GB", timezoneId: "Asia/Dhaka" });
  const page = await context.newPage();
  page.on("console", (message) => {
    if ((message.type() === "error" || message.type() === "warning") && !expected.some((e) => e.test(message.text()))) problems.push(`${scheme} console ${message.type()}: ${message.text()}`);
  });
  page.on("pageerror", (error) => problems.push(`${scheme} page error: ${error.message}`));
  return { context, page };
}

async function shot(page, name, scheme) {
  await page.evaluate(() => document.fonts.ready);
  await page.waitForTimeout(400);
  const file = join(out, `${name}-${scheme}.png`);
  await page.screenshot({ path: file, fullPage: true });
  shots.push(file.slice(repo.length + 1));
}

for (const scheme of ["light", "dark"]) {
  const operator = await session(scheme);
  await operator.page.goto(`${base}/`);
  await operator.page.waitForURL(/\/sign-in/);
  await operator.page.getByLabel("Operator key").fill(key);
  await operator.page.getByRole("button", { name: "Sign in with the key" }).click();
  await operator.page.getByRole("heading", { name: "Switchboard", exact: true }).waitFor();
  await operator.page.getByText("leave requests waiting").first().waitFor();
  await shot(operator.page, "all-01-switchboard-operator", scheme);

  await operator.page.goto(`${base}/office`);
  await operator.page.getByRole("link", { name: "Linus Berg" }).waitFor();
  await shot(operator.page, "all-03-office-people-from-directory", scheme);
  await operator.context.close();

  const carol = await session(scheme);
  await carol.page.goto(`${base}/sign-in`);
  await carol.page.getByLabel("Account").fill("carol");
  await carol.page.getByLabel("Password", { exact: true }).fill("Correct-horse-carol");
  await carol.page.getByRole("button", { name: "Sign in", exact: true }).click();
  await carol.page.getByRole("heading", { name: "Switchboard", exact: true }).waitFor();
  await carol.page.waitForTimeout(800);
  await shot(carol.page, "all-02-switchboard-carol", scheme);
  await carol.context.close();
}

await browser.close();
for (const s of shots) console.log(s);
if (problems.length > 0) {
  console.error(problems.join("\n"));
  process.exit(1);
}
