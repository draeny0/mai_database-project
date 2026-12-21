SELECT
    a.id AS "Счёт",
    a.full_name AS "Владелец",
    a.branch AS "Отделение",
    a.amount AS "Остаток, ₽"
FROM account_list a
WHERE a.status = 'active'
    AND EXISTS (
        SELECT FROM cards c
        WHERE c.account_id = a.id
            AND c.status = 'blocked'
    )
ORDER BY a.amount DESC, a.id
