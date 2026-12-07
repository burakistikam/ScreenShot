using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace ScreenShot;

internal sealed class Dashboard : Window
{
    private readonly App app;
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap, FontSize = 13, Foreground = Brush("#504A60"), LineHeight = 18 };
    private readonly Button shortcutButton = new();
    private readonly Button cancelButton = new() { Content = "Cancel", Visibility = Visibility.Collapsed, Margin = new Thickness(8, 0, 0, 0) };
    private readonly TextBlock shortcutHint = new();
    private readonly TextBlock shortcutLabel = new();
    private bool recording;

    internal Dashboard(App app)
    {
        this.app = app;
        Title = "ScreenShot"; Width = 480; Height = 352; MinWidth = 365; MinHeight = 312;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Brush("#F7F6FA"); FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
        UseLayoutRounding = true;
        var root = new StackPanel { Margin = new Thickness(22, 18, 22, 15) };
        var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 17) };
        var version = typeof(Dashboard).Assembly.GetName().Version!;
        var versionLabel = Text($"v{version.ToString(3)}", 12, "#666176");
        versionLabel.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(versionLabel, Dock.Right); heading.Children.Add(versionLabel);
        var logo = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(10),
            Background = Brush("#272333"), Margin = new Thickness(0, 0, 10, 0),
            Child = Glyph("M2,8 L2,2 8,2 M16,2 L22,2 22,8 M22,16 L22,22 16,22 M8,22 L2,22 2,16 M9,12 L15,12 M12,9 L12,15", 20, "#D9CFFF") };
        heading.Children.Add(logo);
        heading.Children.Add(Text("ScreenShot", 24, "#262232", FontWeights.SemiBold));
        root.Children.Add(heading);

        var face = new DockPanel { LastChildFill = true };
        var selection = new Grid { Width = 54, Height = 44, Margin = new Thickness(8, 0, 0, 0) };
        selection.Children.Add(new Border { Width = 41, Height = 30, CornerRadius = new CornerRadius(3),
            BorderThickness = new Thickness(1), Background = Brush("#427E65E4"), BorderBrush = Brush("#C1B0FF"),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(1, 4, 0, 0) });
        var pointer = Glyph("M2,1 L3,20 8,15 12,23 16,21 12,13 20,13 Z", 24, "#463698");
        pointer.Fill = Brushes.White; pointer.HorizontalAlignment = HorizontalAlignment.Right;
        pointer.VerticalAlignment = VerticalAlignment.Bottom; selection.Children.Add(pointer);
        DockPanel.SetDock(selection, Dock.Right); face.Children.Add(selection);
        var actionText = new StackPanel();
        actionText.Children.Add(Text("Capture screenshot", 21, "#FFFFFF", FontWeights.SemiBold));
        actionText.Children.Add(Text("Drag to select an area of your screen.", 13, "#F0EBFF"));
        face.Children.Add(actionText);
        var capture = new Button { Content = face, Background = new LinearGradientBrush(Brush("#5942BE").Color, Brush("#7257D7").Color, 12), Foreground = Brushes.White,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0),
            Padding = new Thickness(18, 13, 18, 15) };
        capture.Click += async (_, _) => { CancelRecording(); await app.CaptureAsync(); };
        AutomationProperties.SetName(capture, "Capture screenshot");
        AutomationProperties.SetHelpText(capture, "Select an area of your screen to capture and annotate.");
        root.Children.Add(capture);

        var shortcutRow = new DockPanel();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        shortcutButton.Content = "Change"; shortcutButton.Margin = new Thickness(0);
        foreach (var button in new[] { shortcutButton, cancelButton })
        {
            button.Background = Brush("#F2EFF9"); button.Foreground = Brush("#473B70");
            button.Padding = new Thickness(10, 5, 10, 5); button.MinHeight = 32;
            buttons.Children.Add(button);
        }
        shortcutButton.Click += (_, _) => BeginRecording(); cancelButton.Click += (_, _) => CancelRecording(true);
        AutomationProperties.SetName(shortcutButton, "Change capture shortcut");
        DockPanel.SetDock(buttons, Dock.Right); shortcutRow.Children.Add(buttons);
        var keys = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
        keys.Children.Add(Text("Capture shortcut", 12, "#625C70"));
        shortcutLabel.TextWrapping = TextWrapping.Wrap; shortcutLabel.FontSize = 15;
        shortcutLabel.FontWeight = FontWeights.SemiBold; shortcutLabel.Foreground = Brush("#272333");
        keys.Children.Add(shortcutLabel); shortcutRow.Children.Add(keys);
        var shortcutCard = new StackPanel(); shortcutCard.Children.Add(shortcutRow);
        shortcutHint.Text = "Press a key or combination. Esc cancels."; shortcutHint.TextWrapping = TextWrapping.Wrap;
        shortcutHint.FontSize = 12; shortcutHint.Foreground = Brush("#655D74"); shortcutHint.Margin = new Thickness(0, 7, 0, 0);
        shortcutHint.Visibility = Visibility.Collapsed; shortcutCard.Children.Add(shortcutHint);
        root.Children.Add(new Border { Background = Brushes.White, BorderBrush = Brush("#DFDCE6"), BorderThickness = new Thickness(1),
            Padding = new Thickness(15, 10, 12, 11), Margin = new Thickness(0, 10, 0, 12), CornerRadius = new CornerRadius(10), Child = shortcutCard });

        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        root.Children.Add(status);
        var footer = Text("Closing this window keeps ScreenShot in the tray.", 11, "#686274");
        footer.Margin = new Thickness(0, 3, 0, 0); root.Children.Add(footer);
        Content = new ScrollViewer { Content = root, Background = Background, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        UpdateShortcutLabel();
        SetStatus(app.ShortcutStatus.Length == 0 ? "Ready to capture." : app.ShortcutStatus);
        Closing += (_, e) => { if (!app.Exiting) { e.Cancel = true; CancelRecording(); Hide(); } };
        Deactivated += (_, _) => CancelRecording(true);
        PreviewKeyDown += RecordShortcut;
    }

    private static System.Windows.Shapes.Path Glyph(string geometry, double size, string color) => new()
    {
        Data = Geometry.Parse(geometry), Width = size, Height = size, Stretch = Stretch.Uniform,
        Stroke = Brush(color), StrokeThickness = 1.8, StrokeLineJoin = PenLineJoin.Round,
        StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
    };
    private static TextBlock Text(string text, double size, string color, FontWeight? weight = null) => new() { Text = text, FontSize = size, Foreground = Brush(color), FontWeight = weight ?? FontWeights.Normal, TextWrapping = TextWrapping.Wrap };
    internal void SetStatus(string text) => status.Text = text;
    private void BeginRecording()
    {
        recording = true; app.RecordingShortcut = true; shortcutButton.Content = "Press a key…"; cancelButton.Visibility = Visibility.Visible; shortcutHint.Visibility = Visibility.Visible;
        SetStatus("Listening for your shortcut…"); shortcutButton.Focus();
    }
    private void UpdateShortcutLabel()
    {
        shortcutButton.Content = "Change";
        shortcutLabel.Text = app.Preferences.ShortcutLabel;
    }
    private void RecordShortcut(object sender, KeyEventArgs e)
    {
        if (!recording) return;
        if (e.IsRepeat) { e.Handled = true; return; }
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.Tab && (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0) return;
        e.Handled = true;
        if (key == Key.Escape) { CancelRecording(true); return; }
        // Keyboard activation must still let the explicit Cancel button work.
        if (cancelButton.IsKeyboardFocused && key is Key.Space or Key.Enter) { CancelRecording(true); return; }
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        var modifiers = Keyboard.Modifiers;
        if (!IsSupportedShortcut(key, modifiers))
        { SetStatus("Press a key, optionally with Ctrl, Alt or Shift. Esc cancels; Tab moves between controls."); return; }
        uint flags = 0;
        if (modifiers.HasFlag(ModifierKeys.Alt)) flags |= 1;
        if (modifiers.HasFlag(ModifierKeys.Control)) flags |= 2;
        if (modifiers.HasFlag(ModifierKeys.Shift)) flags |= 4;
        if (modifiers.HasFlag(ModifierKeys.Windows)) flags |= 8;
        string label = (flags == 0 ? "" : modifiers.ToString().Replace(", ", " + ") + " + ") + (key == Key.PrintScreen ? "Print Screen" : key == Key.Scroll ? "Scroll Lock" : key.ToString());
        uint virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        bool unchanged = app.Preferences.Modifiers == flags && app.Preferences.Key == virtualKey;
        if (!app.ChangeShortcut(flags, virtualKey, label)) { SetStatus("Those keys are in use. Try another shortcut, or cancel to keep your previous keys."); return; }
        CancelRecording();
        string typingWarning = flags == 0 && IsLetterOrDigit(key) ? " This key may trigger while typing." : "";
        SetStatus((unchanged ? "Shortcut unchanged. " : "Shortcut ready. ") + app.Preferences.ShortcutLabel + " captures from any app." + typingWarning);
    }
    internal static bool IsSupportedShortcut(Key key, ModifierKeys modifiers) =>
        key is not (Key.None or Key.Escape or Key.System or Key.ImeProcessed or Key.DeadCharProcessed
            or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) &&
        !(key == Key.Tab && (modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0) &&
        KeyInterop.VirtualKeyFromKey(key) != 0;

    private static bool IsLetterOrDigit(Key key)
    {
        int value = (int)key;
        return value >= (int)Key.A && value <= (int)Key.Z ||
               value >= (int)Key.D0 && value <= (int)Key.D9 ||
               value >= (int)Key.NumPad0 && value <= (int)Key.NumPad9;
    }

    internal void ConfirmCurrentShortcut()
    {
        if (!recording) return;
        CancelRecording();
        SetStatus("Shortcut unchanged. " + app.Preferences.ShortcutLabel + " captures from any app.");
    }

    private void CancelRecording(bool announce = false)
    {
        bool wasRecording = recording; recording = false; app.RecordingShortcut = false; cancelButton.Visibility = Visibility.Collapsed;
        shortcutHint.Visibility = Visibility.Collapsed; UpdateShortcutLabel();
        if (announce && wasRecording) SetStatus("Shortcut change canceled. " + app.Preferences.ShortcutLabel + " is still set.");
    }
    internal static SolidColorBrush Brush(string color) => new((Color)ColorConverter.ConvertFromString(color));
}
