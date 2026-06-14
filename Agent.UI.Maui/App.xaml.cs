using System.Diagnostics;

namespace Agent.UI.Maui;

public partial class App : Application
{
    private Process? _hostProcess;

	public App()
	{
		InitializeComponent();

        // Launch the Background Host for local development
        try
        {
            var hostProjectPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../../../Agent.Host"));
            
            _hostProcess = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "dotnet",
                    Arguments = "run",
                    WorkingDirectory = hostProjectPath,
                    UseShellExecute = true,
                    CreateNoWindow = false
                }
            };
            _hostProcess.Start();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[Warning] Could not start Agent.Host automatically: {ex.Message}");
        }
	}

	protected override Window CreateWindow(IActivationState? activationState)
	{
        var window = new Window(new AppShell());
        window.Destroying += (s, e) =>
        {
            try
            {
                if (_hostProcess != null && !_hostProcess.HasExited)
                {
                    _hostProcess.Kill(true);
                }
            }
            catch { }
        };
		return window;
	}
}