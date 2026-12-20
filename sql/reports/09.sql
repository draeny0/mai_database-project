-- Сверка: при корректной работе строк нет.
SELECT account_id AS "Счёт",amount AS "Сохранено, ₽",calculated AS "По журналу, ₽",
       difference AS "Расхождение, ₽"
FROM reconciliation WHERE difference<>0 ORDER BY account_id
