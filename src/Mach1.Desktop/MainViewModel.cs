using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using Mach1.Application;
using Mach1.Core;
using Mach1.Hid;
using Mach1.Sensors;
using Microsoft.Win32;

namespace Mach1.Desktop;

public sealed class SensorRow(SensorReading reading) : Observable
{
    private SensorReading _reading = reading;
    public SensorDescriptor Sensor => _reading.Sensor;
    public string Name => Sensor.Label;
    public string Id => Sensor.Id;
    public string Pci => Sensor.PciBusId ?? "—";
    public string Value => _reading.IsValid(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(5)) ?
        $"{_reading.Value:0.0} {Sensor.Unit}" : "Sem leitura";
    public string Timestamp => _reading.Timestamp.ToLocalTime().ToString("HH:mm:ss");
    public string State => _reading.Error ?? (_reading.IsValid(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(5)) ? "Disponível" : "Inválido ou expirado");
    public void Update(SensorReading value)
    {
        _reading = value;
        foreach (var name in new[] { nameof(Sensor), nameof(Name), nameof(Id), nameof(Pci), nameof(Value), nameof(Timestamp), nameof(State) }) Changed(name);
    }
}

public sealed record DeviceCard(string Name, string Value, string Detail);

public sealed class MainViewModel : Observable, IAsyncDisposable
{
    private readonly ConfigurationStore _store;
    private readonly LocalLog _log;
    private readonly bool _offline;
    private readonly SafeDisplayQueue _queue = new(new FakeHidTransport());
    private readonly ProfileRotation _rotation = new();
    private readonly SemaphoreSlim _control = new(1);
    private readonly SemaphoreSlim _sensorGate = new(1);
    private readonly CancellationTokenSource _stop = new();
    private ISensorProvider _provider = new SimulatedSensors();
    private Task? _loop;
    private AppConfiguration _config = new();
    private IReadOnlyList<SensorReading> _readings = [];
    private bool _continuous = true;
    private bool _displayOff;
    private bool _realSensors;
    private bool _disposing;
    private ICpuSensorReader? _cpuHelper;
    private bool _hardwareFault;
    private bool _preferencesLoaded;
    private bool _automaticConnection;
    private bool _suspended;
    private bool _connectionFailureNotified;
    private readonly DisplayReconnectSchedule _reconnect = new();
    public event Action<string>? ConnectionProblem;
    private readonly string _faultFile;
    private string _status = "Bem-vindo. Simulação ativa; nenhum acesso HID autorizado.";
    private string _lastError = "";
    private string _sensorStatus = "Simulação";
    private string _previewTop = "—", _previewBottom = "—", _previewUnit = "°C", _bar = "—", _warning = "";
    private string _activeProfile = "—", _lastSend = "—", _diagnostics = "Diagnóstico HID só é consultado por ação explícita.";
    private string _lastHardwareSend = "Nenhum envio ao cooler nesta sessão";
    private DisplayProfile? _evaluatedProfile;
    private int _selectedTabIndex;
    private int _suggestedTemplateIndex;
    private DisplayProfile? _selectedProfile;
    private string _profileName = "", _duration = "5", _barMin = "0", _barMax = "100";
    private string? _barSensorId, _topSensorId, _bottomSensorId;
    private bool _favorite, _enabled = true;
    private TemperatureUnit _unit;

