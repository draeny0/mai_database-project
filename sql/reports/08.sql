WITH sent AS (
    SELECT src, sum(amount) AS total, count(*) AS cnt
    FROM journal
    WHERE kind = 'transfer'
        AND reversed_by IS NULL
    GROUP BY src
), portfolio AS (
    SELECT
        a.branch_id,
        a.branch,
        a.id,
        a.full_name,
        coalesce(s.total, 0) AS total,
        coalesce(s.cnt, 0) AS cnt
    FROM account_list a
    LEFT JOIN sent s ON s.src = a.id
), rated AS (
    SELECT *, rank() OVER (PARTITION BY branch_id ORDER BY total DESC) AS place, sum(total) OVER (PARTITION BY branch_id) AS gross FROM portfolio
)
SELECT
    branch AS "Отделение",
    place AS "Место",
    id AS "Счёт",
    full_name AS "Клиент",
    cnt AS "Переводов",
    total AS "Сумма, ₽",
    gross AS "В отделении, ₽",
    round(total * 100 / nullif(gross, 0), 2) AS "Доля, %"
FROM rated
ORDER BY branch_id, place, id
