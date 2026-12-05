import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { call, get, onUnauthorized } from "../ui/api.ts";
import { AnnouncerProvider } from "../ui/announce.tsx";
import { EmptyState, Loading, PageHeader } from "../ui/components.tsx";
import { HubProvider, useStreamState } from "../ui/hooks.tsx";
import { lampColour, type ModuleManifest } from "../ui/manifest.ts";
import { ProblemError } from "../ui/problem.ts";
import type { RealtimeHub, StreamState } from "../ui/realtime.ts";
import { Link, match, navigate, useLocation, useSearchParam } from "../ui/router.tsx";
import { useCurrentWiring, WiringProvider, WiringStrip } from "../ui/wiring.tsx";
import { LampWatchers } from "./lamps.tsx";
import { compiledModules } from "./modules.ts";
import { rememberDirectory, type PlatformView } from "./platform.ts";
import { jacksOf, Rail, type Jack } from "./Rail.tsx";
import { SignIn } from "./SignIn.tsx";
import { Switchboard } from "./Switchboard.tsx";

type Session =
  | { state: "loading" }
  | { state: "out"; reason?: string }
  | { state: "down"; message: string }
  | { state: "in"; view: PlatformView };

const streamText: Record<StreamState, string> = {
  connecting: "Connecting…",
  live: "Live",
  reconnecting: "Reconnecting…",
  "signed-out": "Signed out",
  stopped: "Off",
};

function LiveLamp() {
  const state = useStreamState();
  return (
    <span className="flex items-center gap-2 text-sm text-muted" title="Live updates from /api/events">
      <span className="live-dot" data-state={state} aria-hidden="true" />
      <span>{streamText[state]}</span>
    </span>
  );
}

function WiringToggle() {
  const [wiring, setWiring] = useSearchParam("wiring");
  return (
    <button type="button" className="btn btn-quiet text-sm" aria-pressed={wiring === "1"} onClick={() => setWiring(wiring === "1" ? null : "1")}>
      {wiring === "1" ? "Hide wiring" : "Show wiring"}
    </button>
  );
}

function Strip() {
  const [wiring, setWiring] = useSearchParam("wiring");
  const current = useCurrentWiring();
  return wiring === "1" ? <WiringStrip wiring={current} onClose={() => setWiring(null)} /> : null;
}

function OperatorBanner({ directory }: { directory: boolean }) {
  return (
    <div className="border-b border-edge/40 bg-card px-8 py-2 text-sm">
      You see every module as operator.{" "}
      {directory ? (
        <Link href="/directory/desk" className="underline">
          Open the desk
        </Link>
      ) : (
        "Open the desk"
      )}{" "}
      to see what a PC shows.
    </div>
  );
}

function ModulePage({ jack, rest }: { jack: Jack | undefined; rest: string }) {
  if (jack === undefined) {
    return (
      <>
        <PageHeader title="No such page" />
        <EmptyState title="Nothing is plugged in here">
          Go back to the <Link href="/" className="underline">switchboard</Link> and pick a lit jack.
        </EmptyState>
      </>
    );
  }
  if (jack.hidden !== undefined || jack.manifest === undefined) {
    return (
      <>
        <PageHeader title={jack.title} colour={lampColour(jack.name)} />
        <EmptyState title={`${jack.title} is not plugged in for you`}>
          <p>{jack.hidden?.reason ?? "This build of the web app has no pages for it."}</p>
          {jack.hidden !== undefined && (
            <p className="mt-2">
              Set by <code className="font-mono">{jack.hidden.source}</code>. Ask the operator to change it, or run <code className="font-mono">plat status</code> to see the rest.
            </p>
          )}
        </EmptyState>
      </>
    );
  }
  return <RoutedPage manifest={jack.manifest} rest={rest} />;
}

function RoutedPage({ manifest, rest }: { manifest: ModuleManifest; rest: string }) {
  for (const route of manifest.routes) {
    const params = match(route.path, rest);
    if (params !== null) {
      document.title = `${route.title} · Switchboard`;
      return <route.Page params={params} />;
    }
  }
  return (
    <>
      <PageHeader title="No such page" colour={lampColour(manifest.name)} />
      <EmptyState title={`${manifest.title} has no page here`}>
        Open <Link href={`/${manifest.name}`} className="underline">{manifest.title}</Link> instead.
      </EmptyState>
    </>
  );
}

