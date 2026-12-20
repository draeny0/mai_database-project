-- Новая схема живёт от BEGIN до ROLLBACK. Рабочие таблицы bank не меняются.
CREATE SCHEMA course_bench;
SET LOCAL search_path=course_bench;

-- В обеих сериях действуют одинаковые базовые индексы PK и UNIQUE.
CREATE TABLE operations (
    id bigint PRIMARY KEY,
    request_id uuid NOT NULL UNIQUE DEFAULT gen_random_uuid(),
    kind text NOT NULL,
    booked_at timestamptz NOT NULL,
    memo text NOT NULL,
    card_id bigint,
    original_id bigint UNIQUE
);
CREATE TABLE entries (
    operation_id bigint REFERENCES operations(id),
    account_id bigint,
    delta numeric(18,2) NOT NULL CHECK (delta<>0),
    PRIMARY KEY (operation_id,account_id)
);
CREATE UNIQUE INDEX side_once ON entries(operation_id,(delta>0));

-- Последовательность номеров от 1 до заданного размера набора.
WITH RECURSIVE numbers AS (
    SELECT 1 AS i
    UNION ALL
    SELECT i+1 FROM numbers WHERE i < @p0
)
INSERT INTO operations(id,kind,booked_at,memo,card_id)
SELECT i,CASE WHEN i%5=0 THEN 'atm' WHEN i%3=0 THEN 'deposit' ELSE 'transfer' END,
       timestamptz '2025-01-01 00:00+03'+i*interval '1 minute','Операция '||i,
       CASE WHEN i%5=0 THEN 1+(i/5)%1000 END
FROM numbers;

-- Для каждой операции одна строка списания и одна строка зачисления.
INSERT INTO entries
SELECT id,CASE WHEN kind='deposit' THEN 1 ELSE 5+id%5000 END,-(1+id%3000)
FROM operations
UNION ALL
SELECT id,CASE WHEN kind='atm' THEN 1 ELSE 5+(id+1)%5000 END,1+id%3000
FROM operations;
ANALYZE operations;
ANALYZE entries;
