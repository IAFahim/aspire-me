namespace Telesales.Postgres;

static class Sql
{
    public const string LeadColumns = "id, campaign_id, name, company, phone, status, callback_at, held_by, lease_until, last_called_at, created_at";

    public const string CallColumns = "id, lead_id, agent, outcome, duration_seconds, notes, callback_at, created_at";

    public const string CampaignColumns = "id, name, active, created_at";

    public const string AuditColumns = "id, actor, as_agent, action, subject, created_at";

    public const string Campaigns = "SELECT " + CampaignColumns + " FROM campaigns ORDER BY created_at, id";

    public const string Campaign = "SELECT " + CampaignColumns + " FROM campaigns WHERE id = @id";

    public const string AddCampaign =
        "INSERT INTO campaigns (id, name, active, created_at) VALUES (@id, @name, @active, @at) RETURNING " + CampaignColumns;

    public const string SetCampaign =
        "UPDATE campaigns SET name = @name, active = @active WHERE id = @id RETURNING " + CampaignColumns;

    public const string Leads = "SELECT " + LeadColumns + """
         FROM leads
        WHERE (@campaign IS NULL OR campaign_id = @campaign)
          AND (@status IS NULL OR status = @status)
          AND (@after IS NULL OR (created_at, id) > (SELECT a.created_at, a.id FROM leads a WHERE a.id = @after))
        ORDER BY created_at, id
        LIMIT @limit
        """;

    public const string Lead = "SELECT " + LeadColumns + " FROM leads WHERE id = @id";

    public const string AddLead = "INSERT INTO leads (id, campaign_id, name, company, phone, status, created_at) " +
        "SELECT @id, @campaign, @name, @company, @phone, 'new', @at WHERE EXISTS (SELECT FROM campaigns WHERE id = @campaign) RETURNING " + LeadColumns;

    public const string EditLead = "UPDATE leads SET name = @name, company = @company, phone = @phone WHERE id = @id RETURNING " + LeadColumns;

    public const string LockAgent = "SELECT count(*) FROM (SELECT pg_advisory_xact_lock(hashtextextended('telesales.agent:' || @agent, 0))) AS agent_lock";

    public const string Next = """
        WITH mine AS (
            SELECT id FROM leads
            WHERE held_by = @agent AND lease_until > @now
            ORDER BY lease_until DESC, id
            LIMIT 1
        ), pick AS (
            SELECT l.id FROM leads l
            JOIN campaigns c ON c.id = l.campaign_id
            WHERE NOT EXISTS (SELECT FROM mine)
              AND c.active
              AND (@campaign IS NULL OR l.campaign_id = @campaign)
              AND l.status IN ('new', 'contacted', 'callback')
              AND (l.status <> 'callback' OR l.callback_at <= @now)
              AND (l.lease_until IS NULL OR l.lease_until <= @now)
            ORDER BY (l.status = 'callback') DESC, l.callback_at, l.last_called_at NULLS FIRST, l.created_at, l.id
            LIMIT 1
            FOR UPDATE OF l SKIP LOCKED
        ), taken AS (
            UPDATE leads l SET held_by = @agent, lease_until = @until
            FROM pick WHERE l.id = pick.id
            RETURNING l.*
        )
        SELECT
        """ + " " + LeadColumns + " FROM taken UNION ALL SELECT " + LeadColumns + " FROM leads WHERE id IN (SELECT id FROM mine)";

    public const string Held = "SELECT " + LeadColumns + " FROM leads WHERE held_by = @agent AND lease_until > @now ORDER BY lease_until DESC, id LIMIT 1";

    public const string Log = """
        WITH done AS (
            UPDATE leads
               SET status = @status, callback_at = @callback, held_by = NULL, lease_until = NULL, last_called_at = @at
             WHERE id = @lead AND held_by = @agent AND lease_until > @at
            RETURNING *
        ), logged AS (
            INSERT INTO calls (id, lead_id, agent, outcome, duration_seconds, notes, callback_at, created_at)
            SELECT @id, done.id, @agent, @outcome, @seconds, @notes, @callback, @at FROM done
        )
        SELECT
        """ + " " + LeadColumns + " FROM done";

    public const string Calls = "SELECT " + CallColumns + """
         FROM calls
        WHERE (@lead IS NULL OR lead_id = @lead)
          AND (@agent IS NULL OR agent = @agent)
          AND (@from IS NULL OR created_at >= @from)
          AND (@to IS NULL OR created_at < @to)
          AND (@after IS NULL OR (created_at, id) > (SELECT a.created_at, a.id FROM calls a WHERE a.id = @after))
        ORDER BY created_at, id
        LIMIT @limit
        """;

    public const string History = "SELECT " + CallColumns + " FROM calls WHERE lead_id = @lead ORDER BY created_at DESC, id DESC LIMIT @take";

    public const string PanelCalls = "SELECT agent, outcome, created_at, duration_seconds FROM calls WHERE created_at >= @from AND created_at < @to";

    public const string CallbacksDue = "SELECT count(*) FROM leads WHERE status = 'callback' AND callback_at < @to";

    public const string Audit = "INSERT INTO acting_audit (" + AuditColumns + ") VALUES (@id, @actor, @agent, @action, @subject, @at)";

    public const string AuditEntries = "SELECT " + AuditColumns + """
         FROM acting_audit
        WHERE (@after IS NULL OR (created_at, id) > (SELECT a.created_at, a.id FROM acting_audit a WHERE a.id = @after))
        ORDER BY created_at, id
        LIMIT @limit
        """;
}
