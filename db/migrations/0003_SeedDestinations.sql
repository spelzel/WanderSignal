/* =====================================================================================
   0003_SeedDestinations
   Starting curated destination list = the 20 destinations of the Phase 2 POC
   (poc/WanderSignal.Poc/Destinations.cs). This is OUR list, not provider data.
   - Coordinates are the POC's approximate city centers (used for climate history).
   - AirportCode = airport to search flights to. Climate-only POC places use the gateway the
     POC paired them with (Sedona -> PHX, Moab -> SLC, Tamarindo -> LIR). Closer or better airports
     have NOT been evaluated; change rows with a new script, not by editing this one.
   - LodgingQuery is the text sent to the lodging search (POC P6 used the Sedona/Moab/Tamarindo ones).
   - CountryCode is ISO 3166-1 alpha-2 (Puerto Rico has its own code, PR).
   ===================================================================================== */

INSERT INTO dbo.Destination (DestinationCode, Name, CountryCode, AirportCode, Latitude, Longitude, LodgingQuery, Notes)
VALUES
-- POC flight routes
('LAS',     N'Las Vegas, NV',               'US', 'LAS', 36.170000, -115.140000, N'Las Vegas, Nevada',        N'POC route; Southwest from DAL'),
('DEN',     N'Denver, CO',                  'US', 'DEN', 39.740000, -104.990000, N'Denver, Colorado',         N'POC route; Southwest from DAL'),
('PHX',     N'Phoenix, AZ',                 'US', 'PHX', 33.450000, -112.070000, N'Phoenix, Arizona',         N'POC route; Southwest from DAL; gateway for Sedona'),
('SLC',     N'Salt Lake City, UT',          'US', 'SLC', 40.760000, -111.890000, N'Salt Lake City, Utah',     N'POC route; gateway for Utah parks'),
('SJD',     N'Los Cabos, Mexico',           'MX', 'SJD', 22.890000, -109.920000, N'Los Cabos, Mexico',        N'POC route'),
('CUN',     N'Cancun, Mexico',              'MX', 'CUN', 21.160000,  -86.850000, N'Cancun, Mexico',           N'POC route'),
('LIR',     N'Liberia, Costa Rica',         'CR', 'LIR', 10.630000,  -85.440000, N'Liberia, Costa Rica',      N'POC route; gateway for Guanacaste beaches'),
('HNL',     N'Honolulu, HI',                'US', 'HNL', 21.310000, -157.860000, N'Honolulu, Hawaii',         N'POC route'),
('LIS',     N'Lisbon, Portugal',            'PT', 'LIS', 38.720000,   -9.140000, N'Lisbon, Portugal',         N'POC route'),
('ZRH',     N'Zurich, Switzerland',         'CH', 'ZRH', 47.370000,    8.540000, N'Zurich, Switzerland',      N'POC route'),
-- POC climate-only destinations
('SEDONA',  N'Sedona, AZ',                  'US', 'PHX', 34.870000, -111.760000, N'Sedona, Arizona',          N'POC climate-only; flights via PHX (POC pairing)'),
('MOAB',    N'Moab, UT',                    'US', 'SLC', 38.570000, -109.550000, N'Moab, Utah',               N'POC climate-only; flights via SLC (POC pairing; closer airports not evaluated). POC: one hotel search returned no results'),
('TAMA',    N'Tamarindo, Costa Rica',       'CR', 'LIR', 10.300000,  -85.840000, N'Tamarindo, Costa Rica',    N'POC climate-only; flights via LIR (POC pairing)'),
('KOA',     N'Kona, HI',                    'US', 'KOA', 19.640000, -155.990000, N'Kailua-Kona, Hawaii',      N'POC climate-only'),
('SJU',     N'San Juan, Puerto Rico',       'PR', 'SJU', 18.470000,  -66.110000, N'San Juan, Puerto Rico',    N'POC climate-only; missed by Explore in POC'),
('OAX',     N'Oaxaca, Mexico',              'MX', 'OAX', 17.070000,  -96.730000, N'Oaxaca, Mexico',           N'POC climate-only'),
('FNC',     N'Funchal, Madeira',            'PT', 'FNC', 32.650000,  -16.910000, N'Funchal, Madeira',         N'POC climate-only'),
('TUS',     N'Tucson, AZ',                  'US', 'TUS', 32.220000, -110.970000, N'Tucson, Arizona',          N'POC climate-only'),
('PSP',     N'Palm Springs, CA',            'US', 'PSP', 33.830000, -116.550000, N'Palm Springs, California', N'POC climate-only'),
('BIGBEND', N'Big Bend / Terlingua, TX',    'US', NULL,  29.320000, -103.620000, N'Terlingua, Texas',         N'POC climate-only; drive destination, no flight airport chosen yet');
