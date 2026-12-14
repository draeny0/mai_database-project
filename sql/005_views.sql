CREATE VIEW account_list AS
SELECT a.id,a.branch_id,b.name AS branch,h.client_id,c.full_name,a.status,a.opened_at,
       a.closed_at,v.amount
FROM accounts a JOIN branches b ON b.id=a.branch_id
JOIN holders h ON h.account_id=a.id AND h.authority='owner'
JOIN clients c ON c.id=h.client_id JOIN balances v ON v.account_id=a.id;
