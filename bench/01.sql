SELECT e.operation_id, o.booked_at, o.memo, e.delta
FROM (
    SELECT operation_id, delta
    FROM entries
    WHERE account_id = 512
    ORDER BY operation_id DESC
    LIMIT 11
) e
JOIN operations o ON o.id = e.operation_id
ORDER BY e.operation_id DESC
