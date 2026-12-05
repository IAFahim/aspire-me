import { useEffect, useState, type FormEvent } from "react";
import { call } from "../ui/api.ts";
import { Field, Notice } from "../ui/components.tsx";
import { ProblemError } from "../ui/problem.ts";
import { useWiring } from "../ui/wiring.tsx";
import { directoryKnown, rememberDirectory } from "./platform.ts";

export function SignIn({ onSignedIn, reason }: { onSignedIn: () => void; reason: string | undefined }) {
  const [withAccount, setWithAccount] = useState(directoryKnown);

  useEffect(() => {
    let live = true;
    call<{ key: boolean; password: boolean }>({ method: "GET", path: "/api/sign-in" })
      .then((methods) => {
        if (live) {
          rememberDirectory(methods.password);
          setWithAccount(methods.password);
        }
      })
      .catch(() => undefined);
    return () => {
      live = false;
    };
  }, []);
  const [key, setKey] = useState("");
  const [account, setAccount] = useState("");
  const [password, setPassword] = useState("");
  const [busy, setBusy] = useState<"key" | "account" | undefined>(undefined);
  const [error, setError] = useState<string | undefined>(undefined);

  useWiring({
    calls: [
      { label: "Sign in with the operator key", plat: "PLAT_KEY=… plat status", http: { method: "POST", path: "/api/session", body: { key: "…" } } },
      ...(withAccount
        ? [{ label: "Sign in with an account", plat: "plat login alice", http: { method: "POST" as const, path: "/api/session", body: { account: "alice", password: "…" } } }]
        : []),
    ],
    tables: [],
  });

  const submit = async (event: FormEvent, body: Record<string, string>, which: "key" | "account") => {
    event.preventDefault();
    setBusy(which);
    setError(undefined);
    try {
      await call({ method: "POST", path: "/api/session", body });
      onSignedIn();
    } catch (failure) {
      setError(failure instanceof ProblemError ? (failure.problem.detail ?? failure.problem.title ?? failure.message) : "The host did not answer. Check that it runs, then try again.");
    } finally {
      setBusy(undefined);
    }
  };

  return (
    <main className="mx-auto flex min-h-screen max-w-md flex-col justify-center px-6 py-12">
      <p className="mb-2 font-mono text-sm text-muted">plat</p>
      <h1 className="text-3xl font-semibold tracking-tight">Sign in to the switchboard</h1>
      <div className="module-line mt-4 mb-6" />
      {reason !== undefined && <p className="mb-4 text-sm text-muted">{reason}</p>}
      {error !== undefined && (
        <div className="mb-4">
          <Notice tone="danger">{error}</Notice>
        </div>
      )}
      {withAccount && (
        <form className="card mb-6 space-y-4 p-5" onSubmit={(e) => void submit(e, { account, password }, "account")}>
          <h2 className="font-semibold">With your account</h2>
          <Field label="Account" name="account" autoComplete="username" mono value={account} onChange={(e) => setAccount(e.target.value)} required />
          <Field label="Password" name="password" type="password" autoComplete="current-password" value={password} onChange={(e) => setPassword(e.target.value)} required />
          <button className="btn" disabled={busy !== undefined}>
            {busy === "account" ? "Signing in…" : "Sign in"}
          </button>
        </form>
      )}
      <form className="card space-y-4 p-5" onSubmit={(e) => void submit(e, { key }, "key")}>
        <h2 className="font-semibold">{withAccount ? "Or with the operator key" : "With the operator key"}</h2>
        <Field
          label="Operator key"
          name="key"
          type="password"
          autoComplete="off"
          mono
          value={key}
          onChange={(e) => setKey(e.target.value)}
          hint={
            <>
              The key the host was started with, <code className="font-mono">Platform__ApiKey</code>. Under Aspire it is the parameter{" "}
              <code className="font-mono">platform-api-key</code>.
            </>
          }
          required
        />
        <button className={withAccount ? "btn btn-quiet" : "btn"} disabled={busy !== undefined}>
          {busy === "key" ? "Signing in…" : "Sign in with the key"}
        </button>
      </form>
      {!withAccount && (
        <p className="mt-6 text-sm text-muted">Account sign-in appears here after one sign-in from this browser to a host that runs the directory.</p>
      )}
    </main>
  );
}
