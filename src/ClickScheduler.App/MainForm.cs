using System.Drawing;
using System.Windows.Forms;
using ClickScheduler.Core;

namespace ClickScheduler.App;

public sealed class MainForm : Form
{
    private readonly string _actionsPath;
    private readonly FlaUiAutomationAdapter _automation;
    private readonly Scheduler _scheduler;
    private readonly System.Windows.Forms.Timer _tickTimer;

    private readonly DataGridView _grid;
    private readonly ListBox _log;

    private IReadOnlyList<ScheduledAction> _actions;

    public MainForm()
    {
        _actionsPath = ResolveActionsPath();
        _automation = new FlaUiAutomationAdapter();
        _scheduler = new Scheduler(_automation, _automation);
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

    private void OnTick(object? sender, EventArgs e)
    {
        var now = DateTime.Now;
        var updated = _scheduler.Tick(_actions, now);
        if (ReferenceEquals(updated, _actions))
        {
            RefreshGrid();
            return;
        }

        LogFiredActions(_actions, updated);
        _actions = updated;
        ActionStore.Save(_actionsPath, _actions);
        RefreshGrid();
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

    private ScheduledAction? SelectedAction() => _grid.CurrentRow?.Tag as ScheduledAction;

    private void SaveAndRefresh()
    {
        ActionStore.Save(_actionsPath, _actions);
        RefreshGrid();
    }

    private void OnNewClick(object? sender, EventArgs e)
    {
        using var editor = new ActionEditorForm(existing: null, _automation, _automation);
        if (editor.ShowDialog(this) != DialogResult.OK || editor.Result is null) return;

        _actions = _actions.Append(editor.Result).ToList();
        SaveAndRefresh();
    }

    private void OnEditClick(object? sender, EventArgs e)
    {
        var selected = SelectedAction();
        if (selected is null) return;

        using var editor = new ActionEditorForm(selected, _automation, _automation);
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

    private void OnTestNowClick(object? sender, EventArgs e)
    {
        var selected = SelectedAction();
        if (selected is null) return;

        var resolved = _automation.Resolve(selected.Target);
        if (!resolved.Found)
        {
            MessageBox.Show(this, $"Nicht gefunden: {resolved.Reason}", "Jetzt testen");
            return;
        }

        var click = _automation.Click(resolved.Point);
        MessageBox.Show(this, click.Success ? "Klick erfolgreich." : $"Klick fehlgeschlagen: {click.Reason}", "Jetzt testen");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tickTimer.Stop();
            _tickTimer.Dispose();
            _automation.Dispose();
        }

        base.Dispose(disposing);
    }
}
