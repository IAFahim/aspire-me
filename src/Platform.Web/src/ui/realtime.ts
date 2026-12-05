export type StreamState = "connecting" | "live" | "reconnecting" | "signed-out" | "stopped";

export interface Hint {
  module: string;
  topic: string;
  subject: string;
}

export type HintKind = "hello" | "change";

type Wire =
  | { kind: "event"; type: HintKind; hint: Hint }
  | { kind: "state"; state: StreamState }
  | { kind: "epoch"; epoch: string }
  | { kind: "restart" }
  | { kind: "ask" };

export interface ChannelLike {
  postMessage(message: unknown): void;
  close(): void;
  onmessage: ((event: { data: unknown }) => void) | null;
}

export interface SourceLike {
  readonly readyState: number;
  onopen: (() => void) | null;
  onerror: (() => void) | null;
  addEventListener(type: string, listener: (event: { data: string }) => void): void;
  close(): void;
}

export interface LocksLike {
  request(name: string, callback: () => Promise<void>): Promise<unknown>;
}

export interface RealtimeDeps {
  locks?: LocksLike | undefined;
  channel?: ((name: string) => ChannelLike) | undefined;
  source: (url: string) => SourceLike;
  signedIn: () => Promise<boolean>;
  url?: string;
  debounceMs?: number;
}

const CLOSED = 2;
const lockName = "plat-events";
const channelName = "plat-events";

type ChangeListener = (hints: Hint[]) => void;

export class RealtimeHub {
  readonly #deps: RealtimeDeps;
  readonly #debounceMs: number;
  #channel: ChannelLike | undefined;
  #source: SourceLike | undefined;
  #release: (() => void) | undefined;
  #leader = false;
  #running = false;
  #epoch: string | undefined;
  #state: StreamState = "stopped";
  #wasLive = false;
  #retry = 0;
  #retryTimer: ReturnType<typeof setTimeout> | undefined;
  readonly #pending = new Map<string, { timer: ReturnType<typeof setTimeout>; hints: Hint[] }>();
  readonly #changes = new Map<string, Set<ChangeListener>>();
  readonly #raw = new Set<(hint: Hint) => void>();
  readonly #states = new Set<(state: StreamState) => void>();
  readonly #everything = new Set<() => void>();

  constructor(deps: RealtimeDeps) {
    this.#deps = deps;
    this.#debounceMs = deps.debounceMs ?? 200;
  }

  get state(): StreamState {
    return this.#state;
  }

  get leader(): boolean {
    return this.#leader;
  }

