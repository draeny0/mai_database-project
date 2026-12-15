-- Комплексный отчёт. Месячное движение средств и изменение чистого притока.
-- Заполняем календарные пропуски нулями, чтобы LAG означал именно предыдущий месяц.
WITH RECURSIVE months AS (
 -- От первого месяца до последнего с шагом в один месяц (лекция 4).
 SELECT min(month) AS month, max(month) AS last_month, max(refreshed_at) AS stamp
 FROM branch_month
 UNION ALL
 SELECT (month + interval '1 month')::date, last_month, stamp
 FROM months WHERE month < last_month
), flows AS (
 -- Каждое отделение получает строку для каждого месяца, даже без движений.
 SELECT b.id,b.name,c.month,c.stamp,coalesce(m.incoming,0) incoming,
        coalesce(m.outgoing,0) outgoing,coalesce(m.net,0) net
 FROM branches b CROSS JOIN months c
 LEFT JOIN branch_month m ON m.branch_id=b.id AND m.month=c.month
 WHERE c.month IS NOT NULL
), trends AS (
 SELECT *,lag(net) OVER (PARTITION BY id ORDER BY month) prev FROM flows
)
SELECT month AS "Месяц",name AS "Отделение",incoming AS "Приход, ₽",outgoing AS "Расход, ₽",
       net AS "Приток, ₽",net-prev AS "Изменение, ₽",stamp AS "Снимок"
FROM trends ORDER BY month DESC,id
