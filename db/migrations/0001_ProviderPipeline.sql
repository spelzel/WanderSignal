/* =====================================================================================
   0001_ProviderPipeline
   Provider facts (cost, retention), the request log for every external call, the AI
   request log, and the de-duplication cache. Applied by DbUp; never edit after it has run.
   All times are UTC (datetime2). Costs are ESTIMATES in USD.
   ===================================================================================== */

CREATE TABLE dbo.ApiProvider
(
    ProviderCode        varchar(30)     NOT NULL CONSTRAINT PK_ApiProvider PRIMARY KEY,
    DisplayName         nvarchar(100)   NOT NULL,
    CostPerRequestUsd   decimal(10,5)   NOT NULL,   -- estimate used for logging and caps
    CostBasis           nvarchar(400)   NOT NULL,   -- how the estimate was derived, with source
    RetentionDays       int             NULL,       -- NULL = no limit known for personal use
    RetentionRule       nvarchar(600)   NOT NULL,   -- the rule in words
    RetentionStatus     varchar(20)     NOT NULL    -- Verified / Unverified / Provisional
        CONSTRAINT CK_ApiProvider_RetentionStatus CHECK (RetentionStatus IN ('Verified','Unverified','Provisional')),
    RetentionSource     nvarchar(400)   NULL,       -- where the rule came from, with date
    UpdatedAtUtc        datetime2(0)    NOT NULL CONSTRAINT DF_ApiProvider_UpdatedAtUtc DEFAULT (SYSUTCDATETIME())
);

/* One row per attempt, including cache hits and blocked calls (cost 0), so the log shows everything.
   RequestSummary and ErrorMessage are masked by the application: they never contain API keys. */
CREATE TABLE dbo.ApiRequestLog
(
    ApiRequestLogId     bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_ApiRequestLog PRIMARY KEY,
    ProviderCode        varchar(30)     NOT NULL CONSTRAINT FK_ApiRequestLog_ApiProvider REFERENCES dbo.ApiProvider (ProviderCode),
    Operation           varchar(50)     NOT NULL,   -- flight_calendar, flight_search, lodging_search, ...
    RequestKey          char(64)        NOT NULL,   -- SHA-256 hex of the normalized request (no key)
    RequestSummary      nvarchar(1000)  NOT NULL,
    Attempt             tinyint         NOT NULL,   -- 0 = not sent (blocked), 1 = first try, 2+ = retries
    Outcome             varchar(20)     NOT NULL
        CONSTRAINT CK_ApiRequestLog_Outcome CHECK (Outcome IN
            ('Success','NoResults','HttpError','RateLimited','Timeout','NetworkError',
             'CacheHit','BlockedDisabled','BlockedBudget','BlockedCircuit')),
    HttpStatus          smallint        NULL,
    DurationMs          int             NULL,
    ResponseBytes       int             NULL,
    EstimatedCostUsd    decimal(10,5)   NOT NULL CONSTRAINT DF_ApiRequestLog_Cost DEFAULT (0),
    IsBillable          bit             NOT NULL,   -- 2xx responses, including "no results" (POC: these are billed)
    ErrorMessage        nvarchar(1000)  NULL,
    StartedAtUtc        datetime2(3)    NOT NULL
);

CREATE INDEX IX_ApiRequestLog_Provider_Started
    ON dbo.ApiRequestLog (ProviderCode, StartedAtUtc)
    INCLUDE (Outcome, EstimatedCostUsd, IsBillable);

CREATE INDEX IX_ApiRequestLog_Started
    ON dbo.ApiRequestLog (StartedAtUtc)
    INCLUDE (EstimatedCostUsd, IsBillable);

/* AI calls (Anthropic). Filled once the Ai project is built; the table exists now so cost tracking
   starts on day one. */
CREATE TABLE dbo.AiRequestLog
(
    AiRequestLogId      bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_AiRequestLog PRIMARY KEY,
    Provider            varchar(30)     NOT NULL CONSTRAINT DF_AiRequestLog_Provider DEFAULT ('anthropic'),
    Model               varchar(60)     NOT NULL,
    Purpose             varchar(50)     NOT NULL,   -- interpret_request, rank_candidates, ...
    PromptVersion       varchar(20)     NULL,
    Outcome             varchar(20)     NOT NULL
        CONSTRAINT CK_AiRequestLog_Outcome CHECK (Outcome IN ('Success','Refused','HttpError','RateLimited','Timeout','NetworkError','BlockedBudget','BlockedDisabled')),
    InputTokens         int             NULL,
    OutputTokens        int             NULL,
    CacheReadTokens     int             NULL,
    CacheWriteTokens    int             NULL,
    EstimatedCostUsd    decimal(10,5)   NOT NULL CONSTRAINT DF_AiRequestLog_Cost DEFAULT (0),
    DurationMs          int             NULL,
    ErrorMessage        nvarchar(1000)  NULL,
    StartedAtUtc        datetime2(3)    NOT NULL
);

