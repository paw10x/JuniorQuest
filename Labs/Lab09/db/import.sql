set ON_ERROR_STOP on
BEGIN;

CREATE OR REPLACE FUNCTION normalize_phone(raw_phone text)
RETURNS text
LANGUAGE sql
IMMUTABLE STRICT
AS $$
    SELECT CASE
        WHEN length(digits) = 9 AND ltrim(raw_phone) NOT LIKE '+%'
            THEN '+48' || digits
        WHEN digits ~ '^0048[0-9]{9}$'
            THEN '+' || substr(digits, 3)
        WHEN digits ~ '^48[0-9]{9}$'
            THEN '+' || digits
    END
    FROM regexp_replace(raw_phone, '[^0-9]', '', 'g') AS cleaned(digits);
$$;

CREATE TABLE IF NOT EXISTS clients (
    client_id text PRIMARY KEY,
    name text NOT NULL
);

CREATE TABLE IF NOT EXISTS client_phones (
    phone_normalized text PRIMARY KEY,
    client_id text NOT NULL REFERENCES clients (client_id),
    phone text NOT NULL
);

CREATE TABLE IF NOT EXISTS calls (
    call_id text PRIMARY KEY,
    call_date date NOT NULL,
    phone text NOT NULL,
    phone_normalized text NOT NULL,
    transcript_file text NOT NULL,
    transcript text NOT NULL
);

CREATE OR REPLACE VIEW calls_with_clients AS
SELECT c.call_id, c.call_date, c.phone, c.phone_normalized,
       p.client_id, cl.name AS client_name, c.transcript_file, c.transcript
FROM calls c
LEFT JOIN client_phones p USING (phone_normalized)
LEFT JOIN clients cl USING (client_id);

CREATE TEMP TABLE import_clients (
    client_id text, name text
) ON COMMIT DROP;

CREATE TEMP TABLE import_phones (
    client_id text, phone text
) ON COMMIT DROP;

CREATE TEMP TABLE import_calls (
    call_id text, call_date date, phone text,
    transcript_file text NOT NULL CHECK (transcript_file ~ '^transkrypcje/[A-Za-z0-9_-]+[.]txt$')
) ON COMMIT DROP;

COPY import_clients FROM '/lab-data/klienci.csv' WITH (FORMAT csv, HEADER true, ENCODING 'UTF8');
COPY import_phones FROM '/lab-data/telefony.csv' WITH (FORMAT csv, HEADER true, ENCODING 'UTF8');
COPY import_calls FROM '/lab-data/rozmowy.csv' WITH (FORMAT csv, HEADER true, ENCODING 'UTF8');

INSERT INTO clients (client_id, name)
SELECT client_id, name FROM import_clients
ON CONFLICT (client_id) DO UPDATE SET name = EXCLUDED.name;

INSERT INTO client_phones (phone_normalized, client_id, phone)
SELECT normalize_phone(phone), client_id, phone FROM import_phones
ON CONFLICT (phone_normalized) DO UPDATE SET
    client_id = EXCLUDED.client_id, phone = EXCLUDED.phone;

INSERT INTO calls (call_id, call_date, phone, phone_normalized, transcript_file, transcript)
SELECT call_id, call_date, phone, normalize_phone(phone), transcript_file,
       pg_read_file('/lab-data/' || transcript_file)
FROM import_calls
ON CONFLICT (call_id) DO UPDATE SET
    call_date = EXCLUDED.call_date,
    phone = EXCLUDED.phone,
    phone_normalized = EXCLUDED.phone_normalized,
    transcript_file = EXCLUDED.transcript_file,
    transcript = EXCLUDED.transcript;

COMMIT;
