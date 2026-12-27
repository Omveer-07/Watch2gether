var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSignalR();
builder.Services.AddSingleton<RoomManager>();

var app = builder.Build();
app.MapGet("/", () => "Watch2Gether server is running.");
app.MapHub<WatchRoomHub>("/watch");
app.MapMethods("/media/{movieId:guid}", ["GET", "HEAD"], MediaEndpoint.ServeAsync);
app.Run("http://127.0.0.1:5178");
