import { useState, type FormEvent } from "react";
import {
  ConfirmButton,
  Field,
  Link,
  Loading,
  Notice,
  ProblemError,
  call,
  formatDate,
  useAnnounce,
  useQuery,
  useWiring,
} from "@plat/ui";
import { defaultMinPasswordLength, isLocked, pages, paths, userWiring, watchAll, type Effective, type UserDetail } from "./api.ts";
import { Chips, EffectiveTable, Header, Ident, OuLink, StateBadge, clear, outcomeOf, type Outcome } from "./parts.tsx";

export function UserPage({ params }: { params: Readonly<Record<string, string>> }) {
  const account = (params["account"] ?? "").toLowerCase();
  const detail = useQuery<UserDetail>(paths.user(account), watchAll);
  const effective = useQuery<Effective>(paths.effective("user", account), watchAll);
  const announce = useAnnounce();
  const [password, setPassword] = useState("");
  const [pw, setPw] = useState<Outcome>(clear);
  const [action, setAction] = useState<string | undefined>(undefined);
  const [busy, setBusy] = useState<"enable" | "disable" | "unlock" | "password" | undefined>(undefined);
  const [result, setResult] = useState<string | undefined>(undefined);
  useWiring(userWiring(account));

  const user = detail.data?.user;
  const notFound = detail.error instanceof ProblemError && detail.error.status === 404;
  const min = effective.data?.minPasswordLength?.value ?? defaultMinPasswordLength;
  const through = detail.data === undefined ? [] : detail.data.groups.filter((g) => !detail.data?.memberOf.includes(g));

  const done = (text: string) => {
    setResult(text);
    announce(text);
    detail.refetch();
  };

  const change = async (which: "enable" | "disable" | "unlock") => {
    setBusy(which);
    setAction(undefined);
    setResult(undefined);
    try {
      await call({ method: "POST", path: paths.userAction(account, which) });
      done(which === "enable" ? `${account} can sign in again.` : which === "disable" ? `${account} can no longer sign in.` : `${account} is unlocked.`);
    } catch (error) {
      setAction(outcomeOf(error, []).form);
    } finally {
      setBusy(undefined);
    }
  };

  const setNewPassword = async (event: FormEvent) => {
    event.preventDefault();
    setBusy("password");
    setPw(clear);
    setResult(undefined);
    try {
      await call({ method: "PUT", path: paths.password(account), body: { password } });
      setPassword("");
      done(`New password set for ${account}.`);
    } catch (error) {
      setPw(outcomeOf(error, ["password"]));
    } finally {
      setBusy(undefined);
    }
  };

  return (
    <>
      <Header
        eyebrow={
          <>
            <Link href="/directory" className="underline-offset-2 hover:underline">
              Directory
            </Link>
            {user !== undefined && (
              <>
                {" / "}
                <OuLink path={user.ou} />
              </>
            )}
          </>
        }
        title={
          <span className="flex flex-wrap items-baseline gap-3">
            <span className="font-mono">{account}</span>
            {user !== undefined && <span className="text-lg font-normal text-muted">{user.displayName}</span>}
          </span>
        }
      >
        {user !== undefined && (
          <>
            {isLocked(user) && (
              <button type="button" className="btn" disabled={busy !== undefined} onClick={() => void change("unlock")}>
                {busy === "unlock" ? "Unlocking…" : "Unlock"}
              </button>
            )}
            {user.enabled ? (
              <ConfirmButton
                label="Disable"
                question={`Disable ${account}?`}
                note={`${user.displayName} can no longer sign in or log on to a PC until someone enables the account again.`}
                confirm={`Disable ${account}`}
                busy={busy === "disable"}
                onConfirm={() => void change("disable")}
              />
            ) : (
              <button type="button" className="btn" disabled={busy !== undefined} onClick={() => void change("enable")}>
                {busy === "enable" ? "Enabling…" : "Enable"}
              </button>
            )}
          </>
        )}
      </Header>

      {action !== undefined && (
        <div className="mb-4">
          <Notice tone="danger">{action}</Notice>
        </div>
      )}
      {result !== undefined && <p className="mb-4 text-sm">{result}</p>}

      {notFound ? (
        <Notice tone="danger">
          No user named <Ident>{account}</Ident>. Go back to the <Link href="/directory" className="underline">tree</Link> and pick one.
        </Notice>
      ) : detail.error !== undefined ? (
        <Notice tone="danger">{detail.error.message}</Notice>
      ) : detail.data === undefined || user === undefined ? (
        <Loading what="the user" />
      ) : (
        <div className="grid gap-6 lg:grid-cols-2">
          <section className="card p-5" aria-labelledby="who">
            <h2 id="who" className="mb-3 font-semibold">
              Account
            </h2>
            <dl className="grid gap-x-6 gap-y-2 text-sm sm:grid-cols-[auto_minmax(0,1fr)]">
              <dt className="text-muted">State</dt>
              <dd>
                <StateBadge user={user} />
                {isLocked(user) && user.lockedUntil != null && (
                  <span className="ml-2 text-muted">
                    until <time dateTime={user.lockedUntil}>{formatDate(user.lockedUntil)}</time>, after 5 wrong passwords
                  </span>
                )}
              </dd>
              <dt className="text-muted">DN</dt>
              <dd>
                <Ident>{user.dn}</Ident>
              </dd>
              <dt className="text-muted">Mail</dt>
              <dd>{user.mail != null ? <Ident>{user.mail}</Ident> : <span className="text-muted">None</span>}</dd>
              <dt className="text-muted">Created</dt>
              <dd>
                <time dateTime={user.createdAt}>{formatDate(user.createdAt)}</time>
              </dd>
              <dt className="text-muted">Object GUID</dt>
              <dd>
                <Ident className="text-xs">{user.id}</Ident>
              </dd>
            </dl>
          </section>

          <section className="card p-5" aria-labelledby="membership">
            <h2 id="membership" className="mb-3 font-semibold">
              Groups and roles
            </h2>
            <h3 className="mb-1 text-sm text-muted">Member of</h3>
            <Chips items={detail.data.memberOf} empty="No groups. Add the account to one on a group's page." href={pages.group} />
            <h3 className="mt-4 mb-1 text-sm text-muted">Through nesting</h3>
            <Chips items={through} empty="None: every group is a direct one." href={pages.group} />
            <h3 className="mt-4 mb-1 text-sm text-muted">Roles</h3>
            <Chips items={detail.data.roles} empty="No roles. Grant one to a group the account is in." />
          </section>

          <section className="card p-5 lg:col-span-2" aria-labelledby="policy">
            <h2 id="policy" className="mb-1 font-semibold">
              Effective user policy
            </h2>
            <p className="mb-3 text-sm text-muted">Each setting comes from the nearest OU on the account's path that sets it.</p>
            {effective.error !== undefined ? (
              <Notice tone="danger">{effective.error.message}</Notice>
            ) : effective.data === undefined ? (
              <Loading what="the effective policy" />
            ) : (
              <EffectiveTable effective={effective.data} caption={`Effective policy for ${account}`} />
            )}
          </section>

          <form className="card space-y-4 p-5" onSubmit={(e) => void setNewPassword(e)} noValidate>
            <h2 className="font-semibold">Set a new password</h2>
            {pw.form !== undefined && <Notice tone="danger">{pw.form}</Notice>}
            <Field
              label="New password"
              name="new-password"
              type="password"
              autoComplete="new-password"
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              error={pw.fields["password"]}
              hint={`At least ${min} characters here, from the effective policy.`}
            />
            <button className="btn" disabled={busy !== undefined}>
              {busy === "password" ? "Setting…" : "Set password"}
            </button>
          </form>
        </div>
      )}
    </>
  );
}

