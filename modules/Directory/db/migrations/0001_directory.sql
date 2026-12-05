CREATE TABLE ous (
    id          uuid        PRIMARY KEY,
    path        text        NOT NULL UNIQUE,
    parent      text        REFERENCES ous (path) ON DELETE RESTRICT,
    description text        NOT NULL DEFAULT '',
    created_at  timestamptz NOT NULL,
    CONSTRAINT ous_path CHECK (path = '' OR path ~ '^[a-z0-9][a-z0-9._-]{0,63}(/[a-z0-9][a-z0-9._-]{0,63}){0,15}$'),
    CONSTRAINT ous_parent CHECK ((path = '') = (parent IS NULL)),
    CONSTRAINT ous_description CHECK (length(description) <= 200)
);

INSERT INTO ous (id, path, parent, description, created_at) VALUES (uuidv7(), '', NULL, 'The domain root', now());

CREATE TABLE users (
    id                  uuid        PRIMARY KEY,
    account             text        NOT NULL UNIQUE,
    display_name        text        NOT NULL,
    mail                text,
    ou                  text        NOT NULL REFERENCES ous (path) ON DELETE RESTRICT,
    enabled             boolean     NOT NULL DEFAULT true,
    password_iterations integer     NOT NULL,
    password_salt       bytea       NOT NULL,
    password_hash       bytea       NOT NULL,
    failures            integer     NOT NULL DEFAULT 0,
    first_failure       timestamptz,
    locked_until        timestamptz,
    created_at          timestamptz NOT NULL,
    CONSTRAINT users_account CHECK (account ~ '^[a-z0-9][a-z0-9._-]{0,19}$'),
    CONSTRAINT users_display_name CHECK (length(display_name) BETWEEN 1 AND 128),
    CONSTRAINT users_mail CHECK (mail IS NULL OR (length(mail) <= 254 AND mail ~ '^[^@[:space:]]+@[^@[:space:]]+$')),
    CONSTRAINT users_iterations CHECK (password_iterations >= 100000),
    CONSTRAINT users_salt CHECK (length(password_salt) = 16),
    CONSTRAINT users_hash CHECK (length(password_hash) = 32),
    CONSTRAINT users_failures CHECK (failures >= 0)
);

CREATE INDEX users_ou ON users (ou);
CREATE INDEX users_created ON users (created_at, id);

CREATE TABLE groups (
    id          uuid        PRIMARY KEY,
    name        text        NOT NULL UNIQUE,
    ou          text        NOT NULL REFERENCES ous (path) ON DELETE RESTRICT,
    description text        NOT NULL DEFAULT '',
    created_at  timestamptz NOT NULL,
    CONSTRAINT groups_name CHECK (name ~ '^[a-z0-9][a-z0-9._-]{0,63}$'),
    CONSTRAINT groups_description CHECK (length(description) <= 200)
);

CREATE INDEX groups_ou ON groups (ou);

CREATE TABLE memberships (
    group_id     uuid        NOT NULL REFERENCES groups (id) ON DELETE CASCADE,
    member_user  uuid        REFERENCES users (id) ON DELETE CASCADE,
    member_group uuid        REFERENCES groups (id) ON DELETE CASCADE,
    member_id    uuid        GENERATED ALWAYS AS (coalesce(member_user, member_group)) STORED,
    created_at   timestamptz NOT NULL,
    PRIMARY KEY (group_id, member_id),
    CONSTRAINT memberships_one_member CHECK (num_nonnulls(member_user, member_group) = 1),
    CONSTRAINT memberships_not_self CHECK (member_group IS DISTINCT FROM group_id)
);

CREATE INDEX memberships_member ON memberships (member_id);

CREATE TABLE grants (
    group_id   uuid        NOT NULL REFERENCES groups (id) ON DELETE CASCADE,
    role       text        NOT NULL,
    created_at timestamptz NOT NULL,
    PRIMARY KEY (group_id, role),
    CONSTRAINT grants_role CHECK (role ~ '^[a-z][a-z0-9]{0,30}\.[a-z][a-z0-9-]{0,30}$')
);

CREATE TABLE computers (
    id            uuid        PRIMARY KEY,
    name          text        NOT NULL UNIQUE,
    os            text        NOT NULL,
    ou            text        NOT NULL REFERENCES ous (path) ON DELETE RESTRICT,
    secret_digest text        NOT NULL,
    joined_at     timestamptz NOT NULL,
    last_logon    timestamptz,
    last_user     text,
    CONSTRAINT computers_name CHECK (name ~ '^[A-Z0-9][A-Z0-9-]{0,14}$'),
    CONSTRAINT computers_os CHECK (length(os) BETWEEN 1 AND 64),
    CONSTRAINT computers_secret CHECK (secret_digest ~ '^[0-9a-f]{64}$')
);

CREATE TABLE policies (
    id                  uuid        PRIMARY KEY,
    name                text        NOT NULL UNIQUE,
    min_password_length integer,
    screen_lock_minutes integer,
    usb_storage         boolean,
    wallpaper           text,
    apps                text[],
    created_at          timestamptz NOT NULL,
    updated_at          timestamptz NOT NULL,
    CONSTRAINT policies_name CHECK (name ~ '^[a-z0-9][a-z0-9._-]{0,63}$'),
    CONSTRAINT policies_min_password CHECK (min_password_length BETWEEN 1 AND 128),
    CONSTRAINT policies_screen_lock CHECK (screen_lock_minutes BETWEEN 0 AND 1440),
    CONSTRAINT policies_wallpaper CHECK (wallpaper ~ '^https://' AND length(wallpaper) <= 2048),
    CONSTRAINT policies_apps CHECK (cardinality(apps) BETWEEN 1 AND 32)
);

CREATE TABLE policy_links (
    id         uuid        PRIMARY KEY,
    policy_id  uuid        NOT NULL REFERENCES policies (id) ON DELETE CASCADE,
    ou         text        NOT NULL REFERENCES ous (path) ON DELETE RESTRICT,
    created_at timestamptz NOT NULL,
    UNIQUE (policy_id, ou)
);

CREATE INDEX policy_links_ou ON policy_links (ou);

CREATE TABLE agent_tokens (
    digest     text        PRIMARY KEY,
    account    text        NOT NULL REFERENCES users (account) ON DELETE CASCADE,
    label      text        NOT NULL,
    expires_at timestamptz NOT NULL,
    created_at timestamptz NOT NULL,
    CONSTRAINT agent_tokens_digest CHECK (digest ~ '^[0-9a-f]{64}$'),
    CONSTRAINT agent_tokens_label CHECK (length(label) BETWEEN 1 AND 64)
);

CREATE INDEX agent_tokens_account ON agent_tokens (account, label);

CREATE SCHEMA audit;

CREATE TABLE audit.events (
    id      uuid        PRIMARY KEY,
    at      timestamptz NOT NULL,
    actor   text        NOT NULL,
    action  text        NOT NULL,
    subject text        NOT NULL,
    ok      boolean     NOT NULL,
    CONSTRAINT events_actor CHECK (length(actor) <= 200),
    CONSTRAINT events_action CHECK (length(action) BETWEEN 1 AND 64),
    CONSTRAINT events_subject CHECK (length(subject) <= 400)
);

CREATE INDEX events_at ON audit.events (at, id);

REVOKE ALL ON SCHEMA audit FROM PUBLIC;
GRANT USAGE ON SCHEMA audit TO directory_app;
GRANT SELECT, INSERT ON audit.events TO directory_app;