CREATE INDEX IX_AiRequestLog_Started ON dbo.AiRequestLog (StartedAtUtc) INCLUDE (EstimatedCostUsd);

/* Request de-duplication: an identical request inside the provider's cache window is answered
   from here at no cost. Bodies are masked. Expired rows are removed by the retention purge. */
CREATE TABLE dbo.ResponseCache
(
    ProviderCode        varchar(30)     NOT NULL CONSTRAINT FK_ResponseCache_ApiProvider REFERENCES dbo.ApiProvider (ProviderCode),
    RequestKey          char(64)        NOT NULL,
    HttpStatus          smallint        NOT NULL,
    ResponseBody        nvarchar(max)   NOT NULL,
    ApiRequestLogId     bigint          NULL CONSTRAINT FK_ResponseCache_ApiRequestLog REFERENCES dbo.ApiRequestLog (ApiRequestLogId),
    CreatedAtUtc        datetime2(3)    NOT NULL,
    ExpiresAtUtc        datetime2(3)    NOT NULL,
    CONSTRAINT PK_ResponseCache PRIMARY KEY (ProviderCode, RequestKey)
);

CREATE INDEX IX_ResponseCache_Expires ON dbo.ResponseCache (ExpiresAtUtc);
GO

/* Month-to-date spend per provider (UTC calendar month). Used by the Usage page. */
CREATE VIEW dbo.vw_ProviderSpendThisMonth
AS
SELECT  p.ProviderCode,
        p.DisplayName,
        COUNT(l.ApiRequestLogId)                                        AS LoggedAttempts,
        SUM(CASE WHEN l.IsBillable = 1 THEN 1 ELSE 0 END)               AS BillableRequests,
        SUM(CASE WHEN l.Outcome = 'CacheHit' THEN 1 ELSE 0 END)         AS CacheHits,
        SUM(CASE WHEN l.Outcome LIKE 'Blocked%' THEN 1 ELSE 0 END)      AS BlockedCalls,
        SUM(CASE WHEN l.Outcome IN ('HttpError','RateLimited','Timeout','NetworkError') THEN 1 ELSE 0 END) AS FailedAttempts,
        ISNULL(SUM(l.EstimatedCostUsd), 0)                              AS EstimatedCostUsd
FROM    dbo.ApiProvider p
LEFT JOIN dbo.ApiRequestLog l
        ON  l.ProviderCode = p.ProviderCode
        AND l.StartedAtUtc >= DATEFROMPARTS(YEAR(SYSUTCDATETIME()), MONTH(SYSUTCDATETIME()), 1)
GROUP BY p.ProviderCode, p.DisplayName;
GO

/* Seed provider facts. Sources: docs/API_RESEARCH.md, docs/OPEN_QUESTIONS.md, docs/POC_RESULTS.md (2026-12-01). */
INSERT INTO dbo.ApiProvider (ProviderCode, DisplayName, CostPerRequestUsd, CostBasis, RetentionDays, RetentionRule, RetentionStatus, RetentionSource)
VALUES
('searchapi', N'SearchApi.io', 0.00400,
 N'Estimate: Developer plan $40 / 10,000 searches (plan not yet approved; trial searches are free). No-results responses are counted.',
 31,
 N'PROVISIONAL: terms not yet read (B1). Keep stored SearchApi data no longer than 31 days until the owner reads the terms; update this row afterwards.',
 'Provisional', N'docs/OPEN_QUESTIONS.md B1, 2026-12-01'),

('serpapi', N'SerpApi', 0.00000,
 N'Free plan: 250 searches/month, enforced with MaxRequestsPerMonth. Searches with no results still count (POC P3).',
 NULL,
 N'Personal use: no limit on keeping data received from the API (the 31-day limit is SerpApi''s own retention). Resale needs written permission.',
 'Verified', N'Owner read SerpApi terms, docs/OPEN_QUESTIONS.md B2, 2026-12-01'),

('ignav', N'Ignav', 0.00200,
 N'Pay per use: $2 / 1,000 requests after the first 1,000 free.',
 NULL,
 N'Caching for hours is OK; a personal price history database is OK. A stored price must never be treated as current.',
 'Verified', N'Owner read Ignav guidance, docs/OPEN_QUESTIONS.md B4, 2026-12-01'),

('openmeteo', N'Open-Meteo', 0.00000,
 N'Free non-commercial tier: 600/min, 5,000/hour, 10,000/day; long requests count as several calls (open-meteo.com/en/pricing, 2026-12-01).',
 NULL,
 N'UNVERIFIED: storing computed monthly averages is assumed acceptable; license and attribution not yet confirmed (B7). Raw responses are not stored.',
 'Unverified', N'docs/POC_RESULTS.md P7, 2026-12-01');
