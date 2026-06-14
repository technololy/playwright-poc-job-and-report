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

        string savedUrls = Preferences.Default.Get("LastUsedUrls", "");
        string savedCvPath = Preferences.Default.Get("LastUsedCv", "");

        if (!string.IsNullOrEmpty(savedUrls))
        {
            UrlsEditor.Text = savedUrls;
        }

        if (!string.IsNullOrEmpty(savedCvPath))
        {
            _selectedCvPath = savedCvPath;
            CvPathLabel.Text = System.IO.Path.GetFileName(savedCvPath);
            CvPathLabel.TextColor = Colors.White;
        }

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
                return await DisplayPromptAsync("AI Needs Help", question, "Submit", "Cancel");
            });
            return answer ?? string.Empty;
        });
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

        Preferences.Default.Set("LastUsedUrls", UrlsEditor.Text ?? "");
        Preferences.Default.Set("LastUsedCv", _selectedCvPath ?? "");

        StartAgentButton.IsEnabled = false;
        StatusLabel.Text = $"Starting '{selectedTaskName}' in the background...";
        StatusLabel.TextColor = Colors.Blue;

        try
        {
            if (_hubConnection.State == HubConnectionState.Disconnected)
            {
                await _hubConnection.StartAsync();
            }

            var urls = UrlsEditor.Text?.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).ToList() ?? new List<string>();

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
                CvFilePath = _selectedCvPath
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
