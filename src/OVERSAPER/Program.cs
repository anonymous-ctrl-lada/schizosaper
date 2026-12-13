using Oversaper.Core.Model;
using Oversaper.View;

namespace Oversaper;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.SetHighDpiMode(HighDpiMode.SystemAware);

        var store = HighScoreStore.CreateDefault();
        Application.Run(new GameForm(new GameModel(store), store));
    }
}
