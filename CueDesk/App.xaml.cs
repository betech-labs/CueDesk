using System.Windows;
namespace CueDesk;
public partial class App : Application
{
    void OnStart(object sender, StartupEventArgs e)
    {
        if (e.Args is ["--check"])
        {
            var window = new MainWindow(false);
            window.ShowExample("draft");
            window.ApplyNext();
            var ok = window.Post.Text.Length > 0 && window.Reply.Text.Length == 0;
            window.ToggleAll();
            window.ApplyNext();
            ok &= window.Mode.Count == 0 && window.Reply.Text.Length == 0;
            ok &= window.CheckReport().Contains("Local plan parser     Pass");
            Shutdown(ok ? 0 : 1);
            return;
        }
        if (e.Args.Length != 0)
        {
            Shutdown(DraftBatch.Run(e.Args));
            return;
        }
        new MainWindow().Show();
    }
}