  start(): void {
    if (this.#running) return;
    this.#running = true;
    this.#setState("connecting", false);
    this.#channel = this.#deps.channel?.(channelName);
    if (this.#channel !== undefined) this.#channel.onmessage = (event) => this.#receive(event.data as Wire);
    this.#post({ kind: "ask" });
    const locks = this.#deps.locks;
    if (locks === undefined) {
      this.#lead();
      return;
    }
    void locks.request(lockName, () => {
      if (!this.#running) return Promise.resolve();
      this.#lead();
      return new Promise<void>((resolve) => {
        this.#release = resolve;
      });
    });
  }

  stop(): void {
    this.#running = false;
    this.#closeSource();
    this.#leader = false;
    this.#release?.();
    this.#release = undefined;
    this.#channel?.close();
    this.#channel = undefined;
    for (const pending of this.#pending.values()) clearTimeout(pending.timer);
    this.#pending.clear();
    this.#setState("stopped", false);
  }

  restart(): void {
    if (this.#leader) this.#open();
    else this.#post({ kind: "restart" });
  }

  onState(listener: (state: StreamState) => void): () => void {
    this.#states.add(listener);
    return () => this.#states.delete(listener);
  }

  onEvent(listener: (hint: Hint) => void): () => void {
    this.#raw.add(listener);
    return () => this.#raw.delete(listener);
  }

  onEverything(listener: () => void): () => void {
    this.#everything.add(listener);
    return () => this.#everything.delete(listener);
  }

  onChange(module: string, topic: string, listener: ChangeListener): () => void {
    const key = `${module}/${topic}`;
    const set = this.#changes.get(key) ?? new Set<ChangeListener>();
    set.add(listener);
    this.#changes.set(key, set);
    return () => {
      set.delete(listener);
      if (set.size === 0) this.#changes.delete(key);
    };
  }

  #lead(): void {
    this.#leader = true;
    this.#open();
  }

  #open(): void {
    this.#closeSource();
    this.#setState(this.#wasLive ? "reconnecting" : "connecting", true);
    const source = this.#deps.source(this.#deps.url ?? "/api/events");
    this.#source = source;
    source.onopen = () => this.#live();
    source.onerror = () => void this.#failed(source);
    source.addEventListener("hello", (event) => this.#relay("hello", event.data));
    source.addEventListener("change", (event) => this.#relay("change", event.data));
    source.addEventListener("ping", () => this.#live());
  }

  #closeSource(): void {
    if (this.#retryTimer !== undefined) clearTimeout(this.#retryTimer);
    this.#retryTimer = undefined;
    this.#source?.close();
    this.#source = undefined;
  }

  #live(): void {
    this.#retry = 0;
    this.#wasLive = true;
    this.#setState("live", true);
  }

  async #failed(source: SourceLike): Promise<void> {
    if (source !== this.#source) return;
    if (source.readyState !== CLOSED) {
      this.#setState("reconnecting", true);
      return;
    }
    const signedIn = await this.#deps.signedIn().catch(() => true);
    if (source !== this.#source) return;
    if (!signedIn) {
      this.#closeSource();
      this.#setState("signed-out", true);
      return;
    }
    this.#setState("reconnecting", true);
    const delay = Math.min(15000, 1000 * 2 ** this.#retry++);
    this.#retryTimer = setTimeout(() => this.#open(), delay);
  }

  #relay(type: HintKind, data: string): void {
    let hint: Hint;
    try {
      hint = JSON.parse(data) as Hint;
    } catch {
      return;
    }
    if (type === "hello") this.#live();
    this.#post({ kind: "event", type, hint });
    this.#deliver(type, hint);
  }

  #receive(message: Wire): void {
    switch (message.kind) {
      case "event":
        this.#deliver(message.type, message.hint);
        break;
      case "state":
        if (!this.#leader) this.#setState(message.state, false);
        break;
      case "epoch":
        if (!this.#leader && this.#epoch === undefined) this.#epoch = message.epoch;
        break;
      case "restart":
        if (this.#leader) this.#open();
        break;
      case "ask":
        if (this.#leader) {
          this.#post({ kind: "state", state: this.#state });
          if (this.#epoch !== undefined) this.#post({ kind: "epoch", epoch: this.#epoch });
        }
        break;
    }
  }

  #deliver(type: HintKind, hint: Hint): void {
    if (type === "hello") {
      const known = this.#epoch !== undefined;
      this.#epoch = hint.subject;
      if (known) this.#refetchEverything();
      return;
    }
    for (const listener of this.#raw) listener(hint);
    if (hint.module === "*") {
      this.#refetchEverything();
      return;
    }
    this.#debounce(`${hint.module}/${hint.topic}`, hint);
  }

  #debounce(key: string, hint: Hint): void {
    const pending = this.#pending.get(key);
    if (pending !== undefined) clearTimeout(pending.timer);
    const hints = [...(pending?.hints ?? []), hint];
    const timer = setTimeout(() => {
      this.#pending.delete(key);
      this.#fire(key, hints);
    }, this.#debounceMs);
    this.#pending.set(key, { timer, hints });
  }

  #fire(key: string, hints: Hint[]): void {
    const module = key.slice(0, key.indexOf("/"));
    for (const target of [key, `${module}/*`]) {
      for (const listener of this.#changes.get(target) ?? []) listener(hints);
    }
  }

  #refetchEverything(): void {
    for (const pending of this.#pending.values()) clearTimeout(pending.timer);
    this.#pending.clear();
    for (const listener of this.#everything) listener();
    for (const set of this.#changes.values()) for (const listener of set) listener([]);
  }

  #post(message: Wire): void {
    this.#channel?.postMessage(message);
  }

  #setState(state: StreamState, broadcast: boolean): void {
    const changed = state !== this.#state;
    this.#state = state;
    if (broadcast && this.#leader) this.#post({ kind: "state", state });
    if (changed) for (const listener of this.#states) listener(state);
  }
}

export function browserHub(): RealtimeHub {
  const locks = typeof navigator !== "undefined" && "locks" in navigator ? (navigator.locks as unknown as LocksLike) : undefined;
  return new RealtimeHub({
    locks,
    channel: typeof BroadcastChannel === "undefined" ? undefined : (name) => new BroadcastChannel(name) as unknown as ChannelLike,
    source: (url) => new EventSource(url, { withCredentials: true }) as unknown as SourceLike,
    signedIn: async () => (await fetch("/api/platform", { credentials: "same-origin" })).status !== 401,
  });
}
