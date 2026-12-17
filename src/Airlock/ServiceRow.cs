using System.ComponentModel;

namespace Airlock;

internal sealed class ServiceRow(Service value) : INotifyPropertyChanged
{
    internal Service Value { get; private set; } = value;
    public string Title => Value.Title;
    private static readonly Dictionary<string, Avalonia.Media.Imaging.Bitmap> Icons = [];
    private static string IconName(Service service) => service.Info?.Technology switch
    {
        "Angular" => "angular-classic",
        "Vite" => "vite",
        "Node.js" => "nodejs",
        ".NET" or "ASP.NET Core" => "dotnet",
        _ when Path.GetFileName(service.Info?.Image)?.ToLowerInvariant() is "docker desktop.exe" or "com.docker.backend.exe" => "docker",
        _ => "process"
    };
    public Avalonia.Media.Imaging.Bitmap TechnologyIcon
    {
        get
        {
            string name = IconName(Value);
            if (Icons.TryGetValue(name, out var icon)) return icon;
            using var stream = Avalonia.Platform.AssetLoader.Open(new Uri($"avares://Airlock/Assets/Icons/{name}-48.png"));
            return Icons[name] = new Avalonia.Media.Imaging.Bitmap(stream);
        }
    }
    public string Ports => Value.Ports;
    private ServiceView? outsideView;
    public string Subtitle => outsideView is {} view ? $"{Value.Subtitle}\nEncontrado fora de {view}" : Value.Subtitle;
    internal void SetOutsideView(ServiceView? view)
    {
        if (outsideView == view) return;
        outsideView = view;
        Notify(nameof(Subtitle));
    }
    public event PropertyChangedEventHandler? PropertyChanged;
    internal void Update(Service next)
    {
        var old = Value;
        Value = next;
        if (IconName(old) != IconName(next)) Notify(nameof(TechnologyIcon));
        if (old.Title != Title) Notify(nameof(Title));
        if (old.Ports != Ports) Notify(nameof(Ports));
        if (old.Subtitle != next.Subtitle) Notify(nameof(Subtitle));
    }
    private void Notify(string name) => PropertyChanged?.Invoke(this, new(name));
}

