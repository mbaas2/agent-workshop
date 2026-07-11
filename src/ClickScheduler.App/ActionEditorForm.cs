using System.Windows.Forms;
using ClickScheduler.Core;

namespace ClickScheduler.App;

// Trigger-type-specific inputs live in three panels, shown/hidden by the
// Einmalig/Täglich/Intervall radio group; only one is ever visible. Daily
// has its own nested radio pair (täglich vs. selected weekdays) so that
// unchecking every individual weekday cannot be silently saved as "every
// day" - that is only what "täglich" means.
public sealed class ActionEditorForm : Form
{
    private static readonly (DayOfWeek Day, string Label)[] Weekdays =
    {
        (DayOfWeek.Monday, "Mo"), (DayOfWeek.Tuesday, "Di"), (DayOfWeek.Wednesday, "Mi"),
        (DayOfWeek.Thursday, "Do"), (DayOfWeek.Friday, "Fr"), (DayOfWeek.Saturday, "Sa"),
        (DayOfWeek.Sunday, "So"),
    };

    private readonly ScheduledAction? _existing;
    private readonly SerialWorker<RuntimeAutomationService> _automation;

    private readonly TextBox _nameBox = new();

    private readonly RadioButton _onceRadio = new() { Text = "Einmalig", Checked = true };
    private readonly RadioButton _dailyRadio = new() { Text = "Täglich" };
    private readonly RadioButton _intervalRadio = new() { Text = "Intervall" };

    private readonly Panel _oncePanel = new();
    private readonly Panel _dailyPanel = new();
    private readonly Panel _intervalPanel = new();

    private readonly DateTimePicker _onceDateTime = new() { Format = DateTimePickerFormat.Custom, CustomFormat = "dd.MM.yyyy HH:mm" };

    private readonly DateTimePicker _dailyTime = new() { Format = DateTimePickerFormat.Time, ShowUpDown = true };
    private readonly RadioButton _everyDayRadio = new() { Text = "Täglich (jeden Tag)", Checked = true };
    private readonly RadioButton _selectedDaysRadio = new() { Text = "Ausgewählte Wochentage" };
    private readonly CheckBox[] _weekdayChecks = Weekdays.Select(w => new CheckBox { Text = w.Label, Tag = w.Day }).ToArray();

    private readonly NumericUpDown _intervalMinutes = new() { Minimum = 1, Maximum = 10_000, Value = 15 };
    private readonly CheckBox _activeWindowCheck = new() { Text = "Aktives Zeitfenster" };
    private readonly DateTimePicker _windowFrom = new() { Format = DateTimePickerFormat.Time, ShowUpDown = true, Enabled = false };
    private readonly DateTimePicker _windowTo = new() { Format = DateTimePickerFormat.Time, ShowUpDown = true, Enabled = false };

    private readonly Label _targetSummaryLabel = new() { Text = "Kein Ziel gewählt", AutoSize = true };
    private readonly Label _resolvePreviewLabel = new() { Text = string.Empty, AutoSize = true };
    private readonly Button _chooseTargetButton = new() { Text = "Ziel wählen" };
    private readonly Button _testClickButton = new() { Text = "Test-Klick" };

    private readonly Button _saveButton = new() { Text = "Speichern", DialogResult = DialogResult.None };
    private readonly Button _cancelButton = new() { Text = "Abbrechen", DialogResult = DialogResult.Cancel };

    private TargetSelector? _capturedTarget;
    private int _previewRequest;

    public ScheduledAction? Result { get; private set; }

    internal ActionEditorForm(ScheduledAction? existing, SerialWorker<RuntimeAutomationService> automation)
    {
        _existing = existing;
        _automation = automation;

        Text = existing is null ? "Neue Aktion" : "Aktion bearbeiten";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ClientSize = new System.Drawing.Size(480, 520);

        BuildLayout();
        WireEvents();
        LoadFrom(existing);
        UpdatePanelVisibility();
        UpdateTargetSummary();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _ = UpdateResolvePreviewAsync();
    }