    public ObservableCollection<DisplayProfile> Profiles { get; } = [];
    public ObservableCollection<SensorDescriptor> Catalog { get; } = [];
    public ObservableCollection<SensorRow> Sensors { get; } = [];
    public ObservableCollection<DeviceCard> DeviceCards { get; } = [];
    public MetricPicker BarPicker { get; } = new();
    public MetricPicker TopPicker { get; } = new();
    public MetricPicker BottomPicker { get; } = new();
    public TemperatureUnit[] Units { get; } = Enum.GetValues<TemperatureUnit>();
    public string Status { get => _status; private set => Set(ref _status, value); }
    public string LastError { get => _lastError; private set => Set(ref _lastError, value); }
    public string SensorStatus { get => _sensorStatus; private set => Set(ref _sensorStatus, value); }
    public string PreviewTop { get => _previewTop; private set => Set(ref _previewTop, value); }
    public string PreviewBottom { get => _previewBottom; private set => Set(ref _previewBottom, value); }
    public string PreviewUnit { get => _previewUnit; private set => Set(ref _previewUnit, value); }
    public string Bar { get => _bar; private set => Set(ref _bar, value); }
    public string Warning { get => _warning; private set => Set(ref _warning, value); }
    public string ActiveProfile { get => _activeProfile; private set => Set(ref _activeProfile, value); }
    public string LastSend { get => _lastSend; private set => Set(ref _lastSend, value); }
    public string Diagnostics { get => _diagnostics; private set => Set(ref _diagnostics, value); }
    public string Mode => HasHidFault ? "USB reconectando" : _queue.IsReal ? "USB conectado" : "USB indisponível";
    public bool IsHardwareAuthorized => _queue.IsReal && !HasHidFault;
    public bool HasHidFault => _queue.Faulted || _hardwareFault;
    public bool NeedsConnection => !_queue.IsReal || HasHidFault;
    public bool NeedsCpuAuthorization => _realSensors && _cpuHelper is null && _readings.Any(r => r.Sensor.Source == "LHM" && r.Sensor.Kind == MetricKind.Temperature && r.Value is null);
    public string SensorMode => _realSensors ? _offline ? "Cenário de teste" : "Sensores reais" : "Dados de exemplo";
    public int SelectedTabIndex { get => _selectedTabIndex; set => Set(ref _selectedTabIndex, value); }
    public string[] TemplateNames { get; } = ["Misto · CPU + duas GPUs", "CPU", "RTX 3070", "RTX 3060 Ti"];
    public int SuggestedTemplateIndex { get => _suggestedTemplateIndex; set => Set(ref _suggestedTemplateIndex, value); }
    public string LastHardwareSend { get => _lastHardwareSend; private set => Set(ref _lastHardwareSend, value); }
    public string PreviewActionText => _queue.IsReal ? "Retomar envio real" : "Retomar prévia";
    public string OffActionText => _queue.IsReal ? "Apagar visor real" : "Limpar prévia";
    private DisplayProfile? CurrentDefinition => _config.RotateProfiles ? _evaluatedProfile :
        _config.Profiles.FirstOrDefault(p => p.Enabled && p.Id == _config.ActiveProfileId) ?? _config.Profiles.FirstOrDefault(p => p.Enabled);
    public string HardwareReadiness
    {
        get
        {
            if (HasHidFault) return ConnectionRetryText;
            if (!_realSensors) return "Aguardando sensores.";
            var profile = CurrentDefinition;
            if (profile is null) return "Escolha e habilite um perfil.";
            var result = ProfileEvaluator.Evaluate(profile, _readings, DateTimeOffset.UtcNow);
            if (!result.Success) return result.Message;
            if (new[] { profile.Bar, profile.Top, profile.Bottom }.Any(b => b.SensorId.StartsWith("sim:", StringComparison.Ordinal)))
                return "O perfil ainda possui vínculos de exemplo. Configure os sensores reais e salve.";
            return _queue.IsReal ? "Perfil ativo no display." : "Aguardando conexão com o display.";
        }
    }
    private string ConnectionRetryText => _automaticConnection
        ? $"Reconexão automática em {Math.Max(0, (int)Math.Ceiling((_reconnect.NextAttempt - DateTimeOffset.UtcNow).TotalSeconds))} s. Você também pode tentar agora."
        : "Conexão interrompida. Use Recuperar conexão.";
    public string ConnectionTitle => HasHidFault ? "Reconectando ao display" : _queue.IsReal ? "Display conectado" : "Display indisponível";
    public bool CanUseHardware => !_offline && _realSensors && !_queue.Faulted && CurrentDefinition is { } profile &&
        !new[] { profile.Bar, profile.Top, profile.Bottom }.Any(b => b.SensorId.StartsWith("sim:", StringComparison.Ordinal)) &&
        ProfileEvaluator.Evaluate(profile, _readings, DateTimeOffset.UtcNow).Success;
    public string ProfileBindingSummary => CurrentDefinition is { } profile ? string.Join("\n", new[]
    {
        DescribeBinding("Barra", profile.Bar), DescribeBinding("Superior", profile.Top), DescribeBinding("Inferior", profile.Bottom)
    }) : "Nenhum perfil habilitado";
    private string DescribeBinding(string role, SensorBinding binding) => role + " · " +
        (Catalog.FirstOrDefault(s => s.Id == binding.SensorId)?.Label ?? (binding.SensorId.StartsWith("sim:", StringComparison.Ordinal) ? "vínculo de exemplo indisponível na fonte atual" : "sensor não vinculado à fonte atual"));
    public string DisplayState => _queue.Faulted ? "Aguardando reconexão" : _displayOff ?
        "Comando OFF concluído · atualizações pausadas" : _continuous ? "Atualizações habilitadas" : "Atualizações pausadas · último valor pode permanecer";
    public DisplayProfile? SelectedProfile
    {
        get => _selectedProfile;
        set
        {
            if (!Set(ref _selectedProfile, value) || value is null) return;
            ProfileName = value.Name; BarSensorId = value.Bar.SensorId; TopSensorId = value.Top.SensorId;
            BottomSensorId = value.Bottom.SensorId; Favorite = value.Favorite; ProfileEnabled = value.Enabled;
            BarPicker.SetBinding(value.Bar); TopPicker.SetBinding(value.Top); BottomPicker.SetBinding(value.Bottom);
            ProfileUnit = value.Unit; Duration = value.DurationSeconds.ToString(CultureInfo.InvariantCulture);
            BarMin = value.BarMin.ToString(CultureInfo.InvariantCulture); BarMax = value.BarMax.ToString(CultureInfo.InvariantCulture);
            SuggestedTemplateIndex = value.Name == "CPU" ? 1 : value.Name == "RTX 3070" ? 2 : value.Name == "RTX 3060 Ti" ? 3 : 0;
        }
    }
    public string ProfileName { get => _profileName; set => Set(ref _profileName, value); }
    public string? BarSensorId { get => _barSensorId; set { Set(ref _barSensorId, value); Changed(nameof(EditorPreview)); } }
    public string? TopSensorId { get => _topSensorId; set { Set(ref _topSensorId, value); Changed(nameof(EditorPreview)); } }
    public string? BottomSensorId { get => _bottomSensorId; set { Set(ref _bottomSensorId, value); Changed(nameof(EditorPreview)); } }
    public bool Favorite { get => _favorite; set => Set(ref _favorite, value); }
    public bool ProfileEnabled { get => _enabled; set => Set(ref _enabled, value); }
    public TemperatureUnit ProfileUnit { get => _unit; set { Set(ref _unit, value); Changed(nameof(EditorPreview)); } }
    public string Duration { get => _duration; set => Set(ref _duration, value); }
    public string BarMin { get => _barMin; set { Set(ref _barMin, value); Changed(nameof(EditorPreview)); } }
    public string BarMax { get => _barMax; set { Set(ref _barMax, value); Changed(nameof(EditorPreview)); } }
    public string EditorPreview
    {
        get
        {
            try
            {
                SensorBinding Binding(MetricPicker picker) => picker.Resolve() ?? throw new InvalidOperationException();
                var draft = new DisplayProfile { Bar = Binding(BarPicker), Top = Binding(TopPicker), Bottom = Binding(BottomPicker),
                    Unit = ProfileUnit, BarMin = double.Parse(BarMin, CultureInfo.InvariantCulture), BarMax = double.Parse(BarMax, CultureInfo.InvariantCulture) };
                var result = ProfileEvaluator.Evaluate(draft, _readings, DateTimeOffset.UtcNow);
                return result.Frame is { } f ? $"Prévia: {DisplayEncoder.Round(f.Top):D3} / {DisplayEncoder.Round(f.Bottom):D3} · barra {f.BarLevel:X}0 · {f.Unit}" : result.Message;
            }
            catch (Exception ex) when (ex is InvalidOperationException or FormatException or OverflowException) { return "Prévia da edição: selecione os três sensores e uma faixa válida."; }
        }
    }
    public string DashboardReadings => string.Join("\n", _readings.Where(r => r.Sensor.Kind == MetricKind.Temperature)
        .Select(r => new SensorRow(r)).Select(r => $"{r.Name}: {r.Value} · {r.Timestamp}"));
    public bool RotateProfiles { get => _config.RotateProfiles; set { _config = _config with { RotateProfiles = value }; Changed(); } }
    public bool StartMinimized { get => _config.StartMinimized; set { _config = _config with { StartMinimized = value }; Changed(); } }
    public bool MinimizeToTray { get => _config.MinimizeToTray; set { _config = _config with { MinimizeToTray = value }; Changed(); } }
    public bool CloseToTray { get => _config.CloseToTray; set { _config = _config with { CloseToTray = value }; Changed(); } }
    public bool ClearOnExit { get => _config.ClearOnExit; set { _config = _config with { ClearOnExit = value }; Changed(); } }
    public int IntervalSeconds { get => _config.IntervalSeconds; set { _config = _config with { IntervalSeconds = value }; Changed(); } }
    public bool StartWithWindows { get; set; }

