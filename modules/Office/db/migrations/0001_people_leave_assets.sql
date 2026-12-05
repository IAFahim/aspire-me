-- Office: people, leave and assets. Keys are UUIDv7 made by the host; times come from its clock.
-- Account names are the cross-module key and never change, so other tables refer to them directly.

CREATE TABLE people (
    id           uuid        PRIMARY KEY,
    account      text        NOT NULL UNIQUE CHECK (account ~ '^[A-Za-z0-9._-]{1,64}$'),
    display_name text        NOT NULL CHECK (length(display_name) BETWEEN 1 AND 100 AND display_name = btrim(display_name)),
    team         text        NOT NULL CHECK (length(team) BETWEEN 1 AND 64 AND team = btrim(team)),
    email        text        NOT NULL CHECK (length(email) <= 254 AND email ~ '^[^@[:space:]]+@[^@[:space:]]+\.[^@[:space:]]+$'),
    created_at   timestamptz NOT NULL
);

CREATE INDEX people_by_created ON people (created_at, id);
CREATE INDEX people_by_team ON people (team, created_at, id);

CREATE TABLE leaves (
    id         uuid        PRIMARY KEY,
    account    text        NOT NULL REFERENCES people (account),
    from_date  date        NOT NULL,
    to_date    date        NOT NULL,
    kind       text        NOT NULL CHECK (kind IN ('holiday', 'sick', 'other')),
    note       text        CHECK (length(note) BETWEEN 1 AND 200),
    status     text        NOT NULL CHECK (status IN ('pending', 'approved', 'declined')),
    decided_by text,
    decided_at timestamptz,
    created_at timestamptz NOT NULL,
    CHECK (from_date <= to_date),
    CHECK (to_date - from_date < 366),
    CHECK ((status = 'pending') = (decided_at IS NULL)),
    CHECK ((decided_at IS NULL) = (decided_by IS NULL))
);

CREATE INDEX leaves_by_created ON leaves (created_at, id);
CREATE INDEX leaves_by_account ON leaves (account, created_at, id);
CREATE INDEX leaves_approved_by_day ON leaves (from_date, to_date) WHERE status = 'approved';

CREATE TABLE assets (
    id         uuid        PRIMARY KEY,
    tag        text        NOT NULL UNIQUE CHECK (tag ~ '^[A-Za-z0-9._-]{1,32}$'),
    kind       text        NOT NULL CHECK (kind IN ('laptop', 'phone')),
    created_at timestamptz NOT NULL
);

CREATE INDEX assets_by_created ON assets (created_at, id);

CREATE TABLE assignments (
    id          uuid        PRIMARY KEY,
    asset_id    uuid        NOT NULL REFERENCES assets (id),
    account     text        NOT NULL REFERENCES people (account),
    assigned_at timestamptz NOT NULL,
    returned_at timestamptz,
    CHECK (returned_at IS NULL OR returned_at >= assigned_at)
);

-- At most one open assignment per asset, whatever the callers do at the same time.
CREATE UNIQUE INDEX assignments_one_open_per_asset ON assignments (asset_id) WHERE returned_at IS NULL;
CREATE INDEX assignments_by_asset ON assignments (asset_id, assigned_at, id);
CREATE INDEX assignments_by_account ON assignments (account);
