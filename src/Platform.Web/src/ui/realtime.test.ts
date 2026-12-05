import { afterEach, beforeEach, describe, expect, test, vi } from "vitest";
import { RealtimeHub, type ChannelLike, type Hint, type LocksLike, type SourceLike, type StreamState } from "./realtime.ts";

class Bus {
  readonly channels = new Set<FakeChannel>();
}

class FakeChannel implements ChannelLike {
  onmessage: ((event: { data: unknown }) => void) | null = null;
  constructor(private readonly bus: Bus) {
    bus.channels.add(this);
  }
  postMessage(message: unknown): void {
    for (const other of this.bus.channels) {
      if (other === this) continue;
      const copy = structuredClone(message);
      queueMicrotask(() => other.onmessage?.({ data: copy }));
    }
  }
  close(): void {
    this.bus.channels.delete(this);
  }
}

class FakeLocks implements LocksLike {
  private held = false;
  private readonly waiting: (() => void)[] = [];
  request(_name: string, callback: () => Promise<void>): Promise<unknown> {
    return new Promise((resolve) => {
      const run = () => {
        this.held = true;
        void callback().then(() => {
          this.held = false;
          resolve(undefined);
          this.waiting.shift()?.();
        });
      };
      if (this.held) this.waiting.push(run);
      else run();
    });
  }
}

class FakeSource implements SourceLike {
  readyState = 0;
  onopen: (() => void) | null = null;
  onerror: (() => void) | null = null;
  closed = false;
  private readonly listeners = new Map<string, ((event: { data: string }) => void)[]>();
  constructor(readonly url: string) {}
  addEventListener(type: string, listener: (event: { data: string }) => void): void {
    this.listeners.set(type, [...(this.listeners.get(type) ?? []), listener]);
  }
  close(): void {
    this.closed = true;
    this.readyState = 2;
  }
  open(): void {
    this.readyState = 1;
    this.onopen?.();
  }
  emit(type: string, hint: Hint): void {
    for (const listener of this.listeners.get(type) ?? []) listener({ data: JSON.stringify(hint) });
  }
  fail(closed: boolean): void {
    this.readyState = closed ? 2 : 0;
    this.onerror?.();
  }
}

interface World {
  bus: Bus;
  locks: FakeLocks;
  sources: FakeSource[];
  signedIn: boolean;
}

function world(): World {
  return { bus: new Bus(), locks: new FakeLocks(), sources: [], signedIn: true };
}

function tab(w: World): RealtimeHub {
  return new RealtimeHub({
    locks: w.locks,
    channel: () => new FakeChannel(w.bus),
    source: (url) => {
      const source = new FakeSource(url);
      w.sources.push(source);
      return source;
    },
    signedIn: () => Promise.resolve(w.signedIn),
  });
}

const flush = async () => {
  for (let i = 0; i < 10; i++) await Promise.resolve();
};

const hello = (epoch: string): Hint => ({ module: "platform", topic: "hello", subject: epoch });
const change = (topic: string, subject = "alice"): Hint => ({ module: "pingpong", topic, subject });

