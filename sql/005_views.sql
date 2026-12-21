CREATE VIEW account_list AS
SELECT
    a.id,
    a.branch_id,
    b.name AS branch,
    h.client_id,
    c.full_name,
    a.status,
    a.opened_at,
    a.closed_at,
    v.amount
FROM accounts a
JOIN branches b ON b.id = a.branch_id
JOIN holders h ON h.account_id = a.id
    AND h.authority = 'owner'
JOIN clients c ON c.id = h.client_id
JOIN balances v ON v.account_id = a.id;

CREATE VIEW journal AS
SELECT
    o.id,
    o.kind,
    o.booked_at,
    o.memo,
    o.card_id,
    o.original_id,
    r.id AS reversed_by,
    d.account_id AS src,
    p.account_id AS dst,
    p.delta AS amount
FROM operations o
JOIN entries d ON d.operation_id = o.id
    AND d.delta < 0
JOIN entries p ON p.operation_id = o.id
    AND p.delta > 0
LEFT JOIN operations r ON r.original_id = o.id;

CREATE VIEW reconciliation AS
SELECT
    b.account_id,
    b.amount,
    coalesce(sum(e.delta), 0) AS calculated,
    b.amount - coalesce(sum(e.delta), 0) AS difference
FROM balances b
LEFT JOIN entries e ON e.account_id = b.account_id
GROUP BY b.account_id, b.amount;

CREATE MATERIALIZED VIEW branch_month AS
SELECT
    a.branch_id,
    date_trunc('month', o.booked_at AT TIME ZONE 'Europe/Moscow')::date AS month,
    count(*) AS movements,
    sum(greatest(e.delta, 0)) AS incoming,
    sum(greatest(-e.delta, 0)) AS outgoing,
    sum(e.delta) AS net,
    now() AS refreshed_at
FROM entries e
JOIN accounts a ON a.id = e.account_id
JOIN operations o ON o.id = e.operation_id
WHERE a.kind = 'checking'
GROUP BY a.branch_id, 2;

CREATE UNIQUE INDEX branch_month_key
    ON branch_month (branch_id, month);

CREATE FUNCTION refresh_stats()
RETURNS void
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog, bank, pg_temp
AS $$
BEGIN
    REFRESH MATERIALIZED VIEW branch_month;
END $$;

REVOKE ALL ON ALL FUNCTIONS IN SCHEMA bank FROM PUBLIC;

GRANT USAGE ON SCHEMA bank TO bank_app;

GRANT SELECT ON branches, clients, documents, holders, cards, account_list, journal,
                reconciliation, branch_month, entries, operations TO bank_app;

GRANT UPDATE (full_name, phone, born), DELETE ON clients TO bank_app;

GRANT UPDATE (number, issued_on) ON documents TO bank_app;

GRANT EXECUTE ON FUNCTION register_client, open_account, issue_card, change_account,
                          change_card, pay, reverse_payment, refresh_stats TO bank_app;