    private void BuildLayout()
    {
        var nameLabel = new Label { Text = "Name", AutoSize = true, Top = 12, Left = 12 };
        _nameBox.SetBounds(90, 10, 360, 23);

        var triggerTypeGroup = new GroupBox { Text = "Trigger", Left = 12, Top = 44, Width = 440, Height = 260 };
        _onceRadio.SetBounds(12, 20, 100, 23);
        _dailyRadio.SetBounds(12, 46, 100, 23);
        _intervalRadio.SetBounds(12, 72, 100, 23);

        _oncePanel.SetBounds(12, 100, 416, 40);
        _oncePanel.Controls.Add(new Label { Text = "Zeitpunkt", AutoSize = true, Top = 4, Left = 0 });
        _onceDateTime.SetBounds(90, 0, 200, 23);
        _oncePanel.Controls.Add(_onceDateTime);

        _dailyPanel.SetBounds(12, 100, 416, 140);
        _dailyPanel.Controls.Add(new Label { Text = "Uhrzeit", AutoSize = true, Top = 4, Left = 0 });
        _dailyTime.SetBounds(90, 0, 100, 23);
        _dailyPanel.Controls.Add(_dailyTime);
        _everyDayRadio.SetBounds(0, 32, 200, 23);
        _dailyPanel.Controls.Add(_everyDayRadio);
        _selectedDaysRadio.SetBounds(0, 58, 200, 23);
        _dailyPanel.Controls.Add(_selectedDaysRadio);
        for (var i = 0; i < _weekdayChecks.Length; i++)
        {
            _weekdayChecks[i].SetBounds(i * 56, 86, 50, 23);
            _weekdayChecks[i].Enabled = false;
            _dailyPanel.Controls.Add(_weekdayChecks[i]);
        }

        _intervalPanel.SetBounds(12, 100, 416, 80);
        _intervalPanel.Controls.Add(new Label { Text = "Alle (Minuten)", AutoSize = true, Top = 4, Left = 0 });
        _intervalMinutes.SetBounds(110, 0, 80, 23);
        _intervalPanel.Controls.Add(_intervalMinutes);
        _activeWindowCheck.SetBounds(0, 32, 160, 23);
        _intervalPanel.Controls.Add(_activeWindowCheck);
        _windowFrom.SetBounds(160, 32, 90, 23);
        _intervalPanel.Controls.Add(_windowFrom);
        _intervalPanel.Controls.Add(new Label { Text = "bis", AutoSize = true, Top = 36, Left = 254 });
        _windowTo.SetBounds(280, 32, 90, 23);
        _intervalPanel.Controls.Add(_windowTo);

        triggerTypeGroup.Controls.Add(_onceRadio);
        triggerTypeGroup.Controls.Add(_dailyRadio);
        triggerTypeGroup.Controls.Add(_intervalRadio);
        triggerTypeGroup.Controls.Add(_oncePanel);
        triggerTypeGroup.Controls.Add(_dailyPanel);
        triggerTypeGroup.Controls.Add(_intervalPanel);

        var targetGroup = new GroupBox { Text = "Ziel", Left = 12, Top = 312, Width = 440, Height = 110 };
        _chooseTargetButton.SetBounds(12, 20, 110, 27);
        _targetSummaryLabel.SetBounds(132, 25, 290, 40);
        _testClickButton.SetBounds(12, 60, 110, 27);
        _resolvePreviewLabel.SetBounds(132, 65, 290, 40);
        targetGroup.Controls.Add(_chooseTargetButton);
        targetGroup.Controls.Add(_targetSummaryLabel);
        targetGroup.Controls.Add(_testClickButton);
        targetGroup.Controls.Add(_resolvePreviewLabel);

        _saveButton.SetBounds(272, 434, 90, 30);
        _cancelButton.SetBounds(370, 434, 90, 30);

        Controls.Add(nameLabel);
        Controls.Add(_nameBox);
        Controls.Add(triggerTypeGroup);
        Controls.Add(targetGroup);
        Controls.Add(_saveButton);
        Controls.Add(_cancelButton);

        CancelButton = _cancelButton;
    }

