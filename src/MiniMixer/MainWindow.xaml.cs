using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MiniMixer.Theming;
using MiniMixer.ViewModels;

namespace MiniMixer;

public partial class MainWindow : Window
{
    private enum LayoutMode { None, Wide, Narrow }

    // Anchos a partir de los que cambia la disposición (en DIPs, ancho útil del ScrollViewer)
    private const double WideMinWidth = 960;   // [A1-A3] | [MixSalidas + apps] en una fila

    private readonly MainViewModel _viewModel;
    private LayoutMode _mode = LayoutMode.None;

    public MainWindow()
    {
        InitializeComponent();

        // No abrir más grande que la pantalla
        var area = SystemParameters.WorkArea;
        Width = Math.Min(Width, area.Width * 0.95);
        Height = Math.Min(Height, area.Height * 0.95);

        _viewModel = new MainViewModel();
        DataContext = _viewModel;

        RootScroll.SizeChanged += (_, e) => ApplyLayout(e.NewSize.Width);

        SourceInitialized += (_, _) => ThemeManager.Attach(this);

        // Oculta en la bandeja: el audio sigue, pero no se gastan recursos en dibujar medidores.
        IsVisibleChanged += (_, _) => _viewModel.SetMetersActive(IsVisible);

        // Closed sólo llega al salir de verdad (cerrar con la X se cancela y oculta la ventana).
        Closed += (_, _) => _viewModel.Dispose();
    }

    /// <summary>
    /// Diseño adaptable:
    ///  - Ancho:  [A1-A3][MixSalidas + Apps]
    ///  - Estrecho: todo en una columna
    /// Lo que no cabe en vertical se desplaza con la barra de scroll.
    /// </summary>
    private void ApplyLayout(double width)
    {
        var mode = width >= WideMinWidth ? LayoutMode.Wide : LayoutMode.Narrow;
        if (mode == _mode) return;
        _mode = mode;

        RootGrid.ColumnDefinitions.Clear();
        RootGrid.RowDefinitions.Clear();

        switch (mode)
        {
            case LayoutMode.Wide:
                AddColumns(GridLength.Auto, new GridLength(1, GridUnitType.Star));
                AddRows(1);
                Place(OutputEqSection, 0, 0);
                Place(RightSection, 0, 1);
                break;

            default:
                AddColumns(new GridLength(1, GridUnitType.Star));
                AddRows(2);
                Place(RightSection, 0, 0); // en ventanas estrechas, lo más usado primero
                Place(OutputEqSection, 1, 0);
                break;
        }
    }

    private void AddColumns(params GridLength[] widths)
    {
        foreach (var w in widths) RootGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
    }

    private void AddRows(int count)
    {
        for (int i = 0; i < count; i++) RootGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
    }

    private static void Place(UIElement element, int row, int column)
    {
        Grid.SetRow(element, row);
        Grid.SetColumn(element, column);
    }

    // ---- Ratón sobre una aplicación (tecla o fila): clic = desplegar/minimizar, rueda = volumen ----
    // Los controles (altavoz, barra, A1–A3) marcan el clic como atendido, así que aquí sólo llega el resto.
    // Se exige pulsar y soltar en el mismo sitio para que un arrastre que termina encima no cuente como clic.
    private object? _pressedRow;

    private void OnAppRowMouseDown(object sender, MouseButtonEventArgs e) => _pressedRow = sender;

    private void OnAppRowMouseUp(object sender, MouseButtonEventArgs e)
    {
        bool same = ReferenceEquals(_pressedRow, sender);
        _pressedRow = null;
        if (same && sender is FrameworkElement { DataContext: AppStripViewModel app }) app.IsExpanded = !app.IsExpanded;
    }

    private void OnAppRowMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: AppStripViewModel app }) return;
        app.Gain += e.Delta / (double)Mouse.MouseWheelDeltaForOneLine * 2; // 2 % por paso de rueda
        e.Handled = true; // que no se desplace además la página
    }

    // ---- Temas ----
    private void OnThemePresetClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: ThemePreset preset }) _viewModel.Theme.UsePreset(preset);
    }

    private void OnThemeResetClick(object sender, RoutedEventArgs e) => _viewModel.Theme.Reset();

    private void OnPickColorClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: ThemeColorViewModel color }) return;
        using var dialog = new System.Windows.Forms.ColorDialog
        {
            FullOpen = true,
            Color = System.Drawing.Color.FromArgb(color.Color.R, color.Color.G, color.Color.B)
        };
        var owner = new System.Windows.Forms.NativeWindow();
        owner.AssignHandle(new System.Windows.Interop.WindowInteropHelper(this).Handle);
        try
        {
            if (dialog.ShowDialog(owner) == System.Windows.Forms.DialogResult.OK)
                color.Hex = $"#{dialog.Color.R:X2}{dialog.Color.G:X2}{dialog.Color.B:X2}";
        }
        finally { owner.ReleaseHandle(); }
    }

    // ---- Celular ----
    private void OnCopyLinkClick(object sender, RoutedEventArgs e)
    {
        try { Clipboard.SetText(_viewModel.Remote.Link); } catch (System.Runtime.InteropServices.COMException) { /* portapapeles ocupado */ }
    }

    private void OnForgetDeviceClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: Remote.PairedDevice device }) _viewModel.Remote.Forget(device);
    }

    private void OnRenewTokenClick(object sender, RoutedEventArgs e) => _viewModel.Remote.RenewToken();

    private void OnRestartClick(object sender, RoutedEventArgs e) => ((App)Application.Current).Restart();
}
