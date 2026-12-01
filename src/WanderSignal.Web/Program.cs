using WanderSignal;
using WanderSignal.Ai;
using WanderSignal.Data;
using WanderSignal.Providers;

var builder = WebApplication.CreateBuilder(args);
SharedHostSetup.AddSharedSettings(builder.Configuration);

builder.Services.AddRazorPages();
builder.Services.AddWanderSignalData(builder.Configuration);
builder.Services.AddWanderSignalProviders(builder.Configuration);
builder.Services.AddWanderSignalAi(builder.Configuration);

var app = builder.Build();
SharedHostSetup.MigrateIfConfigured(app.Services, builder.Configuration);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();
app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();

app.Run();