    private void WireEvents()
    {
        _onceRadio.CheckedChanged += (_, _) => UpdatePanelVisibility();
        _dailyRadio.CheckedChanged += (_, _) => UpdatePanelVisibility();
        _intervalRadio.CheckedChanged += (_, _) => UpdatePanelVisibility();

        _everyDayRadio.CheckedChanged += (_, _) => SetWeekdayChecksEnabled(_selectedDaysRadio.Checked);
        _selectedDaysRadio.CheckedChanged += (_, _) => SetWeekdayChecksEnabled(_selectedDaysRadio.Checked);
        _activeWindowCheck.CheckedChanged += (_, _) =>
        {
            _windowFrom.Enabled = _activeWindowCheck.Checked;
            _windowTo.Enabled = _activeWindowCheck.Checked;
        };

        _chooseTargetButton.Click += OnChooseTargetClick;
        _testClickButton.Click += OnTestClickClick;
        _saveButton.Click += OnSaveClick;
    }

    private void LoadFrom(ScheduledAction? existing)
    {
        if (existing is null)
        {
            _onceDateTime.Value = DateTime.Now.AddMinutes(1);
            return;
        }

        _nameBox.Text = existing.Name;
        _capturedTarget = existing.Target;

        switch (existing.Trigger)
        {
            case OnceTrigger once:
                _onceRadio.Checked = true;
                _onceDateTime.Value = once.Instant;
                break;
            case DailyTrigger daily:
                _dailyRadio.Checked = true;
                _dailyTime.Value = DateTime.Today + daily.Time.ToTimeSpan();
                if (daily.Weekdays.Count == 0)
                {
                    _everyDayRadio.Checked = true;
                }
                else
                {
                    _selectedDaysRadio.Checked = true;
                    foreach (var checkbox in _weekdayChecks)
                    {
                        checkbox.Checked = daily.Weekdays.Contains((DayOfWeek)checkbox.Tag!);
                    }
                }
                break;
            case IntervalTrigger interval:
                _intervalRadio.Checked = true;
                _intervalMinutes.Value = Math.Clamp(interval.IntervalMinutes, (int)_intervalMinutes.Minimum, (int)_intervalMinutes.Maximum);
                if (interval.Window is { } window)
                {
                    _activeWindowCheck.Checked = true;
                    _windowFrom.Value = DateTime.Today + window.From.ToTimeSpan();
                    _windowTo.Value = DateTime.Today + window.To.ToTimeSpan();
                }
                break;
        }
    }

    private void UpdatePanelVisibility()
    {
        _oncePanel.Visible = _onceRadio.Checked;
        _dailyPanel.Visible = _dailyRadio.Checked;
        _intervalPanel.Visible = _intervalRadio.Checked;
    }

    private void SetWeekdayChecksEnabled(bool enabled)
    {
        foreach (var checkbox in _weekdayChecks) checkbox.Enabled = enabled;
    }

    private async void OnChooseTargetClick(object? sender, EventArgs e)
    {
        var previousPreview = _resolvePreviewLabel.Text;
        _chooseTargetButton.Enabled = false;
        _saveButton.Enabled = false;
        _testClickButton.Enabled = false;
        _resolvePreviewLabel.Text = "Ziel wird analysiert...";

        CaptureBuildResult? result;
        try
        {
            result = await new CaptureSession().CaptureAsync(this);
        }
        finally
        {
            if (!IsDisposed)
            {
                _chooseTargetButton.Enabled = true;
                _saveButton.Enabled = true;
                _testClickButton.Enabled = true;
            }
        }

        if (IsDisposed) return;
        if (result is null)
        {
            _resolvePreviewLabel.Text = previousPreview;
            return;
        }

        if (result.Target is not { } captured)
        {
            _resolvePreviewLabel.Text = result.Error;
            return;
        }

        _capturedTarget = captured;
        UpdateTargetSummary();
        _resolvePreviewLabel.Text = "Ziel erfasst.";
    }

