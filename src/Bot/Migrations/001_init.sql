CREATE TABLE IF NOT EXISTS summary_requests (
    id uuid PRIMARY KEY,
    telegram_user_id text NOT NULL,
    video_url text NOT NULL,
    video_id text NOT NULL,
    status text NOT NULL CHECK (status IN ('Pending', 'Processing', 'WaitingModel', 'Completed', 'Failed')),
    error_code text NULL,
    error_message text NULL,
    trace_id text NOT NULL,
    retry_count integer NOT NULL DEFAULT 0,
    next_retry_at timestamp NULL,
    last_model_error text NULL,
    created_at timestamp NOT NULL,
    updated_at timestamp NOT NULL
);

CREATE INDEX IF NOT EXISTS idx_summary_requests_status_next_retry
    ON summary_requests (status, next_retry_at);

CREATE TABLE IF NOT EXISTS request_events (
    id uuid PRIMARY KEY,
    request_id uuid NOT NULL REFERENCES summary_requests(id) ON DELETE CASCADE,
    event_type text NOT NULL,
    payload_json jsonb NOT NULL,
    trace_id text NOT NULL,
    created_at timestamp NOT NULL
);

CREATE INDEX IF NOT EXISTS idx_request_events_request_id_created_at
    ON request_events (request_id, created_at);
