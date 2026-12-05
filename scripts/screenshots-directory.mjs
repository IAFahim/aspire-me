import { existsSync, mkdirSync } from "node:fs";
import { spawnSync } from "node:child_process";
import { dirname, join, resolve } from "node:path";
import { fileURLToPath } from "node:url";

const image = "mcr.microsoft.com/playwright:v1.65.2-noble";
const repo = resolve(dirname(fileURLToPath(import.meta.url)), "..");
const base = process.env.BASE_URL ?? "http://127.0.0.1:5212";
const key = process.env.PLAT_KEY ?? "dirweb-operator-key-0123";
const out = join(repo, "docs", "screenshots");

if (!existsSync("/ms-playwright")) {
  const uid = process.getuid?.() ?? 0;
  const gid = process.getgid?.() ?? 0;
  const run = spawnSync(
    "docker",
    ["run", "--rm", "--network", "host", "--user", `${uid}:${gid}`, "-e", "HOME=/tmp", "-e", `BASE_URL=${base}`, "-e", `PLAT_KEY=${key}`, "-v", `${repo}:/repo`, "-w", "/repo", image, "node", "scripts/screenshots-directory.mjs"],
    { stdio: "inherit" },
  );
  process.exit(run.status ?? 1);
}

const { chromium } = await import("playwright-core");
mkdirSync(out, { recursive: true });

const browser = await chromium.launch();
const problems = [];
// 401 before sign-in, and the 400 (short password) and 409 (cycle) the script asks for on purpose.
const expected = [/status of 401/, /status of 400/, /status of 409/, /MarkdownDirective/];
const shots = [];

async function session(scheme) {
  const context = await browser.newContext({ colorScheme: scheme, viewport: { width: 1280, height: 860 }, deviceScaleFactor: 1, locale: "en-GB", timezoneId: "Europe/Oslo" });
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
  const file = join(out, `directory-${name}-${scheme}.png`);
  await page.screenshot({ path: file, fullPage: options.fullPage ?? false });
  shots.push(file.slice(repo.length + 1));
}

for (const scheme of ["light", "dark"]) {
  const { context, page } = await session(scheme);

  await page.goto(`${base}/`);
  await page.waitForURL(/\/sign-in/);
  await page.getByLabel("Account").waitFor();
  await page.getByLabel("Password", { exact: true }).waitFor();
  await shot(page, "01-sign-in", scheme);

  await page.getByLabel("Operator key").fill(key);
  await page.getByRole("button", { name: "Sign in with the key" }).click();
  await page.getByRole("heading", { name: "Switchboard" }).waitFor();
  await page.getByText("1 account locked").first().waitFor();

  await page.goto(`${base}/directory?ou=corp%2Fsales`);
  await page.getByRole("link", { name: "dave" }).waitFor();
  await page.getByText("Also applies from above").waitFor();
  await shot(page, "02-tree", scheme, { fullPage: true });

  await page.goto(`${base}/directory/users/dave`);
  await page.getByText("Effective user policy").waitFor();
  await page.getByRole("cell", { name: "10 characters" }).waitFor();
  await page.getByLabel("New password").fill("short");
  await page.getByRole("button", { name: "Set password" }).click();
  await page.getByText("A password here is 10 to 256 characters.").waitFor();
  await shot(page, "03-user", scheme, { fullPage: true });

  await page.goto(`${base}/directory/desk?computer=PC-042&user=carol&a2ui=1`);
  await page.getByText("Why each app shows or not").waitFor();
  await page.getByText("What this desk shows").waitFor();
  await shot(page, "04-desk", scheme, { fullPage: true });

  await page.goto(`${base}/directory/groups/eu-sales`);
  await page.getByRole("heading", { name: "Add a member" }).waitFor();
  await page.getByLabel("Group (nested)").check();
  await page.getByLabel("Group name").fill("staff");
  await page.getByRole("button", { name: "Add member" }).click();
  await page.getByText("That would make a group a member of itself").waitFor();
  await shot(page, "05-cycle-error", scheme, { fullPage: true });

  await context.close();
}

await browser.close();
console.log(shots.join("\n"));
if (problems.length > 0) {
  console.log("\nBrowser problems:\n" + problems.join("\n"));
  process.exitCode = 2;
}
