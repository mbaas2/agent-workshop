using System.Drawing;
using System.Windows.Forms;
using ClickScheduler.Core;

namespace ClickScheduler.App;

public sealed class MainForm : Form
{
    private readonly string _actionsPath;
    private readonly SerialWorker<RuntimeAutomationService> _automation;
    private readonly System.Windows.Forms.Timer _tickTimer;

    private readonly DataGridView _grid;
    private readonly ListBox _log;

    private IReadOnlyList<ScheduledAction> _actions;
    private bool _tickPending;
    private bool _automationDisposed;

    public MainForm()
    {
        _actionsPath = ResolveActionsPath();
        _automation = new SerialWorker<RuntimeAutomationService>(() => new RuntimeAutomationService());
        _actions = LoadActions();

        Text = "Klick-Zeitplaner";
        ClientSize = new Size(900, 560);

        (_grid, _log) = BuildLayout();
        RefreshGrid();

        _tickTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _tickTimer.Tick += OnTick;
        _tickTimer.Start();
    }

    private static string ResolveActionsPath()
    {
        var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ClickScheduler");
        Directory.CreateDirectory(directory);
        return Path.Combine(directory, "actions.json");
    }

    private IReadOnlyList<ScheduledAction> LoadActions()
    {
        var loaded = File.Exists(_actionsPath) ? ActionStore.Load(_actionsPath) : Array.Empty<ScheduledAction>();
        return CatchUp.PrimeAll(loaded, DateTime.Now);
    }

    private (DataGridView Grid, ListBox Log) BuildLayout()
    {
        var warningLabel = new Label
        {
            Text = "Läuft nur im Vordergrund – Klicks erfolgen physisch und bewegen den Mauszeiger.",
            Dock = DockStyle.Top,
            Height = 24,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(8, 0, 0, 0),
        };

        var log = new ListBox { Dock = DockStyle.Bottom, Height = 120 };

        var buttonPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 40,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = new Padding(4),
        };

