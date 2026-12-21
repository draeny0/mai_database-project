SELECT
    a.id AS "Счёт",
    a.full_name AS "Клиент",
    a.branch AS "Отделение",
    a.opened_at::date AS "Открыт"
FROM account_list a
WHERE a.status = 'active'
    AND NOT EXISTS (
        SELECT FROM entries e
        WHERE e.account_id = a.id
    )
ORDER BY a.opened_at, a.id