describe("one stream per browser", () => {
  let hubs: RealtimeHub[] = [];

  beforeEach(() => {
    vi.useFakeTimers();
  });

  afterEach(() => {
    for (const hub of hubs) hub.stop();
    hubs = [];
    vi.useRealTimers();
  });

  const open = (w: World, count: number) => {
    const made = Array.from({ length: count }, () => tab(w));
    hubs.push(...made);
    for (const hub of made) hub.start();
    return made;
  };

  test("only the tab holding the lock opens an EventSource", async () => {
    const w = world();
    const [a, b, c] = open(w, 3);
    await flush();
    expect(w.sources).toHaveLength(1);
    expect(w.sources[0]?.url).toBe("/api/events");
    expect([a?.leader, b?.leader, c?.leader]).toEqual([true, false, false]);
  });

  test("the leader fans events out to every tab, debounced per topic", async () => {
    const w = world();
    const [a, b] = open(w, 2);
    const seenA: Hint[][] = [];
    const seenB: Hint[][] = [];
    a?.onChange("pingpong", "players", (hints) => seenA.push(hints));
    b?.onChange("pingpong", "players", (hints) => seenB.push(hints));
    await flush();
    const source = w.sources[0]!;
    source.open();
    source.emit("hello", hello("1"));
    source.emit("change", change("players", "alice"));
    await vi.advanceTimersByTimeAsync(100);
    source.emit("change", change("players", "bob"));
    await vi.advanceTimersByTimeAsync(150);
    expect(seenA).toEqual([]);
    expect(seenB).toEqual([]);
    await vi.advanceTimersByTimeAsync(60);
    expect(seenA).toEqual([[change("players", "alice"), change("players", "bob")]]);
    expect(seenB).toEqual([[change("players", "alice"), change("players", "bob")]]);
  });

  test("each topic has its own debounce", async () => {
    const w = world();
    const [a] = open(w, 1);
    const fired: string[] = [];
    a?.onChange("pingpong", "players", () => fired.push("players"));
    a?.onChange("pingpong", "rally", () => fired.push("rally"));
    a?.onChange("pingpong", "*", (hints) => fired.push(`any:${hints.map((h) => h.topic).join(",")}`));
    await flush();
    const source = w.sources[0]!;
    source.emit("hello", hello("1"));
    source.emit("change", change("players"));
    await vi.advanceTimersByTimeAsync(150);
    source.emit("change", change("rally"));
    await vi.advanceTimersByTimeAsync(60);
    expect(fired).toEqual(["players", "any:players"]);
    await vi.advanceTimersByTimeAsync(150);
    expect(fired).toEqual(["players", "any:players", "rally", "any:rally"]);
  });

  test("raw events reach every tab at once, one per event", async () => {
    const w = world();
    const [a, b] = open(w, 2);
    const raw: string[] = [];
    a?.onEvent((h) => raw.push(`a:${h.subject}`));
    b?.onEvent((h) => raw.push(`b:${h.subject}`));
    await flush();
    const source = w.sources[0]!;
    source.emit("change", change("rally", "alice"));
    source.emit("change", change("rally", "bob"));
    await flush();
    expect(raw.sort()).toEqual(["a:alice", "a:bob", "b:alice", "b:bob"]);
  });

  test("a new hello means refetch everything, in every tab", async () => {
    const w = world();
    const [a, b] = open(w, 2);
    let everythingA = 0;
    let everythingB = 0;
    let topicB = 0;
    a?.onEverything(() => everythingA++);
    b?.onEverything(() => everythingB++);
    b?.onChange("pingpong", "players", () => topicB++);
    await flush();
    const source = w.sources[0]!;
    source.emit("hello", hello("100"));
    await flush();
    expect([everythingA, everythingB]).toEqual([0, 0]);
    source.emit("hello", hello("200"));
    await flush();
    expect([everythingA, everythingB, topicB]).toEqual([1, 1, 1]);
  });

  test("a hint for every module refetches everything", async () => {
    const w = world();
    const [a] = open(w, 1);
    let everything = 0;
    a?.onEverything(() => everything++);
    await flush();
    w.sources[0]!.emit("change", { module: "*", topic: "*", subject: "*" });
    await flush();
    expect(everything).toBe(1);
  });

  test("when the leader closes, the next tab takes the lock and opens the stream", async () => {
    const w = world();
    const [a, b] = open(w, 2);
    await flush();
    expect(b?.leader).toBe(false);
    a?.stop();
    hubs = hubs.filter((h) => h !== a);
    await flush();
    expect(w.sources[0]?.closed).toBe(true);
    expect(b?.leader).toBe(true);
    expect(w.sources).toHaveLength(2);
  });

  test("stream state is shared, and a 401 signs every tab out", async () => {
    const w = world();
    const [a, b] = open(w, 2);
    const statesB: StreamState[] = [];
    b?.onState((s) => statesB.push(s));
    await flush();
    const source = w.sources[0]!;
    source.open();
    await flush();
    expect(a?.state).toBe("live");
    expect(b?.state).toBe("live");
    source.fail(false);
    await flush();
    expect(b?.state).toBe("reconnecting");
    w.signedIn = false;
    source.fail(true);
    await flush();
    expect(a?.state).toBe("signed-out");
    expect(b?.state).toBe("signed-out");
    expect(statesB).toEqual(["live", "reconnecting", "signed-out"]);
    expect(w.sources).toHaveLength(1);
  });

  test("a closed stream that is still signed in is reopened after a back-off", async () => {
    const w = world();
    open(w, 1);
    await flush();
    w.sources[0]!.open();
    w.sources[0]!.fail(true);
    await flush();
    expect(w.sources).toHaveLength(1);
    await vi.advanceTimersByTimeAsync(1000);
    expect(w.sources).toHaveLength(2);
  });

  test("a follower that signs in asks the leader to reopen", async () => {
    const w = world();
    const [a, b] = open(w, 2);
    await flush();
    w.signedIn = false;
    w.sources[0]!.fail(true);
    await flush();
    expect(a?.state).toBe("signed-out");
    w.signedIn = true;
    b?.restart();
    await flush();
    expect(w.sources).toHaveLength(2);
    w.sources[1]!.open();
    await flush();
    expect(b?.state).toBe("live");
  });

  test("without navigator.locks or BroadcastChannel a tab streams alone", async () => {
    const sources: FakeSource[] = [];
    const hub = new RealtimeHub({
      source: (url) => {
        const s = new FakeSource(url);
        sources.push(s);
        return s;
      },
      signedIn: () => Promise.resolve(true),
    });
    hubs.push(hub);
    hub.start();
    expect(hub.leader).toBe(true);
    expect(sources).toHaveLength(1);
  });
});
