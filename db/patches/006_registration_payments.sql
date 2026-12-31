-- Customer and provider registration with a QR (UPI) payment.
-- Safe to run more than once. Keep this file free of curly braces: the API runs it through a format-sensitive call.
-- People who already have an account are marked Registered, so nobody is locked out by this update.

ALTER TABLE users ADD COLUMN IF NOT EXISTS registration_status varchar(20) NOT NULL DEFAULT 'Registered';
ALTER TABLE users ALTER COLUMN registration_status SET DEFAULT 'None';
ALTER TABLE users DROP CONSTRAINT IF EXISTS users_registration_status_check;
ALTER TABLE users ADD CONSTRAINT users_registration_status_check CHECK (registration_status IN ('None', 'Pending', 'Registered'));
ALTER TABLE users ADD COLUMN IF NOT EXISTS registered_at timestamptz;
ALTER TABLE users ADD COLUMN IF NOT EXISTS contact_email text;

CREATE TABLE IF NOT EXISTS payments (
    id          uuid PRIMARY KEY,
    user_id     uuid NOT NULL REFERENCES users(id) ON DELETE CASCADE,
    purpose     varchar(30) NOT NULL CHECK (purpose IN ('CustomerRegistration', 'ProviderRegistration')),
    amount      numeric(10,2) NOT NULL,
    currency    varchar(3) NOT NULL DEFAULT 'INR',
    reference   varchar(40) NOT NULL,
    status      varchar(20) NOT NULL DEFAULT 'Submitted' CHECK (status IN ('Submitted', 'Verified', 'Rejected')),
    note        text,
    created_at  timestamptz NOT NULL DEFAULT now(),
    verified_by uuid,
    verified_at timestamptz
);
CREATE INDEX IF NOT EXISTS ix_payments_user_id ON payments (user_id);
-- one payment reference can back only one live payment
CREATE UNIQUE INDEX IF NOT EXISTS ux_payments_reference ON payments (reference) WHERE status <> 'Rejected';