function Shell({ view, onSignOut }: { view: PlatformView; onSignOut: () => void }) {
  const location = useLocation();
  const [counts, setCounts] = useState<Record<string, number>>({});
  const jacks = useMemo(() => jacksOf(compiledModules, view.modules, view.hidden), [view]);
  const segments = location.path.split("/").filter(Boolean);
  const open = segments[0];
  const report = useCallback((name: string, count: number) => setCounts((c) => (c[name] === count ? c : { ...c, [name]: count })), []);
  const lit = useMemo(() => jacks.flatMap((j) => (j.hidden === undefined && j.manifest !== undefined ? [j.manifest] : [])), [jacks]);
  if (open === undefined) document.title = "Switchboard";

  return (
    <div className="grid min-h-screen grid-cols-[15rem_minmax(0,1fr)]">
      <a href="#main" className="sr-only focus:not-sr-only focus:absolute focus:top-2 focus:left-2 focus:z-10 focus:bg-card focus:p-2">
        Skip to content
      </a>
      <LampWatchers modules={lit} open={open} report={report} />
      <Rail jacks={jacks} counts={counts} open={open} />
      <div className="flex min-h-screen flex-col">
        <div className="flex flex-wrap items-center justify-end gap-4 border-b border-edge/40 px-8 py-3">
          <LiveLamp />
          <span className="text-sm">
            <span className="text-muted">Signed in as </span>
            <code className="font-mono">{view.me.account}</code>
          </span>
          <WiringToggle />
          <button type="button" className="btn btn-quiet text-sm" onClick={onSignOut}>
            Sign out
          </button>
        </div>
        {view.me.operator && <OperatorBanner directory={view.modules.includes("directory")} />}
        <main id="main" tabIndex={-1} className="flex-1 px-8 py-8">
          {open === undefined ? (
            <Switchboard jacks={jacks} counts={counts} />
          ) : (
            <ModulePage jack={jacks.find((j) => j.name === open)} rest={segments.slice(1).join("/")} />
          )}
        </main>
        <Strip />
      </div>
    </div>
  );
}

function SignInLayout({ onSignedIn, reason }: { onSignedIn: () => void; reason: string | undefined }) {
  return (
    <div className="flex min-h-screen flex-col">
      <div className="flex justify-end px-6 pt-4">
        <WiringToggle />
      </div>
      <div className="flex-1">
        <SignIn onSignedIn={onSignedIn} reason={reason} />
      </div>
      <Strip />
    </div>
  );
}

export function App({ hub }: { hub: RealtimeHub }) {
  const location = useLocation();
  const [session, setSession] = useState<Session>({ state: "loading" });
  const sessionState = useRef<Session["state"]>("loading");
  sessionState.current = session.state;

  const load = useCallback(async () => {
    try {
      const view = await get<PlatformView>("/api/platform");
      rememberDirectory(view.directory);
      setSession({ state: "in", view });
    } catch (error) {
      if (error instanceof ProblemError && error.status === 401) setSession((s) => (s.state === "out" ? s : { state: "out" }));
      else setSession({ state: "down", message: error instanceof Error ? error.message : String(error) });
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  useEffect(
    () => onUnauthorized(() => setSession((s) => (s.state === "in" ? { state: "out", reason: "Your session ended. Sign in again." } : s))),
    [],
  );

  const signedIn = session.state === "in";
  useEffect(() => {
    if (signedIn) {
      if (hub.state === "stopped") hub.start();
      else if (hub.state === "signed-out") hub.restart();
    }
  }, [signedIn, hub]);

  useEffect(
    () =>
      hub.onState((state) => {
        if (state === "signed-out") setSession((s) => (s.state === "in" ? { state: "out", reason: "Your session ended. Sign in again." } : s));
        if (state === "live" && sessionState.current === "out") void load();
      }),
    [hub, load],
  );

  useEffect(() => hub.onEverything(() => void load()), [hub, load]);

  const onSignInPage = location.path === "/sign-in";
  useEffect(() => {
    if (session.state === "out" && !onSignInPage) {
      const here = location.path + (location.search.toString() === "" ? "" : `?${location.search.toString()}`);
      navigate(here === "/" ? "/sign-in" : `/sign-in?next=${encodeURIComponent(here)}`, { replace: true });
    }
    if (session.state === "in" && onSignInPage) {
      const next = location.search.get("next");
      navigate(next !== null && next.startsWith("/") && !next.startsWith("//") ? next : "/", { replace: true });
    }
  }, [session.state, onSignInPage, location]);

  const signOut = async () => {
    await call({ method: "DELETE", path: "/api/session" }).catch(() => undefined);
    setSession({ state: "out", reason: "You signed out." });
  };

  const signedInAgain = () => {
    void load();
    hub.restart();
  };

  return (
    <HubProvider hub={hub}>
      <AnnouncerProvider>
        <WiringProvider>
          {session.state === "loading" && (
            <main className="p-8">
              <Loading what="the switchboard" />
            </main>
          )}
          {session.state === "down" && (
            <main className="mx-auto max-w-lg p-8">
              <PageHeader title="The host did not answer" />
              <p className="mb-4 text-muted">{session.message}</p>
              <button type="button" className="btn" onClick={() => void load()}>
                Try again
              </button>
            </main>
          )}
          {session.state === "out" && (
            <SignInLayout onSignedIn={signedInAgain} reason={session.reason} />
          )}
          {session.state === "in" && <Shell view={session.view} onSignOut={() => void signOut()} />}
        </WiringProvider>
      </AnnouncerProvider>
    </HubProvider>
  );
}
