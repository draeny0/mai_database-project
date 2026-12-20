-- Проводки к пакету 04. Сначала заголовки, затем обе стороны движения.
INSERT INTO entries(operation_id,account_id,delta)
SELECT -operation_id,account_id,delta
FROM entries WHERE operation_id BETWEEN 1 AND 1000
