using System.Windows;

namespace CueDesk;

public partial class Settings : Window
{
    readonly CancellationTokenSource closing = new();
    public Profile Value { get; private set; }
    public string Key => Secret.Password.Trim();

    public Settings(Profile profile, string key, bool allowRequests = true)
    {
        InitializeComponent();
        Value = profile;
        Fetch.IsEnabled = allowRequests;
        if (!allowRequests) Hint.Text = "AI requests paused. Re-enable AI in the main window to load models.";
        Endpoint.Text = profile.Url;
        Secret.Password = key;
        Model.Text = profile.Model;
        Remember.IsChecked = profile.Encrypted.Length != 0;
        Closed += (_, _) => closing.Cancel();
    }

    void Changed(object sender, RoutedEventArgs e)
    {
        if (Secret == null || Model == null) return;
        Secret.Clear();
        Model.ItemsSource = null;
        Model.Text = "";
    }

    async void FetchClick(object sender, RoutedEventArgs e)
    {
        Fetch.IsEnabled = Endpoint.IsEnabled = Secret.IsEnabled = false;
        Hint.Text = "Loading available models…";
        try
        {
            var result = await Provider.Request(Endpoint.Text, Key, null, null, closing.Token);
            var models = result.Split('\n', StringSplitOptions.RemoveEmptyEntries);
            Model.ItemsSource = models;
            Hint.Text = models.Length == 0 ? "No models returned. Enter an ID manually."
                : $"{models.Length} available. Choose one from the list.";
            Model.IsDropDownOpen = models.Length > 0;
        }
        catch (InvalidDataException ex) { Hint.Text = ex.Message; }
        catch (Exception) { Hint.Text = "Unable to list models. Check the URL or type a model ID."; }
        finally { Fetch.IsEnabled = Endpoint.IsEnabled = Secret.IsEnabled = true; }
    }

    void Visit(object sender, RoutedEventArgs e) => MainWindow.Visit("bestapi");

    void SaveClick(object sender, RoutedEventArgs e)
    {
        try
        {
            Value = Profile.Create(Endpoint.Text, Model.Text, Key, Remember.IsChecked == true);
            Value.Save();
            DialogResult = true;
        }
        catch (InvalidDataException ex) { Hint.Text = ex.Message; }
        catch (Exception) { Hint.Text = "Could not save provider settings for this Windows user."; }
    }
}
