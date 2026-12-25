using Spectre.Console;

while (true)
{
    AnsiConsole.Clear();
    ShowBanner();

    switch (ShowMainMenu())
    {
        case "Browse Local Movies":
            ShowPlaceholder("Browsing your Downloads folder is coming soon.");
            break;
        case "Host Room":
            ShowPlaceholder("Creating a watch room is coming soon.");
            break;
        case "Join Room":
            ShowPlaceholder("Joining a room with a code is coming soon.");
            break;
        case "Settings":
            ShowPlaceholder("Playback settings are coming soon.");
            break;
        case "Exit":
            AnsiConsole.WriteLine("Thanks for using Watch2Gether. Goodbye!");
            return;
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
            .AddChoices("Browse Local Movies", "Host Room", "Join Room", "Settings", "Exit"));
}

static void ShowPlaceholder(string message)
{
    AnsiConsole.WriteLine(message);
    AnsiConsole.MarkupLine("[grey]Press any key to return to the menu.[/]");
    Console.ReadKey(intercept: true);
}
