SELECT
    o.id,
    o.booked_at,
    o.memo,
    d.account_id,
    p.account_id,
    p.delta,
    r.id AS reversed_by
FROM operations o
JOIN entries d ON d.operation_id = o.id
    AND d.delta < 0
JOIN entries p ON p.operation_id = o.id
    AND p.delta > 0
LEFT JOIN operations r ON r.original_id = o.id
WHERE o.kind = 'transfer'
ORDER BY o.booked_at DESC, o.id DESC
LIMIT 11
