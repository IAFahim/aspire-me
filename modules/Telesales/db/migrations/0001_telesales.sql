-- Telesales: campaigns, leads with a lease-based queue, calls, and an audit of acting as another agent.
--
-- Times are timestamptz written by the application from its clock; nothing here reads now(), so the queue
-- compares leases only against the time the application passes in. Keys are UUIDv7 from the application.
-- Run as telesales_owner by Platform.Migrate; telesales_app only gets SELECT/INSERT/UPDATE/DELETE.

CREATE TABLE campaigns (
    id         uuid        PRIMARY KEY,
    name       text        NOT NULL CHECK (char_length(name) BETWEEN 1 AND 100 AND name = btrim(name)),
    active     boolean     NOT NULL DEFAULT true,
    created_at timestamptz NOT NULL
);

CREATE UNIQUE INDEX ux_campaigns_name ON campaigns (lower(name));
CREATE INDEX ix_campaigns_list ON campaigns (created_at, id);

CREATE TABLE leads (
    id             uuid        PRIMARY KEY,
    campaign_id    uuid        NOT NULL REFERENCES campaigns (id),
    name           text        NOT NULL CHECK (char_length(name) BETWEEN 1 AND 100),
    company        text        NULL CHECK (char_length(company) BETWEEN 1 AND 100),
    phone          text        NOT NULL CHECK (phone ~ '^[0-9+() -]{3,32}$'),
    status         text        NOT NULL DEFAULT 'new' CHECK (status IN ('new', 'contacted', 'callback', 'won', 'lost')),
    callback_at    timestamptz NULL,
    held_by        text        NULL CHECK (char_length(held_by) BETWEEN 1 AND 64),
    lease_until    timestamptz NULL,
    last_called_at timestamptz NULL,
    created_at     timestamptz NOT NULL,
    CONSTRAINT callback_has_time CHECK ((status = 'callback') = (callback_at IS NOT NULL)),
    CONSTRAINT lease_is_whole CHECK ((held_by IS NULL) = (lease_until IS NULL))
);

CREATE INDEX ix_leads_list ON leads (created_at, id);
CREATE INDEX ix_leads_campaign ON leads (campaign_id, created_at, id);
CREATE INDEX ix_leads_held ON leads (held_by, lease_until) WHERE held_by IS NOT NULL;

-- The queue: only open leads are ever picked. Due callbacks come first (by callback time), then new and
-- contacted leads, least recently called first.
CREATE INDEX ix_leads_queue ON leads (campaign_id, callback_at, last_called_at NULLS FIRST, created_at, id)
    WHERE status IN ('new', 'contacted', 'callback');

CREATE TABLE calls (
    id               uuid        PRIMARY KEY,
    lead_id          uuid        NOT NULL REFERENCES leads (id),
    agent            text        NOT NULL CHECK (char_length(agent) BETWEEN 1 AND 64),
    outcome          text        NOT NULL CHECK (outcome IN ('no-answer', 'connected', 'callback', 'won', 'lost')),
    duration_seconds integer     NOT NULL CHECK (duration_seconds BETWEEN 0 AND 86400),
    notes            text        NULL CHECK (char_length(notes) <= 2000),
    callback_at      timestamptz NULL,
    created_at       timestamptz NOT NULL,
    CONSTRAINT callback_has_time CHECK ((outcome = 'callback') = (callback_at IS NOT NULL))
);

CREATE INDEX ix_calls_list ON calls (created_at, id);
CREATE INDEX ix_calls_lead ON calls (lead_id, created_at, id);
CREATE INDEX ix_calls_agent ON calls (agent, created_at, id);

-- Every use of "acting as another agent" (?agent, --agent, the agent argument of a tool).
CREATE TABLE acting_audit (
    id         uuid        PRIMARY KEY,
    actor      text        NOT NULL CHECK (char_length(actor) BETWEEN 1 AND 64),
    as_agent   text        NOT NULL CHECK (char_length(as_agent) BETWEEN 1 AND 64),
    action     text        NOT NULL CHECK (action IN ('next', 'card', 'log-call')),
    subject    text        NULL,
    created_at timestamptz NOT NULL,
    CONSTRAINT not_yourself CHECK (actor <> as_agent)
);

CREATE INDEX ix_acting_audit_list ON acting_audit (created_at, id);

-- Migrate grants the app DML on every table after each run, so the audit is made append-only here, by its
-- owner: the app can insert and read it, but an UPDATE or DELETE fails.
CREATE FUNCTION acting_audit_append_only() RETURNS trigger
    LANGUAGE plpgsql AS
$$
BEGIN
    RAISE EXCEPTION 'acting_audit is append-only' USING ERRCODE = 'insufficient_privilege';
END
$$;

CREATE TRIGGER acting_audit_append_only
    BEFORE UPDATE OR DELETE ON acting_audit
    FOR EACH STATEMENT EXECUTE FUNCTION acting_audit_append_only();
