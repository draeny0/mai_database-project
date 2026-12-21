BEGIN;
SET LOCAL search_path = bank, pg_catalog;

SELECT id, full_name, amount
FROM account_list
WHERE id IN (5, 6)
ORDER BY id;

SELECT pay('transfer', 5, 6, 300.00, 'Пример для защиты', '11a80728-6009-44f4-bcb1-000000000300') AS operation_id;

SELECT e.operation_id, e.account_id, e.delta, sum(e.delta) OVER () AS total
FROM entries e
JOIN operations o ON o.id = e.operation_id
WHERE o.request_id = '11a80728-6009-44f4-bcb1-000000000300'
ORDER BY e.delta;

SELECT id, full_name, amount
FROM account_list
WHERE id IN (5, 6)
ORDER BY id;

ROLLBACK;
SELECT id, full_name, amount
FROM bank.account_list
WHERE id IN (5, 6)
ORDER BY id;
