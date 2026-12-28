using Spectre.Console;
using Watch2Gether.Client.Networking;
using Watch2Gether.Client.Services;
using Watch2Gether.Client.UI;
using Watch2Gether.Shared;

if (args is ["--find-mpv"])
{
    var player = MediaPlayerService.FindPlayer();
    if (player is null)
        Environment.ExitCode = 1;
    else
        Console.WriteLine(player);
    return;
}

if (args is ["--version"])
{
    var version = typeof(Program).Assembly.GetName().Version;
    Console.WriteLine($"Watch2Gether {version?.ToString(3)}");
    return;
}

if (args is ["--check-server"])
{
    Environment.ExitCode = await ServerConnection.CheckAsync() ? 0 : 1;
    return;
}

if (Console.IsInputRedirected || Console.IsOutputRedirected)
{
    Console.Error.WriteLine("Run Watch2Gether in an interactive terminal to use the menu and controls.");
    Environment.ExitCode = 1;
    return;
}

while (true)
{
    AnsiConsole.Clear();
    ShowBanner();
    if (ServerConnection.Configure())
        AnsiConsole.WriteLine($"Rooms: {ServerConnection.BaseUrl}");

    var choice = ShowMainMenu();
    switch (choice)
    {
        case "Browse Local Movies":
            await BrowseLocalMoviesAsync();
            break;
        case "Host Room":
        case "Join Room":
            var result = await RoomScreen.RunAsync(choice == "Host Room", PickMovie);
            if (result is not null)
                ShowMessage(result);
            break;
        case "Settings":
            ChooseMode();
            break;
        case "Test Server Connection":
            AnsiConsole.Clear();
            var passed = await ServerConnection.CheckAsync();
            ShowMessage(passed ? "Server check passed." : "Check the server address, network and firewall.");
            break;
        case "Exit":
            AnsiConsole.WriteLine("Thanks for using Watch2Gether. Goodbye!");
            return;
    }
}

static void ChooseMode()
{
    var mode = AnsiConsole.Prompt(new SelectionPrompt<string>().Title("Room connection")
        .AddChoices("Local / LAN host", "LAN guest", "Internet", "Back"));
    var previous = ServerConnection.Override;
    switch (mode)
    {
        case "Local / LAN host":
            ServerConnection.Override = "http://127.0.0.1:5178";
            break;
        case "LAN guest":
            var address = AnsiConsole.Ask<string>("Private server address including port?");
            ServerConnection.Override = address.StartsWith("http://") ? address : "http://" + address;
            break;
        case "Internet":
            var cloud = ServerConnection.CloudUrl();
            if (cloud == null)
            {
                ShowMessage("No internet relay configured. Supply an HTTPS origin in cloud-url.txt or WATCH2GETHER_CLOUD_URL.");
                return;
            }
            ServerConnection.Override = cloud;
            break;
        default: return;
    }
    if (!ServerConnection.Configure())
    {
        ServerConnection.Override = previous;
        ShowMessage(ServerConnection.InvalidAddress);
    }
}

static void ShowBanner()
{
    if (AnsiConsole.Profile.Width < 96)
    {
        AnsiConsole.Write(new FigletText("Watch2").Color(Color.White));
        AnsiConsole.Write(new FigletText("Gether").Color(Color.White));
        return;
    }

    AnsiConsole.Write(new FigletText("Watch2Gether").Color(Color.White));
}

static string ShowMainMenu()
{
    return AnsiConsole.Prompt(
        new SelectionPrompt<string>()
            .Title("[bold]Main menu[/]  [grey]Use arrow keys and Enter[/]")
            .HighlightStyle(new Style(Color.Cyan1))
            .AddChoices("Browse Local Movies", "Host Room", "Join Room", "Settings", "Test Server Connection", "Exit"));
}

static string? PickMovie()
{
    AnsiConsole.Clear();
    const string back = "Back to main menu";
    List<string> movies;
    string downloads;
    try
    {
        downloads = MovieDiscovery.GetDownloadsFolder();
        movies = MovieDiscovery.FindMovies(downloads);
    }
    catch (DirectoryNotFoundException)
    {
        ShowMessage("Downloads folder not found. Check its location and try again.");
        return null;
    }
    catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException)
    {
        ShowMessage("Access denied. Check your permissions for Downloads.");
        return null;
    }
    catch (IOException error)
    {
        ShowMessage($"Could not read Downloads. {error.Message}");
        return null;
    }

    if (movies.Count == 0)
    {
        ShowMessage("No supported videos found in Downloads.");
        return null;
    }

    var selected = AnsiConsole.Prompt(
        new SelectionPrompt<string>()
            .Title("[bold]Movies in Downloads[/]")
            .PageSize(10)
            .UseConverter(path => path == back ? back : Markup.Escape(Path.GetRelativePath(downloads, path)))
            .AddChoices(movies.Append(back)));

    return selected == back ? null : selected;
}

static async Task BrowseLocalMoviesAsync()
{
    var selected = PickMovie();
    if (selected is null)
        return;

    AnsiConsole.WriteLine($"Opening {selected}");
    var playbackError = await MediaPlayerService.PlayAsync(selected);
    if (playbackError is not null)
    {
        ShowMessage(playbackError);
    }
}

static void ShowMessage(string message)
{
    AnsiConsole.WriteLine(message);
    AnsiConsole.MarkupLine("[grey]Press any key to return to the menu.[/]");
    Console.ReadKey(intercept: true);
}
