using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.Logging;
using Agent.Core;

namespace Agent.UI.Maui;

public partial class MainPage : ContentPage
{
    private HubConnection _hubConnection;
    private readonly ILogger<MainPage> _logger;
    private string _selectedCvPath = string.Empty;

    public MainPage(ILogger<MainPage> logger)
    {
        InitializeComponent();
        _logger = logger;

        _hubConnection = new HubConnectionBuilder()
            .WithUrl("http://localhost:5033/agentHub")
            .WithAutomaticReconnect()
            .Build();

        _hubConnection.On<string, string>("TaskFailed", (taskName, message) =>
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                StatusLabel.Text = $"Error: {message}";
                StatusLabel.TextColor = Colors.Red;
                StartAgentButton.IsEnabled = true;
            });
            _logger.LogError("Task {TaskName} failed: {Message}", taskName, message);
        });

        _hubConnection.On<string>("TaskCompleted", (taskName) =>
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                StatusLabel.Text = $"Task '{taskName}' completed successfully!";
                StatusLabel.TextColor = Colors.Green;
                StartAgentButton.IsEnabled = true;
            });
            _logger.LogInformation("Task {TaskName} completed.", taskName);
        });

        _hubConnection.On<string, string>("RequestUserIntervention", async (question) =>
        {
            _logger.LogInformation("Agent requested intervention: {Question}", question);
            string answer = await MainThread.InvokeOnMainThreadAsync(async () =>
            {
                return await DisplayAlertAsync("AI Needs Help", question, "Submit", "Cancel");
            });
            return answer ?? string.Empty;
        });
    }

    private Task<string> DisplayAlertAsync(string v1, string question, string v2, string v3)
    {
        return DisplayPromptAsync(v1, question, v2, v3);
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        RefreshHistoryUI();
        AutoConsentSwitch.IsToggled = Preferences.Default.Get("AutoConsentCookies", true);
    }

    private void OnAutoConsentToggled(object sender, ToggledEventArgs e)
    {
        Preferences.Default.Set("AutoConsentCookies", e.Value);
    }

    private void RefreshHistoryUI()
    {
        var topUrls = HistoryManager.GetUrls().Take(3).ToList();
        var topCvs = HistoryManager.GetCvs().Take(3).ToList();
        
        BindableLayout.SetItemsSource(TopUrlsLayout, topUrls);
        BindableLayout.SetItemsSource(TopCvsLayout, topCvs);

        // Auto-select top if empty
        if (string.IsNullOrWhiteSpace(UrlsEditor.Text) && topUrls.Any())
            UrlsEditor.Text = topUrls.First();

        if (string.IsNullOrWhiteSpace(_selectedCvPath) && topCvs.Any())
        {
            _selectedCvPath = topCvs.First();
            CvPathLabel.Text = System.IO.Path.GetFileName(_selectedCvPath);
            CvPathLabel.TextColor = Colors.White;
        }
    }

    private void OnTopUrlClicked(object sender, EventArgs e)
    {
        if (sender is Button btn && btn.CommandParameter is string url)
        {
            UrlsEditor.Text = url;
        }
    }

    private void OnTopCvClicked(object sender, EventArgs e)
    {
        if (sender is Button btn && btn.CommandParameter is string cv)
        {
            _selectedCvPath = cv;
            CvPathLabel.Text = System.IO.Path.GetFileName(cv);
            CvPathLabel.TextColor = Colors.White;
        }
    }

    private async void OnViewUrlHistoryClicked(object sender, EventArgs e)
    {
        var historyPage = new HistoryPage("URL");
        historyPage.OnItemSelectedEvent += (url) => { UrlsEditor.Text = url; };
        await Navigation.PushModalAsync(historyPage);
    }

    private async void OnViewCvHistoryClicked(object sender, EventArgs e)
    {
        var historyPage = new HistoryPage("CV");
        historyPage.OnItemSelectedEvent += (cv) => 
        { 
            _selectedCvPath = cv;
            CvPathLabel.Text = System.IO.Path.GetFileName(cv);
            CvPathLabel.TextColor = Colors.White;
        };
        await Navigation.PushModalAsync(historyPage);
    }

    private async void OnSelectCvClicked(object sender, EventArgs e)
    {
        try
        {
            var result = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = "Please select a PDF CV file",
                FileTypes = FilePickerFileType.Pdf
            });

            if (result != null)
            {
                _selectedCvPath = result.FullPath;
                CvPathLabel.Text = result.FileName;
                CvPathLabel.TextColor = Colors.White;
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "File picker error");
            Console.WriteLine($"[FilePicker Error]: {ex.Message}");
            await DisplayAlert("Error", $"File picker failed: {ex.Message}", "OK");
        }
    }

    private async void OnStartAgentClicked(object sender, EventArgs e)
    {
        string selectedTaskName = TaskPicker.SelectedItem as string;
        if (string.IsNullOrEmpty(selectedTaskName)) return;

        // Save History
        var urls = UrlsEditor.Text?.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).ToList() ?? new List<string>();
        if (urls.Count > 0)
        {
            foreach(var u in urls) HistoryManager.AddUrl(u);
        }
        
        if (!string.IsNullOrWhiteSpace(_selectedCvPath))
        {
            HistoryManager.AddCv(_selectedCvPath);
        }

        RefreshHistoryUI();

        StartAgentButton.IsEnabled = false;
        StatusLabel.Text = $"Starting '{selectedTaskName}' in the background...";
        StatusLabel.TextColor = Colors.Blue;

        try
        {
            if (_hubConnection.State == HubConnectionState.Disconnected)
            {
                await _hubConnection.StartAsync();
            }

            if (urls.Count == 0)
            {
                await DisplayAlert("Validation Error", "Please provide at least one target URL.", "OK");
                StartAgentButton.IsEnabled = true;
                StatusLabel.Text = "Ready.";
                return;
            }

            if (selectedTaskName == "Apply for Jobs" && string.IsNullOrWhiteSpace(_selectedCvPath))
            {
                await DisplayAlert("Validation Error", "Please select a CV (PDF) before starting the job application task.", "OK");
                StartAgentButton.IsEnabled = true;
                StatusLabel.Text = "Ready.";
                return;
            }

            var payload = new AutomationPayload
            {
                TargetUrls = urls,
                CvFilePath = _selectedCvPath,
                AutoConsentCookies = AutoConsentSwitch.IsToggled,
                CustomInstructions = CustomInstructionsEditor.Text ?? ""
            };

            await _hubConnection.InvokeAsync("StartTask", selectedTaskName, payload);
        }
        catch (Exception ex)
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                StatusLabel.Text = $"Error: {ex.Message}";
                StatusLabel.TextColor = Colors.Red;
            });
            _logger.LogError(ex, "Full Error starting Agent Host connection");
            Console.WriteLine($"[Full Error]: {ex}");
            StartAgentButton.IsEnabled = true;
        }
    }
}
