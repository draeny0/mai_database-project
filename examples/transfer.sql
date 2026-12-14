-- Демонстрация на начальных данных. Запустить весь файл в одном подключении.
-- Переводим 300 рублей со счёта 5 на счёт 6 и в конце отменяем транзакцию.
BEGIN;
SET LOCAL search_path = bank, pg_catalog;

-- 1. Запоминаем два остатка.
SELECT id, full_name, amount FROM account_list WHERE id IN (5,6) ORDER BY id;

-- 2. Получаем номер проведённой операции.
SELECT pay('transfer', 5, 6, 300.00, 'Пример для защиты',
           '11a80728-6009-44f4-bcb1-000000000300') AS operation_id;

-- 3. Находим проводки по уникальному номеру запроса, даже если банк занят.
SELECT e.operation_id, e.account_id, e.delta,
       sum(e.delta) OVER () AS total
FROM entries e JOIN operations o ON o.id=e.operation_id
WHERE o.request_id='11a80728-6009-44f4-bcb1-000000000300'
ORDER BY e.delta;

-- 4. Первый остаток уменьшился на 300, второй вырос на 300.
SELECT id, full_name, amount FROM account_list WHERE id IN (5,6) ORDER BY id;

-- 5. Отменяем только свой пример. Остатки вернулись к исходным значениям.
ROLLBACK;
SELECT id, full_name, amount FROM bank.account_list WHERE id IN (5,6) ORDER BY id;
