using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace Airlock;

public partial class MainWindow
{
    private async Task ConfirmStop()
    {
        if (busy || snapshotError.Length > 0 || Services.SelectedItem is not ServiceRow row ||
            row.Value.Info?.Development != true) return;
        var selected = row.Value;
        busy = true;
        ShowDetails();
        try
        {
            var cancel = new Button { Content = "Cancelar", IsCancel = true };
            var confirm = new Button { Content = "Encerrar processo" };
            var dialog = new Window { Title = "Confirmar encerramento", Width = 480,
                SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            var endpoints = string.Join("\n", selected.Endpoints.Select(e => $"{e.Family}   {e.Address}   :{e.Port}"));
            var warning = selected.Info.Inspector?.Supervisor == true ?
                "\nO supervisor pode reiniciar o servidor." : "";
            dialog.Content = new StackPanel { Margin = new Thickness(20), Spacing = 14, Children =
            {
                new TextBlock { Text = $"Encerrar à força {Path.GetFileName(selected.Info.Image)} (PID {selected.Key.Pid})?\nInício {selected.Key.Created:O}\n{endpoints}{warning}", TextWrapping = Avalonia.Media.TextWrapping.Wrap },
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { cancel, confirm } }
            }};
            cancel.Click += (_, _) => dialog.Close(false);
            confirm.Click += (_, _) => dialog.Close(true);
            dialog.Opened += (_, _) => cancel.Focus();
            if (await dialog.ShowDialog<bool>(this))
            {
                var result = await Task.Run(() => StopAction.Run(selected));
                outcomeTarget = selected.Key;
                outcomeMessage = $"PID {selected.Key.Pid} · {result}";
            }
        }
        catch (Exception e)
        {
            outcomeTarget = selected.Key;
            outcomeMessage = $"PID {selected.Key.Pid} · Falha na operação · {e.Message}";
        }
        finally
        {
            busy = false;
            ShowDetails();
            if (Stop.IsEnabled) Stop.Focus();
            else Query.Focus();
        }
    }
}


