DROP INDEX IF EXISTS statement_idx;

CREATE INDEX statement_idx
    ON entries (account_id, operation_id DESC);

CREATE INDEX IF NOT EXISTS journal_idx
    ON operations (kind, booked_at DESC, id DESC);

CREATE INDEX IF NOT EXISTS card_day_idx
    ON operations (card_id, booked_at)
    WHERE card_id IS NOT NULL;
