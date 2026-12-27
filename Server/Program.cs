var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSignalR();

var app = builder.Build();
app.MapGet("/", () => "Watch2Gether server is running.");
app.MapHub<WatchRoomHub>("/watch");
app.Run("http://127.0.0.1:5178");
