-- Пакет новых операций. Отрицательные номера не пересекаются с тестовыми данными.
INSERT INTO operations(id,kind,booked_at,memo,card_id)
SELECT -id,kind,now(),'Проверка записи',card_id
FROM operations WHERE id BETWEEN 1 AND 1000