    public ICommand SaveSettingsCommand { get; }
    public ICommand OpenProfilesCommand { get; }
    public ICommand SaveProfileCommand { get; }
    public ICommand SaveAndUseProfileCommand { get; }
    public ICommand AutoBindMixedCommand { get; }
    public ICommand NewProfileCommand { get; }
    public ICommand DeleteProfileCommand { get; }
    public ICommand UseProfileCommand { get; }
    public ICommand MoveUpCommand { get; }
    public ICommand MoveDownCommand { get; }
    public ICommand PresetsCommand { get; }
    public ICommand ImportCommand { get; }
    public ICommand ExportCommand { get; }
    public ICommand RealSensorsCommand { get; }
    public ICommand EnableCpuHelperCommand { get; }
    public ICommand SimulationCommand { get; }
    public ICommand HardwareCommand { get; }
    public ICommand SingleSendCommand { get; }
    public ICommand DiagnoseCommand { get; }
    public ICommand RecoverCommand { get; }
    public ICommand OnCommand { get; }
    public ICommand OffCommand { get; }
    public ICommand ApplyStartupCommand { get; }
    public ICommand ExportDiagnosticsCommand { get; }

    public MainViewModel(string? dataDirectory = null, bool offline = false, ISensorProvider? testProvider = null)
    {
        if (testProvider is not null && !offline) throw new ArgumentException("Injeção de cenários é exclusiva dos testes offline.");
        _offline = offline;
        foreach (var picker in new[] { BarPicker, TopPicker, BottomPicker }) picker.PropertyChanged += (_, _) => Changed(nameof(EditorPreview));
        if (testProvider is not null) { _provider.Dispose(); _provider = testProvider; _realSensors = true; }
        _store = new(dataDirectory ?? ConfigurationStore.DefaultDirectory);
        _faultFile = Path.Combine(dataDirectory ?? ConfigurationStore.DefaultDirectory, "hid-fault.lock");
        _log = new(Path.Combine(dataDirectory ?? ConfigurationStore.DefaultDirectory, "logs"));
        AsyncCommand Command(Func<Task> action) => new(async () => { LastError = ""; await action(); }, HandleError);
        SaveSettingsCommand = Command(SaveSettingsAsync);
        OpenProfilesCommand = Command(() => { SelectedTabIndex = 1; return Task.CompletedTask; });
        SaveProfileCommand = Command(SaveProfileAsync);
        SaveAndUseProfileCommand = Command(async () =>
        {
            await SaveProfileAsync();
            _config = _config with { ActiveProfileId = SelectedProfile?.Id, RotateProfiles = false };
            Changed(nameof(RotateProfiles)); await PersistProfilesAsync(); RefreshConnection();
            Status = "Perfil salvo e selecionado.";
        });
        AutoBindMixedCommand = Command(() =>
        {
            var mixed = Presets.Create(Catalog.ToArray())[Math.Clamp(SuggestedTemplateIndex, 0, 3)];
            ProfileName = mixed.Name; BarSensorId = mixed.Bar.SensorId; TopSensorId = mixed.Top.SensorId; BottomSensorId = mixed.Bottom.SensorId;
            BarPicker.SetBinding(mixed.Bar); TopPicker.SetBinding(mixed.Top); BottomPicker.SetBinding(mixed.Bottom);
            Status = "Vínculos sugeridos no editor. Revise as três seleções e pressione Salvar e usar. Nenhum envio realizado.";
            return Task.CompletedTask;
        });
        NewProfileCommand = Command(async () => { var p = new DisplayProfile(); Profiles.Add(p); SelectedProfile = p; await PersistProfilesAsync(); });
        DeleteProfileCommand = Command(async () =>
        {
            if (SelectedProfile is null || Profiles.Count == 1) throw new InvalidOperationException("Mantenha pelo menos um perfil.");
            if (!Confirm("Excluir o perfil selecionado?")) return;
            Profiles.Remove(SelectedProfile); SelectedProfile = Profiles[0];
            _config = _config with { ActiveProfileId = SelectedProfile.Id }; await PersistProfilesAsync();
        });
        UseProfileCommand = Command(async () =>
        {
            if (SelectedProfile is null) return;
            _config = _config with { ActiveProfileId = SelectedProfile.Id, RotateProfiles = false }; Changed(nameof(RotateProfiles));
            await PersistProfilesAsync();
        });
        MoveUpCommand = Command(() => MoveProfileAsync(-1));
        MoveDownCommand = Command(() => MoveProfileAsync(1));
        PresetsCommand = Command(async () =>
        {
            if (!Confirm("Substituir todos os perfis pelos presets vinculados aos sensores atuais? Seleção ambígua permanecerá sem vínculo.")) return;
            Profiles.Clear(); foreach (var profile in Presets.Create(Catalog.ToArray())) Profiles.Add(profile);
            SelectedProfile = Profiles[0]; _config = _config with { ActiveProfileId = SelectedProfile.Id }; await PersistProfilesAsync();
        });
        ImportCommand = Command(ImportAsync); ExportCommand = Command(ExportAsync);
        RealSensorsCommand = Command(EnableRealSensorsAsync);
        EnableCpuHelperCommand = Command(EnableCpuHelperAsync);
        SimulationCommand = Command(SimulationAsync);
        HardwareCommand = Command(EnableHardwareAsync);
        SingleSendCommand = Command(SingleSendAsync);
        DiagnoseCommand = Command(DiagnoseAsync);
        RecoverCommand = Command(RecoverAsync);
        OnCommand = Command(async () =>
        {
            await _control.WaitAsync();
            try
            {
                if (_automaticConnection) _reconnect.Reset();
                _displayOff = false; _continuous = true; Status = _queue.IsReal ? "Envio real retomado" : "Prévia local retomada; USB continua desativado"; RefreshConnection();
            }
            finally { _control.Release(); }
        });
        OffCommand = Command(OffAsync);
        ApplyStartupCommand = Command(async () =>
        {
            if (_offline) throw new InvalidOperationException("Smoke test não altera início com Windows.");
            if (!Confirm(StartWithWindows ? "Registrar início pós-login no HKCU do Windows? Não será criada tarefa elevada." : "Remover o início pós-login do MACH1 Display Controller?")) return;
            WindowsIntegration.SetStartWithWindows(StartWithWindows);
            _config = _config with { StartWithWindows = StartWithWindows }; await SaveSettingsAsync();
        });
        ExportDiagnosticsCommand = Command(ExportDiagnosticsAsync);
    }

