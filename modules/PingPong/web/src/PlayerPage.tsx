import { useState, type FormEvent } from "react";
import {
  ConfirmButton,
  Field,
  Link,
  Loading,
  Notice,
  PageHeader,
  ProblemError,
  call,
  fieldErrors,
  formError,
  formatAgo,
  formatDate,
  formatNumber,
  lampColour,
  navigate,
  plural,
  useAnnounce,
  useQuery,
  useWiring,
  type FieldErrors,
} from "@plat/ui";
import { hitsOf, module, pingPath, playerPath, playerWiring, watch, type Player, type Pong, type RallyScore } from "./api.ts";
import { RallyTable } from "./Rally.tsx";

interface Outcome {
  fields: FieldErrors;
  form: string | undefined;
}

const clear: Outcome = { fields: {}, form: undefined };

function outcomeOf(error: unknown, known: readonly string[]): Outcome {
  if (error instanceof ProblemError) return { fields: fieldErrors(error.problem, known), form: formError(error.problem, known) };
  return { fields: {}, form: "The host did not answer. Check that it runs, then try again." };
}

export function PlayerPage({ params }: { params: Readonly<Record<string, string>> }) {
  const player = params["player"] ?? "";
  const query = useQuery<Player>(playerPath(player), watch);
  const announce = useAnnounce();
  const [message, setMessage] = useState("");
  const [hits, setHits] = useState("50");
  const [ping, setPing] = useState<Outcome>(clear);
  const [rally, setRally] = useState<Outcome>(clear);
  const [remove, setRemove] = useState<string | undefined>(undefined);
  const [busy, setBusy] = useState<"ping" | "rally" | "remove" | undefined>(undefined);
  const [result, setResult] = useState<string | undefined>(undefined);
  useWiring(playerWiring(player, message, hits));

  const notFound = query.error instanceof ProblemError && query.error.status === 404;
  const badName = query.error instanceof ProblemError && query.error.status === 400;
  const data = notFound ? undefined : query.data;

  const done = (text: string) => {
    setResult(text);
    announce(text);
    query.refetch();
  };

  const sendPing = async (event: FormEvent) => {
    event.preventDefault();
    setBusy("ping");
    setPing(clear);
    try {
      const pong = await call<Pong>({ method: "POST", path: pingPath(player, message) });
      done(`${pong.reply}. ${pong.player} has ${plural(pong.count, "hit", "hits")}.`);
    } catch (error) {
      setPing(outcomeOf(error, ["message"]));
    } finally {
      setBusy(undefined);
    }
  };

  const playRally = async (event: FormEvent) => {
    event.preventDefault();
    setBusy("rally");
    setRally(clear);
    try {
      const score = await call<RallyScore>({ method: "POST", path: `${playerPath(player)}/rally`, body: { hits: hitsOf(hits) } });
      done(
        `Rally of ${plural(score.hits, "hit", "hits")} in ${formatNumber(Math.round(score.elapsedMilliseconds * 10) / 10)} ms. ${score.player} has ${plural(score.count, "hit", "hits")}.`,
      );
    } catch (error) {
      setRally(outcomeOf(error, ["hits"]));
    } finally {
      setBusy(undefined);
    }
  };

  const removePlayer = async () => {
    setBusy("remove");
    setRemove(undefined);
    try {
      await call({ method: "DELETE", path: playerPath(player) });
      announce(`Removed ${player}.`);
      navigate("/pingpong");
    } catch (error) {
      setRemove(outcomeOf(error, []).form);
    } finally {
      setBusy(undefined);
    }
  };

  return (
    <>
      <PageHeader
        eyebrow={
          <Link href="/pingpong" className="underline-offset-2 hover:underline">
            Ping pong
          </Link>
        }
        title={<span className="font-mono">{player}</span>}
        colour={lampColour(module)}
      >
        {data !== undefined && (
          <ConfirmButton
            label="Remove player"
            question={`Remove ${player} and their ${plural(data.count, "hit", "hits")}?`}
            confirm={`Remove ${player}`}
            busy={busy === "remove"}
            onConfirm={() => void removePlayer()}
          />
        )}
      </PageHeader>

      {remove !== undefined && (
        <div className="mb-4">
          <Notice tone="danger">{remove}</Notice>
        </div>
      )}

      {badName ? (
        <Notice tone="danger">{query.error?.message} Go back to the leaderboard and open another name.</Notice>
      ) : query.error !== undefined && !notFound ? (
        <Notice tone="danger">{query.error.message}</Notice>
      ) : query.loading && data === undefined ? (
        <Loading what="the player" />
      ) : (
        <dl className="mb-8 grid gap-4 sm:grid-cols-3">
          <div className="card p-5">
            <dt className="text-sm text-muted">Hits</dt>
            <dd className="text-4xl font-semibold tabular-nums">{formatNumber(data?.count ?? 0)}</dd>
          </div>
          <div className="card p-5">
            <dt className="text-sm text-muted">Last message</dt>
            <dd className="mt-1 break-words">{data?.lastMessage ?? <span className="text-muted">None yet</span>}</dd>
          </div>
          <div className="card p-5">
            <dt className="text-sm text-muted">Last ping</dt>
            <dd className="mt-1">
              {data?.lastPingAt != null ? (
                <time dateTime={data.lastPingAt} title={formatDate(data.lastPingAt)}>
                  {formatAgo(data.lastPingAt)}
                </time>
              ) : (
                <span className="text-muted">{notFound ? `${player} has not played yet. Send a ping to start.` : "Never"}</span>
              )}
            </dd>
          </div>
        </dl>
      )}

      {!badName && (
        <>
          {result !== undefined && <p className="mb-4 text-sm">{result}</p>}
          <div className="grid gap-6 lg:grid-cols-2">
            <form className="card space-y-4 p-5" onSubmit={(e) => void sendPing(e)} noValidate>
              <h2 className="font-semibold">Send a ping</h2>
              {ping.form !== undefined && <Notice tone="danger">{ping.form}</Notice>}
              <Field
                label="Message"
                name="message"
                value={message}
                onChange={(e) => setMessage(e.target.value)}
                error={ping.fields["message"]}
                hint="Optional, up to 200 characters. It comes back in the pong."
                autoComplete="off"
              />
              <button className="btn" disabled={busy !== undefined}>
                {busy === "ping" ? "Sending…" : "Send ping"}
              </button>
            </form>

            <form className="card space-y-4 p-5" onSubmit={(e) => void playRally(e)} noValidate>
              <h2 className="font-semibold">Play a rally</h2>
              {rally.form !== undefined && <Notice tone="danger">{rally.form}</Notice>}
              <Field
                label="Hits"
                name="hits"
                type="number"
                inputMode="numeric"
                min={1}
                max={1000}
                value={hits}
                onChange={(e) => setHits(e.target.value)}
                error={rally.fields["hits"]}
                hint="1 to 1,000 hits in a row."
              />
              <RallyTable player={player} />
              <button className="btn" disabled={busy !== undefined}>
                {busy === "rally" ? "Playing…" : "Play rally"}
              </button>
            </form>
          </div>
        </>
      )}
    </>
  );
}