        var newButton = new Button { Text = "Neu", Width = 90 };
        var editButton = new Button { Text = "Bearbeiten", Width = 90 };
        var deleteButton = new Button { Text = "Löschen", Width = 90 };
        var toggleButton = new Button { Text = "Aktiv/Inaktiv", Width = 100 };
        var testButton = new Button { Text = "Jetzt testen", Width = 100 };
        newButton.Click += OnNewClick;
        editButton.Click += OnEditClick;
        deleteButton.Click += OnDeleteClick;
        toggleButton.Click += OnToggleActiveClick;
        testButton.Click += OnTestNowClick;
        buttonPanel.Controls.Add(newButton);
        buttonPanel.Controls.Add(editButton);
        buttonPanel.Controls.Add(deleteButton);
        buttonPanel.Controls.Add(toggleButton);
        buttonPanel.Controls.Add(testButton);

        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        };
        grid.Columns.Add("Name", "Name");
        grid.Columns.Add("Trigger", "Trigger");
        grid.Columns.Add("NextDue", "Nächste Ausführung");
        grid.Columns.Add("LastResult", "Letztes Ergebnis");
        grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "Enabled", HeaderText = "Aktiv", ReadOnly = true });

        Controls.Add(warningLabel);
        Controls.Add(log);
        Controls.Add(buttonPanel);
        Controls.Add(grid);

        return (grid, log);
    }

    private async void OnTick(object? sender, EventArgs e)
    {
        var now = DateTime.Now;
        RefreshNextDueCells(now);
        if (_tickPending) return;

        _tickPending = true;
        var before = _actions;
        try
        {
            var updated = await _automation.Enqueue(service => service.Tick(before, now));
            if (IsDisposed || ReferenceEquals(updated, before)) return;

            LogFiredActions(before, updated);
            _actions = MergeRuntimeResults(_actions, before, updated);
            ActionStore.Save(_actionsPath, _actions);
            RefreshGrid();
        }
        catch (ObjectDisposedException)
        {
        }
        catch (Exception ex)
        {
            if (!IsDisposed) AppendLog($"Scheduler fehlgeschlagen: {ex.Message}");
        }
        finally
        {
            _tickPending = false;
        }
    }

    private void LogFiredActions(IReadOnlyList<ScheduledAction> before, IReadOnlyList<ScheduledAction> after)
    {
        for (var i = 0; i < after.Count; i++)
        {
            if (ReferenceEquals(before[i], after[i])) continue;

            var action = after[i];
            AppendLog($"{action.Name}: {TriggerFormatting.DescribeLastResult(action.LastResult)}");
        }
    }

    private void AppendLog(string message)
    {
        _log.Items.Insert(0, $"{DateTime.Now:HH:mm:ss} {message}");
        while (_log.Items.Count > 200) _log.Items.RemoveAt(_log.Items.Count - 1);
    }

    private void RefreshGrid()
    {
        var selectedId = (_grid.CurrentRow?.Tag as ScheduledAction)?.Id;
        _grid.Rows.Clear();

        var now = DateTime.Now;
        foreach (var action in _actions.OrderBy(a => a.Name))
        {
            var rowIndex = _grid.Rows.Add(
                action.Name,
                TriggerFormatting.DescribeTrigger(action.Trigger),
                TriggerFormatting.DescribeNextDue(action, now),
                TriggerFormatting.DescribeLastResult(action.LastResult),
                action.Enabled);
            _grid.Rows[rowIndex].Tag = action;
            if (action.Id == selectedId) _grid.CurrentCell = _grid.Rows[rowIndex].Cells[0];
        }
    }

    private void RefreshNextDueCells(DateTime now)
    {
        foreach (DataGridViewRow row in _grid.Rows)
        {
            if (row.Tag is not ScheduledAction action) continue;
            row.Cells["NextDue"].Value = TriggerFormatting.DescribeNextDue(action, now);
        }
    }

    private static IReadOnlyList<ScheduledAction> MergeRuntimeResults(
        IReadOnlyList<ScheduledAction> current,
        IReadOnlyList<ScheduledAction> before,
        IReadOnlyList<ScheduledAction> after)
    {
        var changed = new Dictionary<Guid, ScheduledAction>();
        for (var i = 0; i < after.Count; i++)
        {
            if (!ReferenceEquals(before[i], after[i])) changed[after[i].Id] = after[i];
        }

        return current.Select(action =>
        {
            if (!changed.TryGetValue(action.Id, out var runtime)) return action;
            return action with
            {
                LastFired = runtime.LastFired,
                Fired = runtime.Fired,
                LastResult = runtime.LastResult,
            };
        }).ToList();
    }

    private ScheduledAction? SelectedAction() => _grid.CurrentRow?.Tag as ScheduledAction;

    private void SaveAndRefresh()
    {
        ActionStore.Save(_actionsPath, _actions);
        RefreshGrid();
    }

    private void OnNewClick(object? sender, EventArgs e)
    {
        using var editor = new ActionEditorForm(existing: null, _automation);
        if (editor.ShowDialog(this) != DialogResult.OK || editor.Result is null) return;

        _actions = _actions.Append(editor.Result).ToList();
        SaveAndRefresh();
    }

    private void OnEditClick(object? sender, EventArgs e)
    {
        var selected = SelectedAction();
        if (selected is null) return;

        using var editor = new ActionEditorForm(selected, _automation);
        if (editor.ShowDialog(this) != DialogResult.OK || editor.Result is null) return;

        var updatedResult = editor.Result;
        _actions = _actions.Select(a => a.Id == updatedResult.Id ? updatedResult : a).ToList();
        SaveAndRefresh();
    }

    private void OnDeleteClick(object? sender, EventArgs e)
    {
        var selected = SelectedAction();
        if (selected is null) return;

        var confirm = MessageBox.Show(this, $"'{selected.Name}' löschen?", "Löschen", MessageBoxButtons.YesNo);
        if (confirm != DialogResult.Yes) return;

        _actions = _actions.Where(a => a.Id != selected.Id).ToList();
        SaveAndRefresh();
    }

    private void OnToggleActiveClick(object? sender, EventArgs e)
    {
        var selected = SelectedAction();
        if (selected is null) return;

        var toggled = selected with { Enabled = !selected.Enabled };
        _actions = _actions.Select(a => a.Id == selected.Id ? toggled : a).ToList();
        SaveAndRefresh();
    }

    private async void OnTestNowClick(object? sender, EventArgs e)
    {
        var selected = SelectedAction();
        if (selected is null) return;

        var button = sender as Button;
        if (button is not null) button.Enabled = false;
        AppendLog($"{selected.Name}: Ziel wird geprüft...");

        AutomationTestResult result;
        try
        {
            result = await _automation.Enqueue(service => service.TestClick(selected.Target));
        }
        catch (Exception ex)
        {
            result = new AutomationTestResult(false, false, ex.Message);
        }
        finally
        {
            if (button is not null && !IsDisposed) button.Enabled = true;
        }

        if (IsDisposed) return;
        var message = result.TargetFound
            ? result.ClickSucceeded ? "Klick erfolgreich." : $"Klick fehlgeschlagen: {result.Reason}"
            : $"Nicht gefunden: {result.Reason}";
        AppendLog($"{selected.Name}: {message}");
        MessageBox.Show(this, message, "Jetzt testen");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tickTimer.Stop();
            _tickTimer.Dispose();
            if (!_automationDisposed)
            {
                _automationDisposed = true;
                _ = DisposeAutomationAsync();
            }
        }

        base.Dispose(disposing);
    }

    private async Task DisposeAutomationAsync()
    {
        try
        {
            await _automation.DisposeAsync().ConfigureAwait(false);
        }
        catch (Exception)
        {
        }
    }
}
