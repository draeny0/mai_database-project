-- При обновлении старой базы убираем прежнюю проверку. Данные не меняются.
DROP TRIGGER IF EXISTS paired ON operations;
DROP FUNCTION IF EXISTS check_pair();

-- Единственное место, где банк записывает движение денег.
-- Функцию вызывают pay и reverse_payment, у приложения нет прямого доступа.
CREATE OR REPLACE FUNCTION book(
    p_kind text, src bigint, dst bigint, value_rub numeric,
    reason text, token uuid, card bigint DEFAULT NULL,
    original bigint DEFAULT NULL, moment timestamptz DEFAULT NULL
) RETURNS bigint LANGUAGE plpgsql AS $$
DECLARE
    op_id bigint;
    lines int;
    total numeric;
BEGIN
    -- 1. Проверяем сумму и реквизиты до записи.
    IF value_rub IS NULL OR value_rub NOT BETWEEN 0.01 AND 999999999999.99
       OR round(value_rub,2) <> value_rub THEN
        RAISE EXCEPTION 'Проверьте сумму в рублях и копейках';
    END IF;
    IF src = dst THEN
        RAISE EXCEPTION 'Выберите два разных счёта';
    END IF;

    -- 2. Даже встречные переводы сначала блокируют счёт с меньшим номером.
    PERFORM id FROM accounts WHERE id IN (src,dst) ORDER BY id FOR UPDATE;
    IF (SELECT count(*) FROM accounts WHERE id IN (src,dst) AND status='active') <> 2 THEN
        RAISE EXCEPTION 'Для операции нужны два действующих счёта';
    END IF;

    -- 3. Сохраняем операцию. Обе проводки получают один и тот же номер.
    INSERT INTO operations(kind,memo,request_id,original_id,card_id,booked_at)
    VALUES (p_kind,btrim(reason),token,original,card,coalesce(moment,clock_timestamp()))
    RETURNING id INTO op_id;

    -- 4. Для каждой строки триггер post_balance меняет остаток.
    INSERT INTO entries(operation_id,account_id,delta)
    VALUES (op_id,src,-value_rub), (op_id,dst,value_rub);

    -- 5. Проверяем сразу. Любая ошибка отменяет и запись, и изменение остатков.
    SELECT count(*),sum(delta) INTO lines,total
    FROM entries WHERE operation_id=op_id;
    IF lines <> 2 OR total <> 0 THEN
        RAISE EXCEPTION 'Нарушен баланс проводок операции %', op_id;
    END IF;
    RETURN op_id;
END $$;
REVOKE ALL ON FUNCTION book FROM PUBLIC;
