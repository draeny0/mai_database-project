-- История по каждому клиентскому счёту, включая первое движение.
SELECT a.id AS "Счёт",o.id AS "Операция",o.booked_at AS "Проведена",
       lag(o.booked_at) OVER (PARTITION BY a.id ORDER BY o.booked_at,o.id) AS "Предыдущая",
       e.delta AS "Изменение, ₽",
       sum(e.delta) OVER (PARTITION BY a.id ORDER BY o.booked_at,o.id) AS "Остаток, ₽"
FROM entries e JOIN operations o ON o.id=e.operation_id JOIN account_list a ON a.id=e.account_id
ORDER BY a.id,o.booked_at,o.id
