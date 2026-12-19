-- Выписка: сначала выбираем счёт, затем последние записи по нему.
DROP INDEX IF EXISTS statement_idx;
CREATE INDEX statement_idx ON entries(account_id,operation_id DESC);
-- Журнал: вид операции и порядок вывода.
CREATE INDEX IF NOT EXISTS journal_idx ON operations(kind,booked_at DESC,id DESC);
-- Лимит: проверяем операции одной карты за день. У кассовых операций карты нет.
CREATE INDEX IF NOT EXISTS card_day_idx ON operations(card_id,booked_at) WHERE card_id IS NOT NULL;
