-- Повторные переводы между одной парой счетов без отменённых переводов.
SELECT j.src AS "Откуда",j.dst AS "Куда",count(*) AS "Переводов",
       sum(j.amount) AS "Всего, ₽",round(avg(j.amount),2) AS "Средний, ₽"
FROM journal j WHERE j.kind='transfer' AND j.reversed_by IS NULL
GROUP BY j.src,j.dst HAVING count(*)>=2 ORDER BY 4 DESC,1,2
