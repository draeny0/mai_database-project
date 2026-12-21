SELECT
    a.branch AS "Отделение",
    a.id AS "Счёт",
    a.full_name AS "Клиент",
    a.amount AS "Остаток, ₽"
FROM account_list a
WHERE a.status = 'active'
    AND a.amount > (
        SELECT avg(x.amount)
        FROM account_list x
        WHERE x.status = 'active'
            AND x.branch_id = a.branch_id
    )
ORDER BY a.branch, a.amount DESC, a.id
