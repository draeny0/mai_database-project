-- Идентификаторы неизменны. Материалы учёта сохраняем при закрытии счёта.
CREATE TABLE branches (
    id int GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    name text NOT NULL UNIQUE CHECK (length(btrim(name)) BETWEEN 2 AND 80),
    address text NOT NULL UNIQUE
);

CREATE TABLE clients (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    full_name text NOT NULL CHECK (length(btrim(full_name)) BETWEEN 3 AND 100),
    phone text NOT NULL UNIQUE CHECK (phone ~ '^\+7[0-9]{10}$'),
    born date NOT NULL CHECK (born >= DATE '1900-01-01'),
    created_at timestamptz NOT NULL DEFAULT clock_timestamp()
);

CREATE TABLE documents (
    client_id bigint PRIMARY KEY REFERENCES clients ON UPDATE RESTRICT ON DELETE CASCADE,
    number text NOT NULL UNIQUE CHECK (number ~ '^[0-9]{10}$'),
    issued_on date NOT NULL
);

CREATE TABLE accounts (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    branch_id int NOT NULL REFERENCES branches ON UPDATE RESTRICT ON DELETE RESTRICT,
    kind text NOT NULL CHECK (kind IN ('cash','checking')),
    status text NOT NULL DEFAULT 'active' CHECK (status IN ('active','blocked','closed')),
    opened_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    closed_at timestamptz,
    CHECK ((status = 'closed') = (closed_at IS NOT NULL)),
    CHECK (closed_at IS NULL OR closed_at >= opened_at),
    CHECK (kind <> 'cash' OR status = 'active')
);
CREATE UNIQUE INDEX one_cash ON accounts(branch_id) WHERE kind='cash';

-- Владельцу и доверенным лицам можно выпускать именные карты.
CREATE TABLE holders (
    account_id bigint REFERENCES accounts ON UPDATE RESTRICT ON DELETE RESTRICT,
    client_id bigint REFERENCES clients ON UPDATE RESTRICT ON DELETE RESTRICT,
    authority text NOT NULL CHECK (authority IN ('owner','delegate')),
    PRIMARY KEY (account_id,client_id)
);
CREATE UNIQUE INDEX one_owner ON holders(account_id) WHERE authority='owner';

CREATE TABLE cards (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    account_id bigint NOT NULL,
    client_id bigint NOT NULL,
    status text NOT NULL DEFAULT 'active' CHECK (status IN ('active','blocked','closed')),
    issued_on date NOT NULL DEFAULT current_date,
    expires_on date NOT NULL DEFAULT (current_date + interval '4 years')::date,
    CHECK (expires_on > issued_on),
    FOREIGN KEY (account_id,client_id) REFERENCES holders ON UPDATE RESTRICT ON DELETE RESTRICT
);
CREATE UNIQUE INDEX one_live_card ON cards(account_id,client_id) WHERE status <> 'closed';

CREATE TABLE balances (
    account_id bigint PRIMARY KEY REFERENCES accounts ON UPDATE RESTRICT ON DELETE RESTRICT,
    amount numeric(18,2) NOT NULL DEFAULT 0
);

CREATE TABLE operations (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    request_id uuid NOT NULL UNIQUE DEFAULT gen_random_uuid(),
    kind text NOT NULL CHECK (kind IN ('deposit','withdraw','transfer','atm','reversal')),
    booked_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    memo text NOT NULL CHECK (length(btrim(memo)) BETWEEN 2 AND 150),
    card_id bigint REFERENCES cards ON UPDATE RESTRICT ON DELETE RESTRICT,
    original_id bigint UNIQUE REFERENCES operations ON UPDATE RESTRICT ON DELETE RESTRICT,
    CHECK ((kind='reversal') = (original_id IS NOT NULL)),
    CHECK ((kind='atm') = (card_id IS NOT NULL)),
    CHECK (original_id IS DISTINCT FROM id)
);

CREATE TABLE entries (
    operation_id bigint REFERENCES operations ON UPDATE RESTRICT ON DELETE RESTRICT,
    account_id bigint REFERENCES accounts ON UPDATE RESTRICT ON DELETE RESTRICT,
    delta numeric(18,2) NOT NULL CHECK (delta <> 0 AND delta <> 'NaN'::numeric),
    PRIMARY KEY (operation_id,account_id)
);
-- Максимум одно списание и одно зачисление.
CREATE UNIQUE INDEX side_once ON entries(operation_id,(delta>0));

