-- Adds the PaymentDue registration step: details and vehicles saved, fee not paid yet.
-- Safe to run more than once. Keep this file free of curly braces: the API runs it through a format-sensitive call.

ALTER TABLE users DROP CONSTRAINT IF EXISTS users_registration_status_check;
ALTER TABLE users ADD CONSTRAINT users_registration_status_check CHECK (registration_status IN ('None', 'PaymentDue', 'Pending', 'Registered'));
