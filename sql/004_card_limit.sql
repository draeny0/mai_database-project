-- Изменение требований. Добавляем индивидуальный суточный лимит снятия.
-- Уже выданные карты, их идентификаторы и статусы сохраняются.
ALTER TABLE cards ADD COLUMN daily_limit numeric(12,2);
UPDATE cards SET daily_limit = CASE WHEN status='blocked' THEN 10000 ELSE 50000 END;
ALTER TABLE cards ALTER COLUMN daily_limit SET DEFAULT 50000,
                  ALTER COLUMN daily_limit SET NOT NULL,
                  ADD CONSTRAINT reasonable_limit CHECK (daily_limit BETWEEN 100 AND 500000);

CREATE FUNCTION change_card(p_card bigint,p_status text,p_limit numeric) RETURNS void
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, bank, pg_temp AS $$
BEGIN
    IF round(p_limit,2) <> p_limit THEN RAISE EXCEPTION 'Укажите лимит с точностью до копейки'; END IF;
    UPDATE cards SET status=p_status,daily_limit=p_limit WHERE id=p_card AND status<>'closed';
    IF NOT FOUND THEN RAISE EXCEPTION 'Карта закрыта или не найдена'; END IF;
END $$;

-- p_account всегда обозначает клиентский счёт. Счёт кассы определяет отделение.
CREATE FUNCTION pay(p_kind text,p_account bigint,p_target bigint,p_amount numeric,
                    p_memo text,p_token uuid,p_card bigint DEFAULT NULL)
RETURNS bigint LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, bank, pg_temp
SET timezone='Europe/Moscow' AS $$
DECLARE cash_id bigint; c cards; spent numeric; ts timestamptz;
BEGIN
    SELECT k.id INTO cash_id FROM accounts a JOIN accounts k ON k.branch_id=a.branch_id
       AND k.kind='cash' WHERE a.kind='checking' AND a.id=p_account;
    IF NOT FOUND THEN RAISE EXCEPTION 'Клиентский счёт не найден'; END IF;
    IF p_kind='transfer' THEN
        IF NOT EXISTS (SELECT FROM accounts WHERE id=p_target AND kind='checking') THEN
            RAISE EXCEPTION 'Счёт получателя не найден';
        END IF;
        RETURN book(p_kind,p_account,p_target,p_amount,p_memo,p_token);
    ELSIF p_kind='deposit' THEN
        RETURN book(p_kind,cash_id,p_account,p_amount,p_memo,p_token);
    ELSIF p_kind='withdraw' THEN
        RETURN book(p_kind,p_account,cash_id,p_amount,p_memo,p_token);
    ELSIF p_kind='atm' THEN
        -- Порядок блокировок совпадает с закрытием счёта. День берём после ожидания.
        PERFORM FROM accounts WHERE id IN (cash_id,p_account) ORDER BY id FOR UPDATE;
        SELECT * INTO c FROM cards WHERE id=p_card AND account_id=p_account FOR UPDATE;
        ts:=clock_timestamp();
        IF c.id IS NULL OR c.status <> 'active' OR ts::date NOT BETWEEN c.issued_on AND c.expires_on THEN
            RAISE EXCEPTION 'Проверьте счёт, статус и срок действия карты';
        END IF;
        SELECT coalesce(-sum(e.delta),0) INTO spent FROM operations o
          JOIN entries e ON e.operation_id=o.id AND e.account_id=p_account
          WHERE o.card_id=p_card AND o.booked_at>=date_trunc('day',ts)
            AND o.booked_at<date_trunc('day',ts)+interval '1 day';
        IF spent+p_amount>c.daily_limit THEN RAISE EXCEPTION 'Превышен суточный лимит карты'; END IF;
        RETURN book(p_kind,p_account,cash_id,p_amount,p_memo,p_token,p_card,NULL,ts);
    END IF;
    RAISE EXCEPTION 'Недопустимый вид операции';
END $$;

CREATE FUNCTION reverse_payment(p_original bigint,reason text,token uuid) RETURNS bigint
LANGUAGE plpgsql SECURITY DEFINER SET search_path = pg_catalog, bank, pg_temp AS $$
DECLARE src bigint; dst bigint; amount_rub numeric;
BEGIN
    SELECT plus.account_id,minus.account_id,plus.delta INTO src,dst,amount_rub
    FROM operations o JOIN entries plus ON plus.operation_id=o.id AND plus.delta>0
    JOIN entries minus ON minus.operation_id=o.id AND minus.delta<0
    WHERE o.id=p_original AND o.kind<>'reversal';
    IF NOT FOUND THEN RAISE EXCEPTION 'Нет исходной операции для сторно'; END IF;
    -- UNIQUE(original_id) разрешает только одно сторно даже при гонке.
    RETURN book('reversal',src,dst,amount_rub,reason,token,NULL,p_original);
END $$;
