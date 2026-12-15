-- Доля отмен по исходному типу, независимо от даты корректировки.
SELECT CASE kind WHEN 'deposit' THEN 'Пополнение' WHEN 'transfer' THEN 'Перевод'
 WHEN 'withdraw' THEN 'Выдача' ELSE 'Банкомат' END AS "Вид",
 count(*) AS "Операций",count(reversed_by) AS "Сторно",
 round(100.0*count(reversed_by)/count(*),2) AS "Отменено, %",
 sum(CASE WHEN reversed_by IS NOT NULL THEN amount ELSE 0 END) AS "Сторнировано, ₽"
FROM journal WHERE kind<>'reversal' GROUP BY kind ORDER BY 4 DESC,1
