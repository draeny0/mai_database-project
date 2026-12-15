-- Операционные показатели филиалов. Отделение без счетов сохраняется.
SELECT b.name AS "Отделение",count(a.id) AS "Счетов",
       count(CASE WHEN a.status='blocked' THEN 1 END) AS "Заблокировано",
       coalesce(sum(a.amount),0) AS "Остаток, ₽",
       round(avg(CASE WHEN a.status='active' THEN a.amount END),2) AS "Средний активный, ₽"
FROM branches b LEFT JOIN account_list a ON a.branch_id=b.id
GROUP BY b.id ORDER BY 4 DESC,b.id
