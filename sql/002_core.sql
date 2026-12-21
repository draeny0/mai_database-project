CREATE FUNCTION register_client(p_name text, p_phone text, p_born date, p_doc text, p_date date)
RETURNS bigint
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog, bank, pg_temp
AS $$
DECLARE
    cid bigint;
BEGIN
    INSERT INTO clients (full_name, phone, born)
    VALUES (btrim(p_name), p_phone, p_born)
    RETURNING id INTO cid;

    INSERT INTO documents
    VALUES (cid, p_doc, p_date);
    RETURN cid;
END $$;

CREATE FUNCTION open_account(p_client bigint, p_branch int, p_card boolean DEFAULT false)
RETURNS bigint
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog, bank, pg_temp
AS $$
DECLARE
    aid bigint;
BEGIN
    INSERT INTO accounts (branch_id, kind)
    VALUES (p_branch, 'checking')
    RETURNING id INTO aid;

    INSERT INTO holders
    VALUES (aid, p_client, 'owner');
    IF p_card THEN
        INSERT INTO cards (account_id, client_id)
        VALUES (aid, p_client);
    END IF;
    RETURN aid;
END $$;

CREATE FUNCTION change_account(p_account bigint, p_status text)
RETURNS void
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog, bank, pg_temp
AS $$
BEGIN
    PERFORM FROM accounts
    WHERE id = p_account
        AND kind = 'checking'
    FOR UPDATE;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'Нет такого клиентского счёта';
    END IF;
    UPDATE accounts
    SET status = p_status
    WHERE id = p_account;
END $$;

CREATE FUNCTION issue_card(p_account bigint, p_client bigint)
RETURNS bigint
LANGUAGE plpgsql
SECURITY DEFINER
SET search_path = pg_catalog, bank, pg_temp
AS $$
DECLARE
    new_id bigint;
BEGIN
    PERFORM FROM accounts
    WHERE id = p_account
        AND kind = 'checking'
        AND status = 'active'
    FOR UPDATE;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'Для выпуска нужен активный счёт';
    END IF;

    INSERT INTO cards (account_id, client_id)
    VALUES (p_account, p_client)
    RETURNING id INTO new_id;
    RETURN new_id;
END $$;
