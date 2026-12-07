using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Automation;
using Microsoft.Win32;
using ScreenShot.Core;

namespace ScreenShot;

internal sealed class OverlayWindow : Window
{
    private static readonly SolidColorBrush PanelBrush = Dashboard.Brush("#1C1C22");
    private static readonly Brush ControlBrush = Dashboard.Brush("#2B2B34");
    private static readonly Brush DividerBrush = Dashboard.Brush("#3A3A46");
    private static readonly Brush TextBrush = Dashboard.Brush("#EDEAF5");
    private static readonly Brush MutedBrush = Dashboard.Brush("#B6B1C4");
    private static readonly Brush ActionBrush = Dashboard.Brush("#6954DB");
    private static readonly Brush ActiveBrush = Dashboard.Brush("#372C52");
    private static readonly Brush ActiveTextBrush = Dashboard.Brush("#E4DBFF");
    private static readonly Brush ActiveBorderBrush = Dashboard.Brush("#8C75EF");

    private readonly CaptureFrame frame;
    private readonly Settings settings;
    private readonly Canvas canvas;
    private readonly EditorSurface surface;
    private readonly Border toolbar;
    private readonly TextBlock hint;
    private readonly Border hintPanel;
    private readonly TextBlock cropSize;
    private readonly Dictionary<Tool, SelectionButton> toolButtons = new();
    private readonly Button undoButton, redoButton;
    private readonly ListBox widthPicker;
    private readonly Button colorButton;
    private readonly Dictionary<string,SelectionButton> swatches = new();
    private readonly WrapPanel styleRow;
    private readonly TextBlock sizeLabel;
    private bool textSizeMode;
    private bool syncingStyle;
    private Tool tool = Tool.Arrow;
    private string color = "#FF4D67";
    private double strokeWidth = 3;
    private string gesture = "";
    private Pt start;
    private Box originalArea;
    private Mark? originalMark;
    private bool edgeLeft, edgeTop, edgeRight, edgeBottom;
    private TextBox? textEditor;
    private Border? textPanel;
    private Mark? editingMark;
    private bool exporting;
    private HwndSource? hwndSource;
    internal event Action<string>? Completed;
    internal bool OpenedExternalViewer { get; private set; }

    internal OverlayWindow(CaptureFrame frame, Settings settings)
    {
        this.frame = frame; this.settings = settings;
        Title = "ScreenShot — select an area"; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = true; Topmost = true; Background = Brushes.Black; WindowStartupLocation = WindowStartupLocation.Manual;
        surface = new EditorSurface(frame.Bitmap);
        canvas = new Canvas { Width = frame.Bitmap.PixelWidth, Height = frame.Bitmap.PixelHeight, ClipToBounds = true };
        canvas.Children.Add(surface);
        hint = new TextBlock { Text = "Drag to select an area  •  Esc to cancel", FontSize = 13, Foreground = TextBrush, TextWrapping = TextWrapping.Wrap };
        hintPanel = new Border
        {
            Child = hint, Background = PanelBrush, BorderBrush = DividerBrush, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8, 12, 8), IsHitTestVisible = false
        };
        canvas.Children.Add(hintPanel);
        Canvas.SetLeft(hintPanel, 24);
        Canvas.SetTop(hintPanel, 24);