    private async void OnTestClickClick(object? sender, EventArgs e)
    {
        if (_capturedTarget is null)
        {
            MessageBox.Show(this, "Bitte zuerst ein Ziel wählen.", "Test-Klick");
            return;
        }

        var target = _capturedTarget;
        var request = ++_previewRequest;
        _testClickButton.Enabled = false;
        _resolvePreviewLabel.Text = "Ziel wird geprüft...";

        AutomationTestResult result;
        try
        {
            result = await _automation.Enqueue(service => service.TestClick(target));
        }
        catch (Exception ex)
        {
            result = new AutomationTestResult(false, false, ex.Message);
        }
        finally
        {
            if (!IsDisposed) _testClickButton.Enabled = true;
        }

        if (IsDisposed || request != _previewRequest) return;
        _resolvePreviewLabel.Text = result.TargetFound
            ? result.ClickSucceeded ? "Klick erfolgreich." : $"Klick fehlgeschlagen: {result.Reason}"
            : $"Nicht gefunden: {result.Reason}";
        MessageBox.Show(this, _resolvePreviewLabel.Text, "Test-Klick");
    }

    private void OnSaveClick(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_nameBox.Text))
        {
            MessageBox.Show(this, "Bitte einen Namen eingeben.", "Eingabe fehlt");
            return;
        }

        if (_dailyRadio.Checked && _selectedDaysRadio.Checked && !_weekdayChecks.Any(c => c.Checked))
        {
            MessageBox.Show(this, "Bitte mindestens einen Wochentag auswählen oder 'Täglich' wählen.", "Eingabe fehlt");
            return;
        }

        if (_capturedTarget is null)
        {
            MessageBox.Show(this, "Bitte zuerst ein Ziel wählen.", "Eingabe fehlt");
            return;
        }

        Result = new ScheduledAction(
            Id: _existing?.Id ?? Guid.NewGuid(),
            Name: _nameBox.Text.Trim(),
            Enabled: _existing?.Enabled ?? true,
            Trigger: BuildTrigger(),
            Target: _capturedTarget,
            LastFired: _existing?.LastFired,
            Fired: _existing?.Fired ?? false,
            LastResult: _existing?.LastResult);

        DialogResult = DialogResult.OK;
    }

    private Trigger BuildTrigger()
    {
        if (_onceRadio.Checked) return new OnceTrigger(_onceDateTime.Value);

        if (_dailyRadio.Checked)
        {
            var weekdays = _everyDayRadio.Checked
                ? new HashSet<DayOfWeek>()
                : new HashSet<DayOfWeek>(_weekdayChecks.Where(c => c.Checked).Select(c => (DayOfWeek)c.Tag!));
            return new DailyTrigger(TimeOnly.FromDateTime(_dailyTime.Value), weekdays);
        }

        var window = _activeWindowCheck.Checked
            ? new ActiveWindow(TimeOnly.FromDateTime(_windowFrom.Value), TimeOnly.FromDateTime(_windowTo.Value))
            : null;
        return new IntervalTrigger((int)_intervalMinutes.Value, window);
    }

    private void UpdateTargetSummary()
    {
        _targetSummaryLabel.Text = _capturedTarget is null
            ? "Kein Ziel gewählt"
            : $"{_capturedTarget.ProcessExecutableName} | {_capturedTarget.Window.Name}";
    }

    private async Task UpdateResolvePreviewAsync()
    {
        var target = _capturedTarget;
        var request = ++_previewRequest;
        if (target is null)
        {
            _resolvePreviewLabel.Text = string.Empty;
            return;
        }

        _resolvePreviewLabel.Text = "Ziel wird geprüft...";
        ResolveResult result;
        try
        {
            result = await _automation.Enqueue(service => service.Resolve(target));
        }
        catch (Exception ex)
        {
            result = ResolveResult.NotFound(ex.Message);
        }

        if (IsDisposed || request != _previewRequest) return;
        _resolvePreviewLabel.Text = result.Found
            ? $"Aufgelöst: ({result.Point.X}, {result.Point.Y})"
            : $"Nicht gefunden: {result.Reason}";
    }
}
