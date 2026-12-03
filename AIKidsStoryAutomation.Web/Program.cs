using AIKidsStoryAutomation.Infrastructure;
using AIKidsStoryAutomation.Worker;

var builder = WebApplication.CreateBuilder(args);

// Add MVC + Infrastructure (SQL Server Dapper SPs + AI/FFmpeg/YouTube Services) + Background Workers
builder.Services.AddControllersWithViews();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddAutomationWorkers();

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();
app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Dashboard}/{action=Index}/{id?}")
    .WithStaticAssets();

app.Run();
