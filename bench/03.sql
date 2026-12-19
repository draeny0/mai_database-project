-- Проверка суточного лимита
SELECT coalesce(-sum(e.delta),0) FROM operations o
JOIN entries e ON e.operation_id=o.id AND e.account_id=505
WHERE o.card_id=101 AND o.booked_at>='2025-01-01 00:00+03' AND o.booked_at<'2025-01-02 00:00+03'