        var rows = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(3, 0, 0, 5) };
        var close = IconButton("Close", "", Close);
        close.Background = Brushes.Transparent;
        close.ToolTip = "Cancel capture (Esc)";
        AutomationProperties.SetName(close, "Cancel capture");
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        cropSize = new TextBlock { Foreground = MutedBrush, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        header.Children.Add(cropSize);
        rows.Children.Add(header);

        var tools = new WrapPanel();
        foreach (var (value, label, key) in new[]
        {
            (Tool.Select, "Move", "V"), (Tool.Arrow, "Arrow", "A"), (Tool.Pen, "Pen", "P"), (Tool.Line, "Line", "L"),
            (Tool.Rectangle, "Box", "R"), (Tool.Highlight, "Highlight", "H"), (Tool.Text, "Text", "T"), (Tool.Eraser, "Eraser", "E")
        })
        {
            var button = new SelectionButton
            {
                Content = EditorIcons.Label(value.ToString(), ""), Padding = new Thickness(7), MinWidth = 34,
                MinHeight = 34, Margin = new Thickness(2), ToolTip = $"{label} ({key})"
            };
            AutomationProperties.SetName(button, label);
            if (value == Tool.Select)
                AutomationProperties.SetHelpText(button, "Select a mark to move it. Drag empty space to move the crop.");
            button.Click += (_, _) => SetTool(value);
            toolButtons[value] = button;
            tools.Children.Add(button);
        }
        var history = new StackPanel { Orientation = Orientation.Horizontal };
        history.Children.Add(new Border { Width = 1, Height = 20, Margin = new Thickness(7, 0, 7, 0), Background = DividerBrush });
        undoButton = IconButton("Undo", "", () => Undo(false));
        undoButton.ToolTip = "Undo (Ctrl+Z)";
        history.Children.Add(undoButton);
        redoButton = IconButton("Redo", "", () => Undo(true));
        redoButton.ToolTip = "Redo (Ctrl+Y)";
        history.Children.Add(redoButton);
        tools.Children.Add(history);
        rows.Children.Add(tools);

        styleRow = new WrapPanel { Margin = new Thickness(2, 6, 2, 2) };
        styleRow.Children.Add(new TextBlock
        {
            Text = "Color", Foreground = MutedBrush, FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3, 0, 7, 0)
        });
        foreach (var (shade, name) in new[]
        {
            ("#FF4D67", "Red"), ("#FBBF24", "Yellow"), ("#34D399", "Green"), ("#38BDF8", "Blue"),
            ("#A78BFA", "Purple"), ("#FFFFFF", "White"), ("#172233", "Dark")
        })
        {
            var swatch = new SelectionButton
            {
                Width = 22, Height = 22, MinHeight = 22, Padding = new Thickness(0), Margin = new Thickness(2, 4, 2, 4),
                VerticalAlignment = VerticalAlignment.Center, Background = Dashboard.Brush(shade), ToolTip = name
            };
            swatch.Click += (_, _) => SetColor(shade);
            AutomationProperties.SetName(swatch, name + " color");
            swatches[shade] = swatch;
            styleRow.Children.Add(swatch);
        }
        colorButton = IconButton("CustomColor", "", ChooseColor);
        colorButton.ToolTip = "Custom color";
        colorButton.MinHeight = 30;
        colorButton.MinWidth = 30;
        colorButton.Padding = new Thickness(5);
        AutomationProperties.SetName(colorButton, "Custom color");
        styleRow.Children.Add(colorButton);
        sizeLabel = new TextBlock
        {
            Text = "Thickness", Foreground = MutedBrush, FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 9, 0)
        };
        widthPicker = new ListBox
        {
            Style = (Style)FindResource("SizePresets"), SelectedValuePath = "Tag",
            VerticalAlignment = VerticalAlignment.Center
        };
        widthPicker.SelectionChanged += (_, _) =>
        {
            if (syncingStyle || widthPicker.SelectedValue is not double width) return;
            CommitText();
            strokeWidth = width;
            ApplyStyle(width: width);
        };
        var sizeControls = new DockPanel { Margin = new Thickness(0, 2, 0, 0) };
        DockPanel.SetDock(sizeLabel, Dock.Left);
        sizeControls.Children.Add(sizeLabel);
        sizeControls.Children.Add(widthPicker);
        rows.Children.Add(styleRow);
        rows.Children.Add(sizeControls);

        rows.Children.Add(new Border { Height = 1, Background = DividerBrush, Margin = new Thickness(2, 7, 2, 6) });
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        var crop = IconButton("Crop", "Reselect", Reselect);
        crop.ToolTip = "Select a new capture area";
        actions.Children.Add(crop);
        var print = IconButton("Print", "PDF / Print", OpenPdf);
        print.ToolTip = "Open in your default PDF app (Ctrl+P)";
        actions.Children.Add(print);
        var save = IconButton("Save", "Save…", Save);
        save.ToolTip = "Save image (Ctrl+S)";
        actions.Children.Add(save);
        var copy = IconButton("Copy", "Copy", () => _ = CopyAsync());
        copy.ToolTip = "Copy image (Ctrl+C)";
        copy.Background = ActionBrush;
        copy.Foreground = Brushes.White;
        actions.Children.Add(copy);
        rows.Children.Add(actions);
        toolbar = new Border
        {
            Child = rows, Background = PanelBrush, BorderBrush = DividerBrush, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12), Padding = new Thickness(10), Visibility = Visibility.Collapsed
        };
        canvas.Children.Add(toolbar);
        Content = new Viewbox { Stretch = Stretch.Fill, Child = canvas };
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            hwndSource = HwndSource.FromHwnd(handle); hwndSource?.AddHook(WindowHook);
            if(!Native.SetWindowPos(handle, new IntPtr(-1), frame.Left, frame.Top, frame.Bitmap.PixelWidth, frame.Bitmap.PixelHeight, 0x0040))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(),"Could not position the capture overlay.");
        };
        Loaded += (_, _) => { surface.Focus(); SetTool(Tool.Arrow); };
        Closed += (_, _) => { hwndSource?.RemoveHook(WindowHook); };
        surface.MouseLeftButtonDown += PointerDown;
        surface.QueryCursor += (_, e) =>
        {
            e.Cursor = CursorAt(Position(e));
            e.Handled = true;
        };
        surface.MouseMove += PointerMove;
        surface.MouseLeftButtonUp += PointerUp;
        surface.LostMouseCapture += (_, _) => CancelGesture();
        Deactivated += (_, _) => CancelGesture();
        PreviewKeyDown += OnKey;
    }
    private IntPtr WindowHook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
    {
        // One fixed virtual-desktop HWND: ignore suggested per-monitor repositioning.
        if (msg == 0x02E0) handled = true;
        if (msg == 0x007E) { Dispatcher.BeginInvoke(Close); handled = true; }
        return IntPtr.Zero;
    }
    private static Button MakeButton(string label, Action action)
    {
        var button = new Button
        {
            Content = label, Padding = new Thickness(9, 6, 9, 6), FontSize = 12,
            MinHeight = 34, MinWidth = 34, Margin = new Thickness(2), Focusable = true,
            Background = ControlBrush, Foreground = TextBrush
        };
        AutomationProperties.SetName(button, label);
        button.Click += (_, _) => action();
        return button;
    }
    private static Button IconButton(string icon, string label, Action action)
    {
        var button = MakeButton(label, action);
        button.Content = EditorIcons.Label(icon, label);
        string name = label.Length > 0 ? label : icon;
        AutomationProperties.SetName(button, name);
        button.ToolTip = name;
        return button;
    }
    private Pt Position(MouseEventArgs e)
    {
        var p = e.GetPosition(surface); return new(Math.Clamp(p.X,0,surface.Width),Math.Clamp(p.Y,0,surface.Height));
    }
    private Pt InsideArea(Pt p) => new(Math.Clamp(p.X,surface.Area.X,surface.Area.Right),Math.Clamp(p.Y,surface.Area.Y,surface.Area.Bottom));
    private void SetTool(Tool value)
    {
        CommitText(); tool = value; surface.Selected = null;
        foreach (var (buttonTool, button) in toolButtons)
        {
            bool active = buttonTool == value;
            button.IsSelected = active;
            button.Background = active ? ActiveBrush : ControlBrush;
            button.Foreground = active ? ActiveTextBrush : TextBrush;
            button.BorderBrush = active ? ActiveBorderBrush : Brushes.Transparent;
        }
        Refresh();
    }
    private Pt lastErasePoint;
    internal Cursor CursorAt(Pt point)
    {
        if (!surface.HasSelection || gesture == "select") return Cursors.Cross;
        if (gesture is "move-area" or "move-mark") return Cursors.SizeAll;
        if (gesture == "erase") return Cursors.Hand;
        if (gesture == "draw") return Cursors.Pen;

        var edges = surface.Area.HitEdges(point);
        if (gesture == "resize")
        {
            // Follow the grabbed handle even when it crosses its opposite edge.
            bool flipX = (edgeLeft && point.X > originalArea.Right) || (edgeRight && point.X < originalArea.X);
            bool flipY = (edgeTop && point.Y > originalArea.Bottom) || (edgeBottom && point.Y < originalArea.Y);
            edges = (flipX ? edgeRight : edgeLeft, flipY ? edgeBottom : edgeTop,
                     flipX ? edgeLeft : edgeRight, flipY ? edgeTop : edgeBottom);
        }
        if (edges.Left || edges.Right)
        {
            if (edges.Top || edges.Bottom)
                return edges.Left == edges.Top ? Cursors.SizeNWSE : Cursors.SizeNESW;
            return Cursors.SizeWE;
        }
        if (edges.Top || edges.Bottom) return Cursors.SizeNS;
        if (!surface.Area.Contains(point)) return Cursors.Arrow;
        return tool switch { Tool.Select => Cursors.SizeAll, Tool.Text => Cursors.IBeam, Tool.Eraser => Cursors.Hand, _ => Cursors.Pen };
    }
    private void PointerDown(object sender, MouseButtonEventArgs e)
    {
        if (exporting) return;
        CommitText(); surface.Focus(); var p = Position(e); start = p;
        originalArea = surface.Area;
        edgeLeft = edgeRight = edgeTop = edgeBottom = false;
        if (!surface.HasSelection)
        { gesture = "select"; surface.HasSelection = true; surface.Area = Box.FromDrag(p,p,surface.Width,surface.Height); }
        else
        {
            var b = surface.Area;
            (edgeLeft,edgeTop,edgeRight,edgeBottom)=b.HitEdges(p);
            if (edgeLeft || edgeRight || edgeTop || edgeBottom) gesture = "resize";
            else if (!b.Contains(p)) { surface.Selected = null; Refresh(); return; }
            else if (tool == Tool.Eraser)
            {
                BeginErase(p);
            }
            else if (tool == Tool.Select)
            {
                originalMark = surface.Document.Items.Reverse().FirstOrDefault(m => MarkRenderer.HitTest(m,p));
                surface.Selected = originalMark?.Id;
                SyncStyle(originalMark);
                if (originalMark != null && e.ClickCount == 2 && originalMark.Tool == Tool.Text) { BeginText(originalMark.Points[0],originalMark); return; }
                gesture = originalMark == null ? "move-area" : "move-mark";
            }
            else if (tool == Tool.Text) { var existing=surface.Document.Items.Reverse().FirstOrDefault(m=>m.Tool==Tool.Text&&MarkRenderer.HitTest(m,p));BeginText(existing?.Points[0]??p,existing); return; }
            else
            {
                gesture = "draw";
                surface.Preview = new Mark(Guid.NewGuid(), tool, new[] { p }, color, strokeWidth, "");
                surface.Selected = null;
            }
        }
        if (!surface.CaptureMouse()) { CancelGesture(); return; }
        toolbar.Visibility = Visibility.Collapsed; Refresh(false); e.Handled = true;
    }
    internal void BeginErase(Pt point)
    {
        gesture = "erase";
        lastErasePoint = point;
        surface.Selected = null;
        var top = surface.Document.Items.LastOrDefault(mark => MarkRenderer.HitTest(mark, point));
        if (top != null) surface.PendingErase.Add(top.Id);
    }
    internal void ContinueErase(Pt point)
    {
        if (point == lastErasePoint) return;
        var from = MarkRenderer.Point(lastErasePoint);
        var to = MarkRenderer.Point(point);
        lastErasePoint = point;
        if (!MarkRenderer.ClipSegment(MarkRenderer.Rect(surface.Area), ref from, ref to)) return;
        foreach (var mark in surface.Document.Items)
            if (!surface.PendingErase.Contains(mark.Id) && MarkRenderer.HitTest(mark, from, to))
                surface.PendingErase.Add(mark.Id);
    }
    internal void CommitErase()
    {
        surface.Document.RemoveMany(surface.PendingErase);
        surface.PendingErase.Clear();
    }
    private void PointerMove(object sender, MouseEventArgs e)
    {
        var p = Position(e);
        if (gesture.Length == 0) return;
        switch (gesture)
        {
            case "erase": ContinueErase(p); break;
            case "select": surface.Area = Box.FromDrag(start,p,surface.Width,surface.Height); break;
            case "resize": surface.Area = originalArea.Resize(p,edgeLeft,edgeTop,edgeRight,edgeBottom,surface.Width,surface.Height); break;
            case "move-area": surface.Area = originalArea.Move(p.X-start.X,p.Y-start.Y,surface.Width,surface.Height); break;
            case "move-mark": if (originalMark != null) surface.Preview = originalMark.Translate(p.X-start.X,p.Y-start.Y); break;
            case "draw":
                if (surface.Preview != null)
                {
                    p = InsideArea(p);
                    var points = surface.Preview.Tool == Tool.Pen ? surface.Preview.Points.Append(p).ToArray() : new[] { start,p };
                    surface.Preview = surface.Preview with { Points = points };
                }
                break;
        }
        Refresh(false);
    }
    private void PointerUp(object sender, MouseButtonEventArgs e)
    {
        if (gesture.Length == 0) return;
        PointerMove(sender,e);
        if (gesture == "erase") CommitErase();
        if (surface.Preview != null)
        {
            if (gesture == "draw") surface.Document.Add(surface.Preview);
            else if (gesture == "move-mark") surface.Document.Replace(surface.Preview);
        }
        surface.Preview = null; originalMark = null; gesture = ""; surface.ReleaseMouseCapture();
        if (!surface.Area.IsUsable) surface.HasSelection = false;
        Refresh();
    }
    private void CancelGesture()
    {
        if(gesture.Length==0)return;
        if(gesture=="erase")surface.PendingErase.Clear();
        if(gesture=="select")surface.HasSelection=false;
        else if(gesture is "resize" or "move-area")surface.Area=originalArea;
        gesture="";surface.Preview=null;originalMark=null;
        if(surface.IsMouseCaptured)surface.ReleaseMouseCapture();
        Refresh();
    }
    private void Refresh(bool layout = true)
    {
        if (surface.IsMouseOver) Mouse.UpdateCursor();
        surface.InvalidateVisual(); undoButton.IsEnabled = surface.Document.CanUndo; redoButton.IsEnabled = surface.Document.CanRedo;
        UpdateStyleControls();
        var dimensions = $"{Math.Ceiling(surface.Area.Width):0} × {Math.Ceiling(surface.Area.Height):0} px";
        cropSize.Text = dimensions;
        bool adjustingCrop = gesture is "select" or "resize" or "move-area";
        hint.Text = adjustingCrop ? dimensions : "Drag to select an area  •  Esc to cancel";
        hintPanel.Visibility = !surface.HasSelection || adjustingCrop ? Visibility.Visible : Visibility.Collapsed;
        if (layout)
            toolbar.Visibility = surface.HasSelection && surface.Area.IsUsable ? Visibility.Visible : Visibility.Collapsed;
        bool positionToolbar = layout && toolbar.Visibility == Visibility.Visible;
        bool positionHint = adjustingCrop;
        if (!surface.HasSelection)
            hintPanel.ClearValue(MaxWidthProperty);
        if (!positionToolbar && !positionHint) return;

        // Keep controls on the monitor containing the selection end, not in a virtual-desktop gap.
        int edgeOffset = surface.Area.IsUsable ? 1 : 0;
        var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point(
            frame.Left + (int)surface.Area.Right - edgeOffset, frame.Top + (int)surface.Area.Bottom - edgeOffset));
        var bounds = screen.Bounds;
        double minX = Math.Max(0, bounds.Left - frame.Left), minY = Math.Max(0, bounds.Top - frame.Top);
        double maxX = Math.Min(surface.Width, bounds.Right - frame.Left), maxY = Math.Min(surface.Height, bounds.Bottom - frame.Top);
        double maxWidth = Math.Max(0, maxX - minX - 16);
        if (positionToolbar)
        {
            toolbar.Width = Math.Min(448, maxWidth);
            toolbar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var size = toolbar.DesiredSize;
            double x = Math.Clamp(surface.Area.Right - size.Width, minX + 8, Math.Max(minX + 8, maxX - size.Width - 8));
            double y = surface.Area.Bottom + 12;
            if (y + size.Height > maxY - 8 && surface.Area.Y - minY > maxY - surface.Area.Bottom)
                y = surface.Area.Y - size.Height - 12;
            y = Math.Clamp(y, minY + 8, Math.Max(minY + 8, maxY - size.Height - 8));
            Canvas.SetLeft(toolbar, x);
            Canvas.SetTop(toolbar, y);
        }
        if (positionHint)
        {
            hintPanel.MaxWidth = maxWidth;
            hintPanel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var size = hintPanel.DesiredSize;
            Canvas.SetLeft(hintPanel, Math.Clamp(surface.Area.X, minX + 8, Math.Max(minX + 8, maxX - size.Width - 8)));
            Canvas.SetTop(hintPanel, Math.Max(minY + 8, surface.Area.Y - size.Height - 8));
        }
    }
    private static double Luminance(Color color) => 0.2126 * color.ScR + 0.7152 * color.ScG + 0.0722 * color.ScB;

    private void BeginText(Pt point, Mark? existing)
    {
        if (existing != null) SyncStyle(existing);
        editingMark = existing ?? new Mark(Guid.NewGuid(),Tool.Text,new[] {point},color,strokeWidth,"",Math.Max(40,Math.Min(480,surface.Area.Right-point.X)));
        var editorInk = Dashboard.Brush(editingMark.Color);
        double inkLuminance = Luminance(editorInk.Color);
        double panelLuminance = Luminance(PanelBrush.Color);
        double contrastOnDark = (Math.Max(inkLuminance, panelLuminance) + 0.05) / (Math.Min(inkLuminance, panelLuminance) + 0.05);
        double contrastOnWhite = 1.05 / (inkLuminance + 0.05);
        textEditor = new TextBox { Text = existing?.Text ?? "", FontFamily = new FontFamily("Segoe UI"), FontSize = 18+editingMark.Width*3,
            Foreground = editorInk, CaretBrush = editorInk, Background = contrastOnDark > contrastOnWhite ? PanelBrush : Brushes.White,
            Padding = new Thickness(4),
            Width = (editingMark.TextWidth>0?editingMark.TextWidth:480)+10, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
            MaxHeight=Math.Max(50,Math.Min(260,surface.Height-70)),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            BorderBrush = ActiveBorderBrush, BorderThickness = new Thickness(2) };
        AutomationProperties.SetName(textEditor, "Annotation text");
        var textRows=new StackPanel();textRows.Children.Add(textEditor);
        var textActions = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        var apply = MakeButton("Apply ↵", () => CommitText());
        apply.Background = ActionBrush;
        apply.Foreground = Brushes.White;
        AutomationProperties.SetName(apply, "Apply text");
        textActions.Children.Add(apply);
        textActions.Children.Add(MakeButton("Cancel", () => CommitText(true)));
        textRows.Children.Add(textActions);
        textRows.Children.Add(new TextBlock
        {
            Text = "Enter to apply  •  Shift+Enter for a new line  •  Esc to discard", Foreground = MutedBrush,
            FontSize = 12, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(3, 4, 3, 3), MaxWidth = Math.Clamp(textEditor.Width, 128, 325)
        });
        textPanel = new Border
        {
            Child = textRows, Background = PanelBrush, BorderBrush = DividerBrush, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(5)
        };
        canvas.Children.Add(textPanel);PositionTextPanel();textEditor.TextChanged+=(_,_)=>PositionTextPanel();
        Refresh();
        textEditor.Focus(); textEditor.SelectAll();
    }
    private void PositionTextPanel()
    {
        if(textPanel==null||editingMark==null)return;
        textPanel.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));var p=editingMark.Points[0];
        Canvas.SetLeft(textPanel,Math.Clamp(p.X-5,0,Math.Max(0,surface.Width-textPanel.DesiredSize.Width)));
        Canvas.SetTop(textPanel,Math.Clamp(p.Y-5,0,Math.Max(0,surface.Height-textPanel.DesiredSize.Height)));
    }
    private void CommitText(bool cancel = false)
    {
        if (textEditor == null || editingMark == null) return;
        if (!cancel && !string.IsNullOrWhiteSpace(textEditor.Text))
        {
            var updated = editingMark with { Text = textEditor.Text };
            if (surface.Document.Items.Any(m=>m.Id==updated.Id)) surface.Document.Replace(updated); else surface.Document.Add(updated);
            surface.Selected=updated.Id;
        }
        else if(!cancel&&surface.Document.Items.Any(m=>m.Id==editingMark.Id)){surface.Document.Remove(editingMark.Id);surface.Selected=null;}
        if(textPanel!=null)canvas.Children.Remove(textPanel); textPanel=null;textEditor = null; editingMark = null; surface.Focus(); Refresh();
    }
    private void Undo(bool redo)
    {
        CommitText(); if (redo) surface.Document.Redo(); else surface.Document.Undo(); surface.Selected = null; Refresh();
    }
    private void Reselect()
    {
        CommitText(); surface.HasSelection = false; surface.Selected = null; Refresh();
        // Keep annotation history; selecting a new crop never destroys edits.
    }
    private void ChooseColor()
    {
        CommitText();
        using var picker = new System.Windows.Forms.ColorDialog { FullOpen = true, Color = System.Drawing.ColorTranslator.FromHtml(color) };
        if (picker.ShowDialog(new WindowHandle(new WindowInteropHelper(this).Handle)) != System.Windows.Forms.DialogResult.OK) return;
        SetColor($"#{picker.Color.R:X2}{picker.Color.G:X2}{picker.Color.B:X2}");
    }
    private void SetColor(string value){CommitText();color=value;ApplyStyle(color:value);}
    private void SyncStyle(Mark? mark){if(mark==null)return;syncingStyle=true;try{color=mark.Color;strokeWidth=mark.Width;}finally{syncingStyle=false;}}
    private void UpdateStyleControls()
    {
        foreach (var (shade, swatch) in swatches)
        {
            bool active = shade == color;
            swatch.IsSelected = active;
            swatch.BorderThickness = new Thickness(active ? 2 : 1);
            swatch.BorderBrush = active ? ActiveTextBrush : DividerBrush;
        }
        var selected=surface.Selected is Guid id ? surface.Document.Items.FirstOrDefault(m=>m.Id==id) : null;
        var effectiveTool=editingMark?.Tool ?? selected?.Tool ?? tool;
        styleRow.Visibility=effectiveTool is Tool.Select or Tool.Eraser ? Visibility.Collapsed : Visibility.Visible;
        bool showSize=effectiveTool is not (Tool.Highlight or Tool.Eraser or Tool.Select);
        ((FrameworkElement)widthPicker.Parent).Visibility = showSize ? Visibility.Visible : Visibility.Collapsed;
        sizeLabel.Visibility=widthPicker.Visibility=showSize ? Visibility.Visible : Visibility.Collapsed;
        bool isText=effectiveTool==Tool.Text;
        syncingStyle=true;
        try {
            if(widthPicker.Items.Count==0 || textSizeMode!=isText) {
                textSizeMode=isText;widthPicker.Items.Clear();
                foreach(double width in new double[]{2,3,5,8,12})
                {
                    string label = $"{(isText ? 18 + width * 3 : width):0.#} px";
                    var caption = new TextBlock { Text = label, FontSize = 11, Foreground = TextBrush, HorizontalAlignment = HorizontalAlignment.Center };
                    var item = new ListBoxItem { Tag = width, ToolTip = label };
                    if (!isText)
                    {
                        var sample = new StackPanel { Orientation = Orientation.Horizontal };
                        sample.Children.Add(new Border { Width = 13, Height = width, VerticalAlignment = VerticalAlignment.Center,
                            CornerRadius = new CornerRadius(width / 2), Background = ActiveTextBrush, Margin = new Thickness(0,0,5,0) });
                        sample.Children.Add(caption);
                        item.Content = sample;
                    }
                    else item.Content = caption;
                    AutomationProperties.SetName(item, label);
                    widthPicker.Items.Add(item);
                }
            }
            sizeLabel.Text=isText ? "Font size" : "Thickness";
            widthPicker.ToolTip=isText ? "Font size in pixels" : "Stroke thickness in pixels";
            AutomationProperties.SetName(widthPicker,isText ? "Font size" : "Stroke thickness");
            widthPicker.SelectedValue=strokeWidth;
        } finally { syncingStyle=false; }
    }
    private void ApplyStyle(string? color=null,double? width=null)
    {
        if (surface.Selected is Guid id)
        { var mark=surface.Document.Items.FirstOrDefault(m=>m.Id==id); if(mark!=null)surface.Document.Replace(mark.WithStyle(color,width)); }
        Refresh();
    }
    private void OnKey(object sender, KeyEventArgs e)
    {
        if (textEditor != null)
        {
            if(e.Key==Key.Enter&&(Keyboard.FocusedElement is Button||e.OriginalSource is Button))return;
            if (e.Key == Key.Escape) { CommitText(true); e.Handled=true; }
            else if (e.Key == Key.Enter && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) { CommitText(); e.Handled=true; }
            else if(e.Key==Key.P&&Keyboard.Modifiers.HasFlag(ModifierKeys.Control)){OpenPdf();e.Handled=true;}
            else if(e.Key==Key.S&&Keyboard.Modifiers.HasFlag(ModifierKeys.Control)){CommitText();Save();e.Handled=true;}
            return;
        }
        if (gesture.Length>0 && e.Key!=Key.Escape) return;
        if (e.Key == Key.Escape) { Close(); e.Handled=true; }
        else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            switch(e.Key)
            {
                case Key.C: _=CopyAsync(); e.Handled=true; break;
                case Key.P: OpenPdf(); e.Handled=true; break;
                case Key.S: Save(); e.Handled=true; break;
                case Key.Z: Undo(Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)); e.Handled=true; break;
                case Key.Y: Undo(true); e.Handled=true; break;
                case Key.A: surface.Area=new(0,0,surface.Width,surface.Height); surface.HasSelection=true; Refresh(); e.Handled=true; break;
            }
        }
        else if (e.Key == Key.Delete && surface.Selected is Guid id) { surface.Document.Remove(id); surface.Selected=null; Refresh(); e.Handled=true; }
        else if (e.Key == Key.F2 && surface.Selected is Guid selected)
        { var mark=surface.Document.Items.FirstOrDefault(m=>m.Id==selected); if(mark?.Tool==Tool.Text)BeginText(mark.Points[0],mark); e.Handled=true; }
        else if(Keyboard.Modifiers==ModifierKeys.None&&!widthPicker.IsKeyboardFocusWithin)
        {
            Tool? next=e.Key switch{Key.V=>Tool.Select,Key.A=>Tool.Arrow,Key.P=>Tool.Pen,Key.L=>Tool.Line,Key.R=>Tool.Rectangle,Key.H=>Tool.Highlight,Key.T=>Tool.Text,Key.E=>Tool.Eraser,_=>null};
            if(next.HasValue){SetTool(next.Value);e.Handled=true;}
        }
    }
    private async Task CopyAsync()
    {
        if (exporting || !surface.HasSelection || !surface.Area.IsUsable) return;
        CommitText(); exporting=true;
        try
        {
            var bitmap=MarkRenderer.Export(frame.Bitmap,surface.Area,surface.Document.Items);
            for (int attempt=0;;attempt++)
            {
                try { Clipboard.SetImage(bitmap); break; }
                catch (COMException) when(attempt<4) { await Task.Delay(70); }
            }
            Completed?.Invoke($"Copied {bitmap.PixelWidth} × {bitmap.PixelHeight} image to clipboard."); Close();
        }
        catch(Exception ex) { MessageBox.Show(this,"Could not copy the image. Try saving it instead.\n"+ex.Message,"ScreenShot"); }
        finally { exporting=false; }
    }
    private void OpenPdf()
    {
        if (exporting || !surface.HasSelection || !surface.Area.IsUsable) return;
        CommitText();
        exporting = true;
        try
        {
            var image = MarkRenderer.Export(frame.Bitmap, surface.Area, surface.Document.Items);
            PdfLauncher.Open(image);
            OpenedExternalViewer = true;
            Close();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Could not open the screenshot in your default PDF app.\n" + ex.Message, "ScreenShot");
        }
        finally { exporting = false; }
    }
    private void Save()
    {
        if(exporting || !surface.HasSelection || !surface.Area.IsUsable)return;
        CommitText(); exporting=true;
        try
        {
            var dialog=new SaveFileDialog { Title="Save screenshot", Filter=ImageFile.Filter, DefaultExt=".png", AddExtension=true,
                FileName=$"Screenshot-{DateTime.Now:yyyyMMdd-HHmmss}", InitialDirectory=Directory.Exists(settings.SaveFolder)?settings.SaveFolder:Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) };
            if(dialog.ShowDialog(this)!=true)return;
            var bitmap=MarkRenderer.Export(frame.Bitmap,surface.Area,surface.Document.Items);
            ImageFile.Save(bitmap,dialog.FileName);
            settings.SaveFolder=Path.GetDirectoryName(dialog.FileName)!;
            try { settings.Save(); } catch(Exception ex) when(ex is IOException or UnauthorizedAccessException) { /* Image was saved; folder preference is best effort. */ }
            Completed?.Invoke("Saved to " + dialog.FileName); Close();
        }
        catch(Exception ex) { MessageBox.Show(this,"Could not save the image.\n"+ex.Message,"ScreenShot"); }
        finally { exporting=false; }
    }
    private sealed class WindowHandle(IntPtr handle) : System.Windows.Forms.IWin32Window { public IntPtr Handle => handle; }
}
