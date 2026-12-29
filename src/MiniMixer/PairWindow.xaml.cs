using System.Windows;
using MiniMixer.Remote;
using MiniMixer.Theming;

namespace MiniMixer;

/// <summary>Aviso "¿Permitir a este celular…?". Se cierra solo si el celular cancela o pasa el tiempo.</summary>
public partial class PairWindow : Window
{
    private readonly TaskCompletionSource<bool> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private PairWindow(PairRequest request)
    {
        InitializeComponent();
        Question.Text = $"¿Permitir que «{request.Name}» controle Mini-Mixer?";
        Code.Text = request.Code.Insert(3, " ");
        SourceInitialized += (_, _) => ThemeManager.Attach(this);
        Closed += (_, _) => _answer.TrySetResult(false);
    }

    /// <summary>Llamar desde el hilo de UI.</summary>
    public static async Task<bool> Ask(PairRequest request, CancellationToken cancel)
    {
        var w = new PairWindow(request);
        using var registration = cancel.Register(() => w.Dispatcher.InvokeAsync(w.Close));
        w.Show();
        return await w._answer.Task;
    }

    private void OnAllow(object sender, RoutedEventArgs e) { _answer.TrySetResult(true); Close(); }
    private void OnDeny(object sender, RoutedEventArgs e) => Close();
}
