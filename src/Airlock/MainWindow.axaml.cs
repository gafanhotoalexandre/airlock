using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace Airlock;

public partial class MainWindow : Window
{
    private readonly Catalog catalog = new();
    private readonly CancellationTokenSource lifetime = new();
    private readonly Dictionary<Instance, DateTime> refreshed = [];
    private string snapshotError = "";
    private readonly System.Collections.ObjectModel.ObservableCollection<ServiceRow> visible = [];
    private bool busy;
    private bool rendering;
    private bool scanned;
    private Instance? outcomeTarget;
    private string outcomeMessage = "";

    public MainWindow()
    {
        InitializeComponent();
        Services.ItemsSource = visible;
        Stop.Click += async (_, _) => await ConfirmStop();
        Query.TextChanged += (_, _) => Render();
        VersionText.Text = $"Windows · v{typeof(App).Assembly.GetName().Version?.ToString(3)}";
        ViewFilter.ItemsSource = new[] { ServiceView.Todos, ServiceView.Desenvolvimento, ServiceView.Aplicativos };
        ViewFilter.SelectedItem = ServiceView.Desenvolvimento;
        ViewFilter.SelectionChanged += (_, _) => Render();
        Services.SelectionChanged += (_, _) =>
        {
            if (rendering) return;
            if (Services.SelectedItem is ServiceRow row && outcomeTarget != row.Value.Key)
            {
                outcomeTarget = null;
                outcomeMessage = "";
            }
            ShowDetails();
        };
        bool? stacked = null;
        SizeChanged += (_, e) =>
        {
            bool narrow = e.NewSize.Width < 690;
            if (stacked == narrow) return;
            stacked = narrow;
            Workspace.ColumnDefinitions = new(narrow ? "*" : "*,2*");
            Workspace.RowDefinitions = new(narrow ? "*,*" : "*");
            Grid.SetColumn(Inspector, narrow ? 0 : 1);
            Grid.SetRow(Inspector, narrow ? 1 : 0);
            Split.ColumnDefinitions = new(narrow ? "*" : "1.2*,*");
            Split.RowDefinitions = new(narrow ? "Auto,Auto" : "Auto");
            Grid.SetRow(ReasonPanel, narrow ? 1 : 0);
            Grid.SetColumn(ReasonPanel, narrow ? 0 : 1);
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape && Query.IsFocused && !string.IsNullOrEmpty(Query.Text))
            {
                Query.Clear();
                e.Handled = true;
            }
            if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control)
            {
                Query.Focus();
                Query.SelectAll();
                e.Handled = true;
            }
        };
        Opened += async (_, _) =>
        {
            Query.Focus();
            try { await Task.WhenAll(Observe(lifetime.Token), Enrich(lifetime.Token)); }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        };
        Closed += (_, _) => lifetime.Cancel();
    }

    private async Task Observe(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            var snapshot = await Task.Run(() =>
            {
                var (listeners, error) = TcpListeners.Snapshot();
                var rows = listeners.GroupBy(x => x.Pid).Select(g =>
                    new Service(new(g.Key, ProcessProbe.Identity(g.Key)), g.ToArray())).ToArray();
                return (rows, error);
            }, token);
            token.ThrowIfCancellationRequested();
            catalog.Refresh(snapshot.rows);
            foreach (var key in refreshed.Keys.Except(catalog.Items.Keys).ToArray()) refreshed.Remove(key);
            snapshotError = snapshot.error;
            scanned = true;
            Render();
            await Task.Delay(2000, token);
        }
    }

    private async Task Enrich(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            var due = catalog.Items.Values.Where(s => s.Key.Created.HasValue &&
                refreshed.GetValueOrDefault(s.Key) < DateTime.UtcNow.AddSeconds(-12))
                .OrderByDescending(s => s.Matches(Query.Text?.Trim() ?? "", CurrentView))
                .ThenBy(s => refreshed.GetValueOrDefault(s.Key)).Take(4).ToArray();
            if (due.Length == 0) { await Task.Delay(250, token); continue; }
            var results = await Task.Run(() =>
            {
                using var wmi = new WmiProbe();
                return due.Select(s =>
                {
                    token.ThrowIfCancellationRequested();
                    try { return (s.Key, Info: Inspection.Read(s.Key, wmi)); }
                    catch (Exception error) when (error is not OutOfMemoryException and not OperationCanceledException)
                    {
                        return (s.Key, Info: new Details(null, null, null, $"Metadados indisponíveis ({error.GetType().Name})."));
                    }
                }).ToArray();
            }, token);
            token.ThrowIfCancellationRequested();
            foreach (var (key, info) in results)
                if (catalog.Apply(key, info)) refreshed[key] = DateTime.UtcNow;
            Render();
        }
    }

    private ServiceView CurrentView => ViewFilter.SelectedItem is ServiceView view ? view : ServiceView.Desenvolvimento;

    private void Render()
    {
        string search = Query.Text?.Trim() ?? "";
        var rows = catalog.Items.Values.Where(s => s.Matches(search, CurrentView))
            .OrderByDescending(s => s.Recognized).ThenBy(s => s.Key.Pid).ToArray();
        rendering = true;
        var keys = rows.Select(x => x.Key).ToHashSet();
        for (int i = visible.Count - 1; i >= 0; i--)
            if (!keys.Contains(visible[i].Value.Key)) visible.RemoveAt(i);
        for (int i = 0; i < rows.Length; i++)
        {
            if (i == visible.Count || visible[i].Value.Key != rows[i].Key)
            {
                int index = -1;
                for (int j = i + 1; j < visible.Count; j++)
                    if (visible[j].Value.Key == rows[i].Key) { index = j; break; }
                if (index < 0) visible.Insert(i, new ServiceRow(rows[i]));
                else { visible.Move(index, i); visible[i].Update(rows[i]); }
            }
            else visible[i].Update(rows[i]);
        }
        for (int i = 0; i < rows.Length; i++)
            visible[i].SetOutsideView(rows[i].InView(CurrentView) ? null : CurrentView);
        rendering = false;
        ShowDetails();
        Count.Text = $"{rows.Length} processos";
        Status.Text = !scanned ? "Identificando serviços…" : snapshotError.Length > 0
            ? $"Coleta incompleta · {snapshotError}"
            : CurrentView == ServiceView.Desenvolvimento && catalog.Items.Values.Any(s => s.Key.Created.HasValue && s.Info is null) ? "Identificando serviços…"
            : rows.Length == 0 ? "Nenhum listener corresponde aos filtros nesta leitura."
            : "Monitoramento TCP ativo · IPv4 e IPv6";
    }

    private void ShowDetails()
    {
        var selected = (Services.SelectedItem as ServiceRow)?.Value;
        Stop.IsEnabled = !busy && snapshotError.Length == 0 && selected?.Info?.Development == true;
        Stop.Content = Stop.IsEnabled ? "Encerrar processo…" : "Somente inspeção";
        var info = selected?.Info;
        var details = info?.Inspector;
        var title = selected?.Title ?? "Selecione um processo";
        Heading.Text = info?.Project is { Length: > 0 } project && info.Technology is {} technology
            ? $"{technology} do {char.ToUpperInvariant(project[0])}{project[1..]}" : title;
        Outcome.Text = selected is null || selected.Key == outcomeTarget ? outcomeMessage : "";
        if (Outcome.Text.Length == 0 && Stop.IsEnabled) Outcome.Text = "O encerramento afeta todas as portas deste processo.";
        ContentSections.IsVisible = selected != null;
        Stop.IsVisible = selected != null;
        if (selected == null) return;
        Basis.Text = details?.Identification ?? (info?.Explanation ?? "Consultando identidade do processo");
        Meta.Text = $"{Path.GetFileName(info?.Image) ?? "Processo"} · PID {selected.Key.Pid}";
        Basis.Text = string.Join("\n", new[] { Basis.Text, selected.Key.Created is {} created ? $"Início    {created.ToLocalTime():dd/MM HH:mm:ss}" : null,
            details?.Origin is {} origin ? $"Ancestral observado    {origin}" : null }.Where(x => x != null));
        Endpoints.Text = string.Join("\n", selected.Endpoints.Select(e => $"{e.Address}   :{e.Port}    {e.Family}"));
        var ancestors = details?.Ancestors ?? [];
        Tree.Text = ancestors.Length == 0 ? "Nenhum ancestral confirmado" : string.Join("\n",
            ancestors.Select((name, index) => new string(' ', index * 2) + (index == 0 ? "" : "└ ") + name));
        Target.Text = $"└ {Path.GetFileName(info?.Image) ?? title} · PID {selected.Key.Pid}";
        Body.Text = string.IsNullOrWhiteSpace(info?.Explanation) ? "Evidências indisponíveis" : info.Explanation;
        DirectoryText.Text = details?.Directory ?? "Indisponível";
        CommandText.Text = details?.Command ?? "Indisponível";
    }
}

