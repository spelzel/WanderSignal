using WanderSignal;
using WanderSignal.Ai;
using WanderSignal.Data;
using WanderSignal.Providers;
using WanderSignal.Worker;

// The Worker is the only place scheduled work will run. Phase 3 has maintenance only:
// NO searches are scheduled (Search:BackgroundSearchEnabled stays false until Phase 4 is approved).
var builder = Host.CreateApplicationBuilder(args);
SharedHostSetup.AddSharedSettings(builder.Configuration);

builder.Services.AddWanderSignalData(builder.Configuration);
builder.Services.AddWanderSignalProviders(builder.Configuration);
builder.Services.AddWanderSignalAi(builder.Configuration);
builder.Services.AddHostedService<MaintenanceWorker>();

var host = builder.Build();
SharedHostSetup.MigrateIfConfigured(host.Services, builder.Configuration);
host.Run();
