using Spectre.Console;
using Watch2Gether.Client.Services;

namespace Watch2Gether.Client.UI;

internal static class QualityMenu
{
    public static Quality? Choose(int guests, out bool adaptive)
    {
        var menu = new SelectionPrompt<string>().Title("Streaming quality")
            .AddChoices("Original", "Auto").AddChoices(Quality.Profiles.Select(q => q.Name));
        var choice = AnsiConsole.Prompt(menu);
        adaptive = choice == "Auto";
        if (choice == "Original") return null;
        if (choice != "Auto") return Quality.Profiles.Single(q => q.Name == choice);

        var upload = AnsiConsole.Prompt(new TextPrompt<double>("Available upload in Mbps")
            .Validate(n => double.IsFinite(n) && n > 0));
        var seats = AnsiConsole.Prompt(new TextPrompt<int>("Expected guests (1-9)")
            .DefaultValue(Math.Max(1, guests)).Validate(n => n >= Math.Max(1, guests) && n <= 9));
        if (upload * 800 / seats < 596)
            AnsiConsole.WriteLine("Even Data Saver may buffer at this upload speed.");
        return Quality.Fit(upload, seats);
    }
}