CREATE TABLE audit_log (
    id bigint GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    entity text NOT NULL,
    action text NOT NULL,
    changed_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    actor text NOT NULL DEFAULT session_user,
    before_row jsonb, after_row jsonb
);

CREATE FUNCTION log_change() RETURNS trigger LANGUAGE plpgsql
SECURITY DEFINER SET search_path = pg_catalog, bank, pg_temp AS $$
BEGIN
    INSERT INTO audit_log(entity,action,before_row,after_row)
    VALUES (TG_TABLE_NAME,TG_OP,to_jsonb(OLD),to_jsonb(NEW));
    RETURN NULL;
END $$;
CREATE TRIGGER audit_clients AFTER INSERT OR UPDATE OR DELETE ON clients
FOR EACH ROW EXECUTE FUNCTION log_change();
CREATE TRIGGER audit_accounts AFTER INSERT OR UPDATE OR DELETE ON accounts
FOR EACH ROW EXECUTE FUNCTION log_change();
CREATE TRIGGER audit_cards AFTER INSERT OR UPDATE OR DELETE ON cards
FOR EACH ROW EXECUTE FUNCTION log_change();

CREATE FUNCTION check_client_dates() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.born > (current_date - interval '18 years')::date THEN
        RAISE EXCEPTION 'Обслуживаем клиентов с 18 лет';
    END IF;
    IF EXISTS (SELECT FROM documents WHERE client_id=NEW.id
               AND issued_on < NEW.born + interval '14 years') THEN
        RAISE EXCEPTION 'Дата рождения не соответствует паспорту';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER adult_client BEFORE INSERT OR UPDATE OF born ON clients
FOR EACH ROW EXECUTE FUNCTION check_client_dates();

CREATE FUNCTION check_document() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF NEW.issued_on > current_date OR NEW.issued_on <
       (SELECT born + interval '14 years' FROM clients WHERE id=NEW.client_id FOR UPDATE) THEN
        RAISE EXCEPTION 'Проверьте дату выдачи паспорта';
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER valid_document BEFORE INSERT OR UPDATE ON documents
FOR EACH ROW EXECUTE FUNCTION check_document();

CREATE FUNCTION init_balance() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    INSERT INTO balances(account_id) VALUES(NEW.id);
    RETURN NEW;
END $$;
CREATE TRIGGER zero_balance AFTER INSERT ON accounts
FOR EACH ROW EXECUTE FUNCTION init_balance();

CREATE FUNCTION account_transition() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    IF OLD.status='closed' THEN RAISE EXCEPTION 'Счёт уже закрыт'; END IF;
    IF NEW.status='closed' THEN
        IF (SELECT amount FROM balances WHERE account_id=OLD.id) <> 0 THEN
            RAISE EXCEPTION 'Сначала обнулите остаток счёта';
        END IF;
        UPDATE cards SET status='closed' WHERE account_id=OLD.id AND status<>'closed';
        NEW.closed_at := clock_timestamp();
    END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER close_account BEFORE UPDATE OF status ON accounts
FOR EACH ROW EXECUTE FUNCTION account_transition();

CREATE FUNCTION apply_entry() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    -- Служебный счёт кассы отражает встречные движения, его знак произвольный.
    UPDATE balances b SET amount = b.amount + NEW.delta
    FROM accounts a WHERE a.id = NEW.account_id AND b.account_id = a.id
      AND a.status = 'active' AND (a.kind='cash' OR b.amount + NEW.delta >= 0);
    IF NOT FOUND THEN RAISE EXCEPTION 'Недостаточно средств или счёт недоступен'; END IF;
    RETURN NEW;
END $$;
CREATE TRIGGER post_balance AFTER INSERT ON entries
FOR EACH ROW EXECUTE FUNCTION apply_entry();

CREATE FUNCTION immutable_record() RETURNS trigger LANGUAGE plpgsql AS $$
BEGIN
    RAISE EXCEPTION 'История неизменяема. Используйте сторно';
END $$;
CREATE TRIGGER keep_entries BEFORE UPDATE OR DELETE ON entries
FOR EACH ROW EXECUTE FUNCTION immutable_record();
CREATE TRIGGER keep_operations BEFORE UPDATE OR DELETE ON operations
FOR EACH ROW EXECUTE FUNCTION immutable_record();
CREATE TRIGGER keep_audit BEFORE UPDATE OR DELETE ON audit_log
FOR EACH ROW EXECUTE FUNCTION immutable_record();
