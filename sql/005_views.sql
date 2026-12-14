CREATE VIEW account_list AS
SELECT a.id,a.branch_id,b.name AS branch,h.client_id,c.full_name,a.status,a.opened_at,
       a.closed_at,v.amount
FROM accounts a JOIN branches b ON b.id=a.branch_id
JOIN holders h ON h.account_id=a.id AND h.authority='owner'
JOIN clients c ON c.id=h.client_id JOIN balances v ON v.account_id=a.id;

CREATE VIEW journal AS
SELECT o.id,o.kind,o.booked_at,o.memo,o.card_id,o.original_id,r.id AS reversed_by,
       d.account_id AS src,p.account_id AS dst,p.delta AS amount
FROM operations o JOIN entries d ON d.operation_id=o.id AND d.delta<0
JOIN entries p ON p.operation_id=o.id AND p.delta>0
LEFT JOIN operations r ON r.original_id=o.id;