    public async Task LoadPreferencesAsync()
    {
        if (_preferencesLoaded) return;
        _config = await _store.LoadAsync();
        _preferencesLoaded = true;
        LoadConfigurationIntoView();
        Status = "Iniciando sensores e preparando conexão com o display…";
    }

    public async Task InitializeAsync()
    {
        await LoadPreferencesAsync();
        if (!_offline)
        {
            await Task.Run(() => { _provider.Dispose(); _provider = new RealSensors(); });
            _realSensors = true;
        }
        _readings = await Task.Run(() => _provider.ReadAsync(_stop.Token), _stop.Token);
        UpdateCatalog();
        if (!File.Exists(_store.FilePath)) _config = _config with { Profiles = Presets.Create(Catalog.ToArray()) };
        LoadConfigurationIntoView();
        if (!_offline && _store.LastWarning is null) await BindLegacyProfilesAsync();
        if (_store.LastWarning is { } warning) Status = warning;
        _automaticConnection = StartupPolicy.MayOpenDisplay(_offline, _store.LastWarning is not null);
        if (File.Exists(_faultFile)) _log.Write("hardware.legacy_fault_detected");
        if (!_offline && _realSensors && CurrentDefinition is { } startupProfile &&
            new[] { startupProfile.Bar, startupProfile.Top, startupProfile.Bottom }.Any(b =>
                (b.Kind is MetricKind.Temperature or MetricKind.Power) && b.SensorId.StartsWith("lhm:", StringComparison.Ordinal) &&
                !_readings.Any(r => r.Sensor.Id == b.SensorId && r.Sensor.Kind == b.Kind && r.IsValid(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(5)))))
        {
            try
            {
                try { _cpuHelper = await TaskCpuSensorReader.StartAsync(_stop.Token); }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _log.Write("cpu.task_unavailable", ex);
                    _cpuHelper = await CpuSensorHelper.StartAsync(_stop.Token);
                }
            }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { Status = "Leitura da CPU não autorizada pelo Windows."; }
            catch (Exception ex) when (ex is not OperationCanceledException) { _log.Write("cpu.start_failed", ex); Status = "Não foi possível iniciar o leitor de CPU."; }
        }
        _log.Write(_offline ? "session.simulation_started" : "session.started");
        // UI synchronization context resumes after every await; sensor and HID work run off-thread.
        _loop = LoopAsync();
    }

    private void LoadConfigurationIntoView()
    {
        Profiles.Clear(); foreach (var p in _config.Profiles) Profiles.Add(p);
        SelectedProfile = Profiles.FirstOrDefault(p => p.Id == _config.ActiveProfileId) ?? Profiles[0];
        StartWithWindows = !_offline && WindowsIntegration.HasStartWithWindows();
        foreach (var name in new[] { nameof(RotateProfiles), nameof(StartMinimized), nameof(MinimizeToTray), nameof(CloseToTray), nameof(ClearOnExit), nameof(IntervalSeconds), nameof(StartWithWindows) }) Changed(name);
    }

    private async Task BindLegacyProfilesAsync()
    {
        var replacement = _config.Profiles.Select(p => LegacySensorBindings.BindAvailable(p, Catalog.ToArray())).ToList();
        if (replacement.SequenceEqual(_config.Profiles)) return;
        var selectedId = SelectedProfile?.Id;
        _config = _config with { Profiles = replacement };
        Profiles.Clear(); foreach (var profile in replacement) Profiles.Add(profile);
        SelectedProfile = Profiles.FirstOrDefault(p => p.Id == selectedId) ?? Profiles[0];
        await _store.SaveAsync(_config);
    }

    private async Task LoopAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await _sensorGate.WaitAsync(_stop.Token);
                try
                {
                    _readings = await Task.Run(() => _provider.ReadAsync(_stop.Token), _stop.Token);
                    var privilegedCpu = _realSensors ? _cpuHelper?.Current : null;
                    if (privilegedCpu is { Count: > 0 } && CpuTelemetry.Valid(privilegedCpu, DateTimeOffset.UtcNow))
                    {
                        _readings = CpuTelemetry.Merge(_readings, privilegedCpu, DateTimeOffset.UtcNow);
                        SensorStatus = "CPU · leitura protegida ativa · GPUs via NVML";
                    }
                    else SensorStatus = _cpuHelper is null ? _provider.Status : "Aguardando temperatura da CPU autorizada; sem leitura antiga ou substituição por zero.";
                }
                finally { _sensorGate.Release(); }
                UpdateCatalog();
                await _control.WaitAsync(_stop.Token);
                try
                {
                    if (_automaticConnection && !_suspended && _continuous && !_displayOff &&
                        (!_queue.IsReal || HasHidFault) && _reconnect.IsDue(DateTimeOffset.UtcNow))
                        await TryReconnectAsync();
                    var profile = _rotation.Select(_config);
                    _evaluatedProfile = profile;
                    ActiveProfile = profile?.Name ?? "Nenhum perfil habilitado";
                    var result = profile is null ? new FrameResult(null, "Nenhum perfil habilitado", false, false) :
                        ProfileEvaluator.Evaluate(profile, _readings, DateTimeOffset.UtcNow);
                    UpdatePreview(result);
                    if (_displayOff) { PreviewTop = PreviewBottom = "Apagado"; Bar = "—"; }
                    if (_continuous && !_suspended && result.Frame is { } frame && !_queue.Faulted && !_hardwareFault)
                    {
                        if (_queue.IsReal && !_realSensors) throw new InvalidOperationException("Hardware exige sensores reais; simulação bloqueada.");
                        var bindings = new[] { profile!.Bar, profile.Top, profile.Bottom };
                        if (_queue.IsReal && bindings.Any(b => b.SensorId.StartsWith("sim:", StringComparison.Ordinal)))
                            throw new InvalidOperationException("Vínculo simulado bloqueado para hardware.");
                        var captured = _readings;
                        await _queue.SendAsync(new DisplayCommand.Update(frame), _stop.Token,
                            () => ProfileEvaluator.Evaluate(profile, captured, DateTimeOffset.UtcNow).Success);
                        LastSend = (_queue.IsReal ? "Real: " : "Simulado: ") + _queue.LastSuccess?.ToLocalTime().ToString("HH:mm:ss");
                        if (_queue.IsReal)
                        {
                            LastHardwareSend = "Último envio real · " + _queue.LastSuccess?.ToLocalTime().ToString("HH:mm:ss");
                            _reconnect.Reset(); _connectionFailureNotified = false; LastError = "";
                        }
                    }
                    Status = HasHidFault ? ConnectionRetryText : !_continuous ? "Atualizações pausadas" : !result.Success ? result.Message :
                        _queue.IsReal ? "Atualização enviada ao cooler" : _realSensors ? "Prévia com leituras reais · nenhum envio USB" : "Prévia demonstrativa · nenhum envio USB";
                    RefreshConnection();
                }
                finally { _control.Release(); }
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested)
            {
                // Shutdown cancellation must not create a fault marker for the next login.
                break;
            }
            catch (Exception ex)
            {
                if (_queue.Faulted && !_hardwareFault) ScheduleReconnect(ex);
                HandleError(ex);
            }
            try { await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(_config.IntervalSeconds, 1, 60)), _stop.Token); }
            catch (OperationCanceledException) { break; }
        }
    }

    private void ScheduleReconnect(Exception error)
    {
        _hardwareFault = true;
        var delay = _reconnect.Failed(DateTimeOffset.UtcNow);
        _log.Write("hardware.reconnect_scheduled", error);
        LastError = $"{error.Message} Nova tentativa em {(int)delay.TotalSeconds} s.";
        if (!_connectionFailureNotified)
        {
            _connectionFailureNotified = true;
            ConnectionProblem?.Invoke("Não foi possível conectar ao display. O MACH1 tentará novamente automaticamente. Abra o app para ver os detalhes.");
        }
        RefreshConnection();
    }

    // Called under _control, so a manual action and the loop cannot open competing transports.
    private async Task TryReconnectAsync()
    {
        if (_offline || !_realSensors || _suspended || _queue.IsBusy) return;
        try
        {
            await Task.Run(() => { Mach1ConflictDetector.ThrowIfConflict(); HidTargetPolicy.Select(WindowsHidDiscovery.Discover()); }, _stop.Token);
            await _queue.ChangeTransportAsync(new WindowsHidTransport(), _stop.Token);
            await _queue.RecoverAsync(_stop.Token);
            if (File.Exists(_faultFile)) File.Delete(_faultFile);
            _hardwareFault = false;
            // Reset backoff only after an actual successful write, not merely discovery.
            Status = "Dispositivo localizado. Aguardando leituras válidas para atualizar o display.";
            _log.Write("hardware.connection_validated");
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { throw; }
        catch (Exception ex) { ScheduleReconnect(ex); }
    }

    private void UpdateCatalog()
    {
        var catalog = _readings.Select(r => r.Sensor).DistinctBy(s => s.Id).OrderBy(s => s.Kind)
            .ThenBy(s => s.DeviceName, StringComparer.OrdinalIgnoreCase).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        if (!Catalog.Select(s => s.Id).SequenceEqual(catalog.Select(s => s.Id)))
        {
            var draftBar = BarSensorId; var draftTop = TopSensorId; var draftBottom = BottomSensorId;
            Catalog.Clear(); foreach (var item in catalog) Catalog.Add(item);
            // Preserve unsaved edits even when providers reorder devices or the source changes.
            BarSensorId = draftBar; TopSensorId = draftTop; BottomSensorId = draftBottom;
            BarPicker.UpdateCatalog(catalog); TopPicker.UpdateCatalog(catalog); BottomPicker.UpdateCatalog(catalog);
        }
        var remaining = _readings.Select(r => r.Sensor.Id).ToHashSet();
        for (var i = Sensors.Count - 1; i >= 0; i--) if (!remaining.Contains(Sensors[i].Id)) Sensors.RemoveAt(i);
        foreach (var reading in _readings)
        {
            var row = Sensors.FirstOrDefault(s => s.Id == reading.Sensor.Id);
            if (row is null) Sensors.Add(new(reading)); else row.Update(reading);
        }
        var presets = Presets.Create(catalog);
        DeviceCards.Clear();
        foreach (var (name, index) in new[] { ("CPU", 1), ("RTX 3070", 2), ("RTX 3060 Ti", 3) })
        {
            var candidates = _readings.Where(r => r.Sensor.Id == presets[index].Top.SensorId).ToArray();
            var reading = candidates.Length == 1 ? candidates[0] : null;
            DeviceCards.Add(new(name, reading is null ? "—" : new SensorRow(reading).Value,
                reading is null ? "Sensor não identificado de forma única" : reading.Value is null ? "Sem temperatura nesta sessão" : $"{reading.Sensor.Source} · {reading.Sensor.Name}"));
        }
        Changed(nameof(EditorPreview)); Changed(nameof(DashboardReadings));
        RefreshConnection();
    }

    private void RefreshConnection()
    {
        foreach (var name in new[] { nameof(Mode), nameof(IsHardwareAuthorized), nameof(HasHidFault), nameof(NeedsConnection), nameof(NeedsCpuAuthorization), nameof(SensorMode), nameof(DisplayState), nameof(PreviewActionText), nameof(OffActionText),
            nameof(HardwareReadiness), nameof(ConnectionTitle), nameof(CanUseHardware), nameof(ProfileBindingSummary) }) Changed(name);
    }

    private void UpdatePreview(FrameResult result)
    {
        if (result.Frame is { } frame)
        {
            PreviewTop = DisplayEncoder.Round(frame.Top).ToString("D3");
            PreviewBottom = DisplayEncoder.Round(frame.Bottom).ToString("D3");
            PreviewUnit = frame.Unit == TemperatureUnit.Celsius ? "°C" : "°F";
            Bar = new string('▰', frame.BarLevel + 1) + new string('▱', 6 - frame.BarLevel);
        }
        else { PreviewTop = PreviewBottom = "—"; Bar = "Indisponível"; }
        Warning = (result.Success ? "" : result.Message + " ") +
            "Ícones físicos fixos: superior °C/°F, inferior W. " +
            (result.UnitMismatch ? "A unidade física não corresponde a uma das métricas. " : "") +
            (result.BarSaturated ? "Barra saturada na faixa segura 0x30–0x50." : "Barra limitada aos três níveis seguros.");
    }

    private async Task PersistProfilesAsync()
    {
        _config = _config with { Profiles = Profiles.ToList() };
        await _store.SaveAsync(_config); Status = "Perfis salvos";
    }
    private async Task SaveSettingsAsync()
    {
        await _store.SaveAsync(_config with { Profiles = Profiles.ToList() }); Status = "Preferências salvas";
    }
    private async Task SaveProfileAsync()
    {
        if (SelectedProfile is null) return;
        SensorBinding Binding(MetricPicker picker) => picker.Resolve() ?? throw new InvalidOperationException("Escolha uma métrica e um dispositivo disponíveis em cada campo.");
        var profile = SelectedProfile with { Name = ProfileName.Trim(), Bar = Binding(BarPicker), Top = Binding(TopPicker),
            Bottom = Binding(BottomPicker), Favorite = Favorite, Enabled = ProfileEnabled, Unit = ProfileUnit,
            DurationSeconds = int.Parse(Duration, CultureInfo.InvariantCulture),
            BarMin = double.Parse(BarMin, CultureInfo.InvariantCulture), BarMax = double.Parse(BarMax, CultureInfo.InvariantCulture) };
        var list = Profiles.ToList(); var index = list.FindIndex(p => p.Id == profile.Id); list[index] = profile;
        ConfigurationValidator.Validate(_config with { Profiles = list });
        Profiles[index] = profile; SelectedProfile = profile; await PersistProfilesAsync();
    }
    private async Task MoveProfileAsync(int delta)
    {
        if (SelectedProfile is null) return;
        var index = Profiles.IndexOf(SelectedProfile); var next = index + delta;
        if (next >= 0 && next < Profiles.Count) Profiles.Move(index, next);
        await PersistProfilesAsync();
    }

    private async Task ImportAsync()
    {
        var dialog = new OpenFileDialog { Filter = "Configuração JSON|*.json" };
        if (dialog.ShowDialog() != true) return;
        var imported = ConfigurationStore.Parse(await File.ReadAllTextAsync(dialog.FileName));
        if (!Confirm("Importar perfis e preferências? Isso retorna à simulação e não altera o início com Windows.")) return;
        await SimulationAsync();
        _config = imported with { StartWithWindows = WindowsIntegration.HasStartWithWindows() };
        LoadConfigurationIntoView(); await SaveSettingsAsync();
    }
    private async Task ExportAsync()
    {
        var dialog = new SaveFileDialog { Filter = "Configuração JSON|*.json", FileName = "mach1-settings.json" };
        if (dialog.ShowDialog() != true) return;
        ConfigurationValidator.Validate(_config);
        await File.WriteAllTextAsync(dialog.FileName, JsonSerializer.Serialize(_config, ConfigurationStore.JsonOptions));
        Status = "Configuração exportada; IDs de hardware fazem parte dos vínculos.";
    }

    private async Task EnableRealSensorsAsync()
    {
        if (_offline) throw new InvalidOperationException("Smoke test permite somente sensores simulados.");
        if (!Confirm("Ler CPU e GPUs reais com LHM/NVML? O acesso da CPU usa o driver PawnIO existente quando disponível. Nenhum driver será instalado, nenhum privilégio será alterado e o USB continuará desativado. Revise os vínculos do perfil após a leitura.")) return;
        await _control.WaitAsync();
        try { _continuous = false; await _queue.ChangeTransportAsync(new FakeHidTransport(), _stop.Token); }
        finally { _control.Release(); }
        await _sensorGate.WaitAsync();
        try
        {
            await Task.Run(() => { _provider.Dispose(); _provider = new RealSensors(); });
            _readings = await Task.Run(() => _provider.ReadAsync(_stop.Token), _stop.Token);
            _realSensors = true; SensorStatus = _provider.Status; UpdateCatalog();
            _continuous = true; RefreshConnection(); Status = "Sensores reais lidos. Configure um perfil e confirme o envio ao cooler separadamente.";
        }
        finally { _sensorGate.Release(); }
        _log.Write("sensors.real_enabled");
    }

    private async Task EnableCpuHelperAsync()
    {
        if (_offline) throw new InvalidOperationException("Smoke test não eleva sensores.");
        if (!_realSensors) throw new InvalidOperationException("Primeiro clique em Ler sensores reais.");
        if (_cpuHelper is not null) { Status = "Leitor de CPU já autorizado nesta sessão."; return; }
        if (!Confirm("Autorizar leitura da temperatura geral da CPU com um processo auxiliar elevado? O Windows exibirá o UAC. A janela principal continuará sem elevação. O auxiliar acessa somente sensores da CPU, não aceita comandos HID e será encerrado ao sair. Nenhum driver ou tarefa será instalado.")) return;
        _cpuHelper = await CpuSensorHelper.StartAsync(_stop.Token);
        Status = "Leitor de CPU autorizado; aguardando a primeira temperatura.";
        _log.Write("cpu.helper_authorized");
    }

    public async Task SimulationAsync()
    {
        await _control.WaitAsync();
        try { _automaticConnection = false; _continuous = false; _displayOff = false; await _queue.ChangeTransportAsync(new FakeHidTransport(), _stop.Token); Changed(nameof(Mode)); Changed(nameof(DisplayState)); }
        finally { _control.Release(); }
        if (_cpuHelper is not null) { await _cpuHelper.DisposeAsync(); _cpuHelper = null; }
        await _sensorGate.WaitAsync();
        try
        {
            await Task.Run(() => { _provider.Dispose(); _provider = new SimulatedSensors(); }); _realSensors = false;
            _readings = await _provider.ReadAsync(_stop.Token); SensorStatus = _provider.Status; UpdateCatalog(); RefreshConnection();
        }
        finally { _sensorGate.Release(); }
        Status = "Simulação selecionada; clique Ligar para iniciar o fake. Vínculos reais foram preservados.";
        _log.Write("hardware.consent_revoked");
    }

    private void RequireRealReadings()
    {
        if (_offline) throw new InvalidOperationException("Smoke test não permite hardware.");
        if (!_realSensors) throw new InvalidOperationException("Ative sensores reais e revincule o perfil antes de habilitar USB.");
        var profile = _rotation.Select(_config) ?? throw new InvalidOperationException("Nenhum perfil habilitado.");
        if (new[] { profile.Bar, profile.Top, profile.Bottom }.Any(b => b.SensorId.StartsWith("sim:", StringComparison.Ordinal)))
            throw new InvalidOperationException("Vínculo simulado proibido no cooler real.");
        var result = ProfileEvaluator.Evaluate(profile, _readings, DateTimeOffset.UtcNow);
        if (!result.Success) throw new InvalidOperationException(result.Message);
    }

    private async Task EnableHardwareAsync()
    {
        await _control.WaitAsync();
        try
        {
            RequireRealReadings();
            if (_queue.Faulted) throw new InvalidOperationException("Recuperação manual necessária antes de habilitar.");
            if (!Confirm("Habilitar envio contínuo REAL ao cooler? Feche MACH1 DIG e confirme que aceita o teste físico. Intervalo mínimo 1 s; falhas terão reconexão com espera progressiva. Não haverá elevação automática.")) return;
            await Task.Run(() => { Mach1ConflictDetector.ThrowIfConflict(); HidTargetPolicy.Select(WindowsHidDiscovery.Discover()); });
            await _queue.ChangeTransportAsync(new WindowsHidTransport(), _stop.Token);
            _automaticConnection = true; _reconnect.Reset();
            _displayOff = false; _continuous = true; Changed(nameof(Mode)); Changed(nameof(DisplayState)); _log.Write("hardware.continuous_confirmed");
        }
        finally { _control.Release(); }
    }

    private async Task SingleSendAsync()
    {
        await _control.WaitAsync();
        try
        {
            RequireRealReadings();
            if (_queue.Faulted) throw new InvalidOperationException("Recuperação manual necessária.");
            if (!Confirm("Enviar UMA atualização REAL com as leituras atuais? Feche MACH1 DIG. A rotina contínua ficará pausada após este envio. Nenhum byte experimental será usado.")) return;
            _automaticConnection = false;
            _continuous = false;
            _displayOff = false;
            await _queue.ChangeTransportAsync(new WindowsHidTransport(), _stop.Token); Changed(nameof(Mode));
            var profile = _rotation.Select(_config)!;
            var result = ProfileEvaluator.Evaluate(profile, _readings, DateTimeOffset.UtcNow);
            if (result.Frame is not { } frame) throw new InvalidOperationException(result.Message);
            var captured = _readings;
            try { await _queue.SendAsync(new DisplayCommand.Update(frame), _stop.Token,
                () => ProfileEvaluator.Evaluate(profile, captured, DateTimeOffset.UtcNow).Success); }
            finally { if (!_queue.Faulted) await _queue.ChangeTransportAsync(new FakeHidTransport(), _stop.Token); Changed(nameof(Mode)); }
            LastSend = "Único real: " + _queue.LastSuccess?.ToLocalTime().ToString("HH:mm:ss");
            LastHardwareSend = LastSend;
            Status = "Envio único concluído; operação pausada"; _log.Write("hardware.single_sent");
        }
        finally { _control.Release(); }
    }

    private async Task OffAsync()
    {
        await _control.WaitAsync();
        try
        {
            if (_queue.IsReal && !Confirm("Apagar o painel real com o comando OFF conhecido? Esta ação envia um único relatório e pausa as atualizações.")) return;
            _continuous = false;
            await _queue.SendAsync(new DisplayCommand.Off(), _stop.Token);
            _displayOff = true; Changed(nameof(DisplayState));
            PreviewTop = PreviewBottom = "Apagado"; Bar = "—";
            Status = _queue.IsReal ? "Comando OFF enviado ao cooler; atualizações pausadas" : "Prévia limpa; nenhum comando USB foi enviado";
            if (_queue.IsReal) LastHardwareSend = "OFF real · " + _queue.LastSuccess?.ToLocalTime().ToString("HH:mm:ss");
        }
        finally { _control.Release(); }
    }

    private async Task DiagnoseAsync()
    {
        if (_offline) throw new InvalidOperationException("Smoke test não descobre HID.");
        Diagnostics = await Task.Run(() =>
        {
            var candidates = WindowsHidDiscovery.Discover();
            string selection;
            try { HidTargetPolicy.Select(candidates); selection = "Coleção única compatível (nenhum envio realizado)."; }
            catch (Exception ex) { selection = ex.Message; }
            return $"Processo elevado: {WindowsIntegration.IsAdministrator()}\nConflitos conhecidos: {Mach1ConflictDetector.Find().Count}\n" +
                string.Join("\n", candidates.Select(c => $"VID {c.VendorId:X4} PID {c.ProductId:X4} · FF01/0001 · MI_01/Col07 · Feature {c.FeatureLength} · ID07 {c.HasReportId7}")) +
                "\n" + selection + "\nErro 0x1F exige interrupção; não prova isoladamente necessidade de admin.";
        });
    }

    private async Task RecoverAsync()
    {
        if (_offline) throw new InvalidOperationException("Smoke test não acessa HID.");
        if (_store.LastWarning is not null) throw new InvalidOperationException("Corrija as configurações antes de conectar o display.");
        await _control.WaitAsync();
        try
        {
            _automaticConnection = true; _continuous = true; _displayOff = false;
            _reconnect.Reset();
            await TryReconnectAsync();
            RefreshConnection();
        }
        finally { _control.Release(); }
    }

    private async Task ExportDiagnosticsAsync()
    {
        var dialog = new SaveFileDialog { Filter = "Relatório de texto|*.txt", FileName = "mach1-diagnostic.txt" };
        if (dialog.ShowDialog() != true) return;
        // No raw paths, UUID, PCI identifiers, process names or exception messages.
        await File.WriteAllTextAsync(dialog.FileName, $"MACH1 Display Controller 1.1.3\n{DateTimeOffset.UtcNow:O}\n" +
            $"Modo: {Mode}\nBloqueado: {_queue.Faulted}\nSensores: {_readings.Count}\nFonte real: {_realSensors}\n" +
            $"Leituras válidas: {_readings.Count(r => r.IsValid(DateTimeOffset.UtcNow, TimeSpan.FromSeconds(5)))}\n" +
            "Relatório sem identificadores de hardware, caminhos locais ou capturas USB.\n");
        Status = "Relatório sem identidade exportado";
    }

    public async Task SuspendAsync(bool resume = false)
    {
        await _control.WaitAsync();
        try
        {
            _suspended = !resume;
            await _queue.ChangeTransportAsync(new FakeHidTransport(), CancellationToken.None);
            _reconnect.Reset();
            RefreshConnection();
            Status = resume ? "Retomando: aguardando o dispositivo USB." : "Computador suspenso: envios pausados.";
        }
        finally { _control.Release(); }
    }

    private static bool Confirm(string message) => MessageBox.Show(message, "MACH1 · confirmação explícita", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
    private void HandleError(Exception error)
    {
        Status = _queue.Faulted ? _queue.Status : error is InvalidOperationException or InvalidDataException ? error.Message :
            $"Operação falhou ({error.GetType().Name}). Verifique entradas, acesso e logs locais.";
        _log.Write("operation.failed", error);
        LastError = Status;
        RefreshConnection();
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposing) return; _disposing = true;
        _stop.Cancel();
        if (_loop is not null) { try { await _loop; } catch (OperationCanceledException) { } }
        // ClearOnExit is an explicit preference, plus a confirmation when it targets hardware.
        if (ClearOnExit && !_queue.Faulted && (!_queue.IsReal || Confirm("Enviar OFF ao cooler real antes de sair?")))
        {
            try { await _queue.SendAsync(new DisplayCommand.Off(), CancellationToken.None); }
            catch (Exception ex) { _log.Write("shutdown.off_failed", ex); }
        }
        await _queue.DisposeAsync();
        if (_cpuHelper is not null) { await _cpuHelper.DisposeAsync(); _cpuHelper = null; }
        await Task.Run(() => _provider.Dispose());
        _stop.Dispose(); _log.Write("session.closed");
    }
}
