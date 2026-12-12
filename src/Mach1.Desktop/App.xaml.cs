using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;
using Mach1.Core;

namespace Mach1.Desktop;

public partial class App : System.Windows.Application
{
    private Mutex? _instance;
    private EventWaitHandle? _activate;
    private RegisteredWaitHandle? _activationRegistration;
    private Forms.NotifyIcon? _tray;
    private MainViewModel? _viewModel;
    private bool _exit;
    private bool _smoke;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Length == 3 && e.Args[0] is "--cpu-sensor-helper" or "--cpu-helper-smoke")
        {
            try
            {
                if (int.TryParse(e.Args[2], out var parentId)) await CpuSensorHelper.RunChildAsync(e.Args[1], parentId, e.Args[0] == "--cpu-helper-smoke");
                Shutdown(0);
            }
            catch (Exception) { Shutdown(1); }
            return;
        }
        if (e.Args.SequenceEqual(new[] { "--uninstall-cleanup" }))
        {
            // MSI uninstall only: do not enter normal startup, sensors or any HID path.
            try { WindowsIntegration.SetStartWithWindows(false); Shutdown(0); }
            catch (Exception) { Shutdown(1); }
            return;
        }
        _smoke = e.Args.Contains("--smoke-test");
        var suffix = _smoke ? ".Smoke" : "";
        _instance = new Mutex(true, @"Local\MACH1DisplayController.Instance" + suffix, out var first);
        _activate = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\MACH1DisplayController.Activate" + suffix);
        if (!first) { _activate.Set(); _instance.Dispose(); _instance = null; Shutdown(0); return; }
        ApplyContrast();
        SystemParameters.StaticPropertyChanged += OnSystemParametersChanged;
        DispatcherUnhandledException += OnUnhandled;
        _activationRegistration = ThreadPool.RegisterWaitForSingleObject(_activate, (_, _) => Dispatcher.BeginInvoke(ShowWindow), null, Timeout.Infinite, false);
        try
        {
            if (_smoke)
            {
                // Full fake flow, isolated configuration. Never discover HID, read physical sensors or write startup.
                var bindingErrors = new BindingErrorListener();
                PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;
                PresentationTraceSources.DataBindingSource.Listeners.Add(bindingErrors);
                var smokeDirectory = Path.Combine(AppContext.BaseDirectory, "smoke-data", Guid.NewGuid().ToString("N"));
                _viewModel = new MainViewModel(smokeDirectory, offline: true);
                await _viewModel.InitializeAsync();
                MainWindow = new MainWindow { DataContext = _viewModel };
                MainWindow.Show(); MainWindow.UpdateLayout();
                foreach (var tab in FindChildren<System.Windows.Controls.TabControl>(MainWindow))
                    for (var i = 0; i < tab.Items.Count; i++) { tab.SelectedIndex = i; MainWindow.UpdateLayout(); }
                await ((AsyncCommand)_viewModel.NewProfileCommand).ExecuteAsync();
                _viewModel.ProfileName = "Perfil smoke";
                _viewModel.BarSensorId = "sim:cpu:Temperature";
                _viewModel.TopSensorId = "sim:gpu-a:Temperature";
                _viewModel.BottomSensorId = "sim:gpu-b:Temperature";
                _viewModel.BarPicker.SetBinding(new("sim:cpu:Temperature", MetricKind.Temperature));
                _viewModel.TopPicker.SetBinding(new("sim:gpu-a:Temperature", MetricKind.Temperature));
                _viewModel.BottomPicker.SetBinding(new("sim:gpu-b:Temperature", MetricKind.Temperature));
                _viewModel.Favorite = true;
                _viewModel.BottomPicker.Kind = MetricKind.Power;
                _viewModel.BottomPicker.DeviceId = "sim:gpu-b";
                if (_viewModel.BottomPicker.Resolve()?.SensorId != "sim:gpu-b:Power") throw new InvalidOperationException("Seleção tipo/dispositivo falhou.");
                _viewModel.BottomPicker.Kind = MetricKind.Temperature;
                _viewModel.BottomPicker.DeviceId = "sim:gpu-b";
                await ((AsyncCommand)_viewModel.SaveProfileCommand).ExecuteAsync();
                await ((AsyncCommand)_viewModel.UseProfileCommand).ExecuteAsync();
                // Exercise the actual editor path with a single GPU in all fields.
                _viewModel.BarPicker.DeviceId = "sim:gpu-a";
                _viewModel.TopPicker.DeviceId = "sim:gpu-a";
                _viewModel.BottomPicker.DeviceId = "sim:gpu-a";
                await ((AsyncCommand)_viewModel.SaveAndUseProfileCommand).ExecuteAsync();
                if (_viewModel.SelectedProfile is not { } repeated || repeated.Bar.SensorId != "sim:gpu-a:Temperature" ||
                    repeated.Top.SensorId != repeated.Bar.SensorId || repeated.Bottom.SensorId != repeated.Bar.SensorId)
                    throw new InvalidOperationException("A mesma GPU não foi preservada nos três campos.");
                await ((AsyncCommand)_viewModel.OffCommand).ExecuteAsync();
                await Task.Delay(1200);
                if (_viewModel.PreviewTop != "Apagado") throw new InvalidOperationException("OFF preview was overwritten.");
                await ((AsyncCommand)_viewModel.OnCommand).ExecuteAsync();
                await ((AsyncCommand)_viewModel.SaveSettingsCommand).ExecuteAsync();
                await Task.Delay(1200);
                if (_viewModel.PreviewTop == "—" || _viewModel.Mode != "USB indisponível")
                    throw new InvalidOperationException("Smoke preview/mode invalid.");
                var saved = await new Mach1.Application.ConfigurationStore(smokeDirectory).LoadAsync();
                if (!saved.Profiles.Any(p => p.Name == "Perfil smoke" && p.Favorite)) throw new InvalidOperationException("Profile was not persisted.");
                foreach (var guardedCommand in new[] { _viewModel.RealSensorsCommand, _viewModel.EnableCpuHelperCommand, _viewModel.HardwareCommand,
                    _viewModel.SingleSendCommand, _viewModel.DiagnoseCommand, _viewModel.ApplyStartupCommand })
                {
                    try { await ((AsyncCommand)guardedCommand).ExecuteAsync(); throw new Exception("Offline guard bypassed."); }
                    catch (InvalidOperationException) { /* Expected: guard is before native access or confirmation. */ }
                }
                foreach (var tab in FindChildren<System.Windows.Controls.TabControl>(MainWindow)) tab.SelectedIndex = 0;
                MainWindow.UpdateLayout();
                Capture(MainWindow, "smoke-dashboard.png");
                var navigation = (System.Windows.Controls.TabControl)MainWindow.FindName("Navigation");
                navigation.SelectedIndex = 1; MainWindow.UpdateLayout();
                Capture(MainWindow, "smoke-profiles.png");
                var picker = (System.Windows.Controls.ComboBox)MainWindow.FindName("BarBox");
                if (FindChildren<System.Windows.Controls.TextBlock>(picker).Any(t => t.Text.Contains("SensorDescriptor", StringComparison.Ordinal)))
                    throw new InvalidOperationException("Sensor picker renders a debug record instead of its label.");
                picker.IsDropDownOpen = true;
                await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                MainWindow.UpdateLayout();
                var popup = (System.Windows.Controls.Primitives.Popup)picker.Template.FindName("PART_Popup", picker);
                if (popup.Child is not FrameworkElement popupContent || popupContent.ActualHeight <= 0)
                    throw new InvalidOperationException("Sensor popup did not open.");
                Capture(popupContent, "smoke-sensor-popup.png");
                if (popupContent.ActualHeight > 302) throw new InvalidOperationException("Sensor popup exceeds its height limit.");
                foreach (var item in FindChildren<System.Windows.Controls.ComboBoxItem>(popupContent))
                {
                    var border = FindChildren<System.Windows.Controls.Border>(item).First();
                    if (item.Foreground is SolidColorBrush foreground && border.Background is SolidColorBrush background && Contrast(foreground.Color, background.Color) < 4.5)
                        throw new InvalidOperationException("Sensor picker text contrast is below 4.5:1.");
                }
                picker.IsDropDownOpen = false;
                navigation.SelectedIndex = 2; MainWindow.UpdateLayout(); Capture(MainWindow, "smoke-sensors.png");
                foreach (var button in FindChildren<System.Windows.Controls.Button>(MainWindow).Where(b => b.IsEnabled))
                {
                    if (button.Background is not SolidColorBrush buttonBackground) continue;
                    foreach (var label in FindChildren<System.Windows.Controls.TextBlock>(button))
                        if (label.Foreground is SolidColorBrush text && Contrast(text.Color, buttonBackground.Color) < 4.5)
                            throw new InvalidOperationException("Button text contrast is below 4.5:1.");
                }
                // Reproduce real-shaped IDs and a null CPU reading, entirely from a fake provider.
                await _viewModel.DisposeAsync();
                _viewModel = new MainViewModel(Path.Combine(smokeDirectory, "missing-cpu"), offline: true, testProvider: new MissingCpuFixture());
                await _viewModel.InitializeAsync(); MainWindow.DataContext = _viewModel;
                navigation.SelectedIndex = 0;
                await Task.Delay(150);
                MainWindow.UpdateLayout();
                if (!_viewModel.HardwareReadiness.Contains("Barra:", StringComparison.Ordinal) || _viewModel.CanUseHardware || _viewModel.PreviewTop != "—")
                    throw new InvalidOperationException("Missing CPU did not block the mixed profile with a precise reason.");
                Capture(MainWindow, "smoke-missing-cpu.png");
                _viewModel.SuggestedTemplateIndex = 2;
                await ((AsyncCommand)_viewModel.AutoBindMixedCommand).ExecuteAsync();
                await ((AsyncCommand)_viewModel.SaveAndUseProfileCommand).ExecuteAsync();
                await Task.Delay(1200);
                if (_viewModel.PreviewTop != "039" || !_viewModel.HardwareReadiness.StartsWith("Aguardando conexão", StringComparison.Ordinal))
                    throw new InvalidOperationException("GPU-only profile must work independently of missing CPU.");
                if (_viewModel.CanUseHardware || _viewModel.Mode != "USB indisponível") throw new InvalidOperationException("Offline scenario enabled hardware.");
                await using (var cpuPipe = await CpuSensorHelper.StartAsync(CancellationToken.None, fakeForSmoke: true))
                {
                    for (var attempt = 0; attempt < 20 && cpuPipe.Current.Count == 0; attempt++) await Task.Delay(50);
                    if (cpuPipe.Current.SingleOrDefault()?.Value != 39) throw new InvalidOperationException("CPU helper pipe fake failed.");
                }
                PresentationTraceSources.DataBindingSource.Listeners.Remove(bindingErrors);
                if (bindingErrors.ErrorCount > 0) throw new InvalidOperationException("WPF binding errors: " + bindingErrors.Messages);
                await _viewModel.DisposeAsync();
                _exit = true; Shutdown(0); return;
            }
            _viewModel = new MainViewModel();
            MainWindow = new MainWindow { DataContext = _viewModel };
            MainWindow.Closing += OnClosing;
            MainWindow.StateChanged += (_, _) => { if (_viewModel.MinimizeToTray && MainWindow.WindowState == WindowState.Minimized) MainWindow.Hide(); };
            CreateTray();
            _viewModel.ConnectionProblem += message => _tray?.ShowBalloonTip(6000, "MACH1 · conexão", message, Forms.ToolTipIcon.Warning);
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            await _viewModel.LoadPreferencesAsync();
            MainWindow.IsEnabled = false;
            if (!_viewModel.StartMinimized && !e.Args.Contains("--minimized")) MainWindow.Show();
            try { await _viewModel.InitializeAsync(); }
            finally { MainWindow.IsEnabled = true; }
        }
        catch (Exception ex)
        {
            if (_smoke) { File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "smoke-failure.txt"), ex.ToString()); _exit = true; Shutdown(1); return; }
            new Mach1.Application.LocalLog(Path.Combine(Mach1.Application.ConfigurationStore.DefaultDirectory, "logs")).Write("startup.failed", ex);
            MessageBox.Show($"Não foi possível iniciar: {ex.Message}\nConsulte os logs locais para os detalhes.", "MACH1", MessageBoxButton.OK, MessageBoxImage.Error);
            _exit = true; Shutdown(1);
        }
    }

    private static IEnumerable<T> FindChildren<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(parent); index++)
        {
            var child = VisualTreeHelper.GetChild(parent, index);
            if (child is T match) yield return match;
            foreach (var descendant in FindChildren<T>(child)) yield return descendant;
        }
    }

    private static void Capture(FrameworkElement visual, string filename)
    {
        visual.UpdateLayout();
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(visual.ActualWidth),
            (int)Math.Ceiling(visual.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder();
        encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using var output = File.Create(Path.Combine(AppContext.BaseDirectory, filename)); encoder.Save(output);
    }

    private static double Contrast(Color first, Color second)
    {
        static double Channel(byte value) { var normalized = value / 255.0; return normalized <= 0.04045 ? normalized / 12.92 : Math.Pow((normalized + 0.055) / 1.055, 2.4); }
        static double Luminance(Color value) => 0.2126 * Channel(value.R) + 0.7152 * Channel(value.G) + 0.0722 * Channel(value.B);
        var a = Luminance(first); var b = Luminance(second); return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private sealed class MissingCpuFixture : ISensorProvider
    {
        public string Status => "Cenário offline: CPU sem leitura, duas GPUs válidas. Nenhum acesso físico.";
        public Task<IReadOnlyList<SensorReading>> ReadAsync(CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); var now = DateTimeOffset.UtcNow;
            IReadOnlyList<SensorReading> rows =
            [
                new(new("lhm:/intelcpu/0/temperature/0", "lhm:/intelcpu/0", "CPU (teste)", "CPU Package", MetricKind.Temperature, "LHM"), null, now, "Sem leitura"),
                new(new("nvml:uuid:GPU-test-a:Temperature", "nvml:uuid:GPU-test-a", "RTX 3070 (teste)", "GPU Core", MetricKind.Temperature, "NVML"), 39, now),
                new(new("nvml:uuid:GPU-test-a:Power", "nvml:uuid:GPU-test-a", "RTX 3070 (teste)", "GPU Power", MetricKind.Power, "NVML"), 50, now),
                new(new("nvml:uuid:GPU-test-b:Temperature", "nvml:uuid:GPU-test-b", "RTX 3060 Ti (teste)", "GPU Core", MetricKind.Temperature, "NVML"), 36, now)
            ];
            return Task.FromResult(rows);
        }
        public void Dispose() { }
    }

    private void CreateTray()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Abrir MACH1", null, (_, _) => Dispatcher.BeginInvoke(ShowWindow));
        menu.Items.Add("Simulação / revogar USB", null, (_, _) => Dispatcher.BeginInvoke(async () =>
        {
            try { if (_viewModel is not null) await _viewModel.SimulationAsync(); }
            catch (Exception) { ShowWindow(); }
        }));
        menu.Items.Add("Sair", null, (_, _) => Dispatcher.BeginInvoke(async () => await ExitAsync()));
        _tray = new Forms.NotifyIcon { Text = "MACH1 Display Controller", Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Application,
            ContextMenuStrip = menu, Visible = true };
        _tray.DoubleClick += (_, _) => Dispatcher.BeginInvoke(ShowWindow);
    }
    private void ShowWindow() { if (MainWindow is null) return; MainWindow.Show(); MainWindow.WindowState = WindowState.Normal; MainWindow.Activate(); }
    private async void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_exit) return;
        e.Cancel = true;
        if (_viewModel?.CloseToTray == true) MainWindow.Hide();
        else await ExitAsync();
    }
    private async Task ExitAsync()
    {
        if (_exit) return;
        _exit = true;
        if (MainWindow is not null) MainWindow.IsEnabled = false;
        if (_tray is not null) _tray.Visible = false;
        if (_viewModel is not null) await _viewModel.DisposeAsync();
        Shutdown();
    }
    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e) => Dispatcher.BeginInvoke(async () =>
    {
        if (_viewModel is not null && e.Mode is PowerModes.Suspend or PowerModes.Resume)
        {
            try { await _viewModel.SuspendAsync(e.Mode == PowerModes.Resume); }
            catch (Exception) { ShowWindow(); }
        }
    });
    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        if (_smoke) { Shutdown(2); return; }
        new Mach1.Application.LocalLog(Path.Combine(Mach1.Application.ConfigurationStore.DefaultDirectory, "logs")).Write("ui.unhandled", e.Exception);
        // Stop, never continue a session whose UI state is uncertain.
        e.Handled = true;
        _ = ExitAsync();
    }
    private void OnSystemParametersChanged(object? sender, PropertyChangedEventArgs e) { if (e.PropertyName == nameof(SystemParameters.HighContrast)) ApplyContrast(); }
    private void ApplyContrast()
    {
        Resources["WindowBrush"] = SystemParameters.HighContrast ? SystemColors.WindowBrush : new SolidColorBrush(Color.FromRgb(16, 21, 30));
        Resources["PanelBrush"] = SystemParameters.HighContrast ? SystemColors.ControlBrush : new SolidColorBrush(Color.FromRgb(27, 36, 50));
        Resources["TextBrush"] = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : new SolidColorBrush(Color.FromRgb(240, 244, 252));
        Resources["AccentBrush"] = SystemParameters.HighContrast ? SystemColors.HighlightBrush : new SolidColorBrush(Color.FromRgb(88, 229, 188));
        Resources["InputBrush"] = SystemParameters.HighContrast ? SystemColors.WindowBrush : new SolidColorBrush(Color.FromRgb(16, 24, 39));
        Resources["BorderBrush"] = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : new SolidColorBrush(Color.FromRgb(43, 57, 78));
        Resources["MutedBrush"] = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : new SolidColorBrush(Color.FromRgb(169, 184, 206));
        Resources["SelectionBrush"] = SystemParameters.HighContrast ? SystemColors.ControlBrush : new SolidColorBrush(Color.FromRgb(36, 67, 63));
        Resources["WarningBrush"] = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : new SolidColorBrush(Color.FromRgb(242, 191, 123));
    }
    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemParameters.StaticPropertyChanged -= OnSystemParametersChanged;
        _activationRegistration?.Unregister(null); _activate?.Dispose(); _tray?.Dispose();
        if (_instance is not null) { _instance.ReleaseMutex(); _instance.Dispose(); }
        base.OnExit(e);
    }

    private sealed class BindingErrorListener : TraceListener
    {
        public int ErrorCount { get; private set; }
        public string Messages { get; private set; } = "";
        public override void Write(string? message) { ErrorCount++; Messages += message; }
        public override void WriteLine(string? message) { ErrorCount++; Messages += message + Environment.NewLine; }
    }
}
