-- Platform-wide metadata, not tenant data. Existing installations are not changed.
CREATE TABLE Management.client_releases (
    platform varchar(10) NOT NULL CHECK (platform IN ('web','windows','android')),
    channel varchar(10) NOT NULL CHECK (channel IN ('stable','qa')),
    version varchar(24) NOT NULL,
    version_code bigint NOT NULL CHECK (version_code >= 0),
    minimum_version varchar(24) NOT NULL,
    minimum_code bigint NOT NULL CHECK (minimum_code >= 0 AND minimum_code <= version_code),
    notes varchar(2000) NOT NULL,
    published_at timestamptz NOT NULL DEFAULT now(),
    published_by uuid NOT NULL REFERENCES Security.users(id),
    PRIMARY KEY (platform,channel,version_code),
    CHECK ((platform <> 'web' AND channel <> 'qa') OR minimum_code = 0)
);

-- A bounded latest observation per account and target; no device fingerprint,
-- IP, tenant, credentials or per-event history. This is not a count of installs.
CREATE TABLE Management.client_version_observations (
    user_id uuid NOT NULL REFERENCES Security.users(id) ON DELETE CASCADE,
    platform varchar(10) NOT NULL CHECK (platform IN ('web','windows','android')),
    channel varchar(10) NOT NULL CHECK (channel IN ('stable','qa')),
    version varchar(24) NOT NULL,
    observed_at timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (user_id,platform,channel)
);
CREATE INDEX ix_client_version_observations_recent
    ON Management.client_version_observations(platform,channel,observed_at);
