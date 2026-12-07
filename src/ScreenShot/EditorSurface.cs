using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ScreenShot.Core;

namespace ScreenShot;

internal sealed class EditorSurface : FrameworkElement
{
    private static readonly Brush OutsideSelection = Dashboard.Brush("#930E0E13");
    private static readonly Pen SelectionOutline = new(Brushes.White, 1);
    private static readonly Pen HandleOutline = new(Dashboard.Brush("#44347C"), 1);
    private static readonly Brush HandleFill = Dashboard.Brush("#E4DBFF");
    private static readonly Pen MarkOutline = new(Dashboard.Brush("#9F8AF8"), 1) { DashStyle = DashStyles.Dash };

    internal BitmapSource Screenshot { get; }
    internal Document Document { get; } = new();
    internal Box Area { get; set; }
    internal bool HasSelection { get; set; }
    internal System.Collections.Generic.HashSet<Guid> PendingErase { get; } = new();
    internal Mark? Preview { get; set; }
    internal Guid? Selected { get; set; }
    internal EditorSurface(BitmapSource image) { Screenshot = image; Width = image.PixelWidth; Height = image.PixelHeight; Focusable = true; }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        dc.DrawImage(Screenshot, new Rect(0, 0, Width, Height));
        if (!HasSelection) { dc.DrawRectangle(OutsideSelection, null, new Rect(0, 0, Width, Height)); return; }
        dc.DrawRectangle(OutsideSelection, null, new Rect(0, 0, Width, Area.Y));
        dc.DrawRectangle(OutsideSelection, null, new Rect(0, Area.Bottom, Width, Math.Max(0, Height - Area.Bottom)));
        dc.DrawRectangle(OutsideSelection, null, new Rect(0, Area.Y, Area.X, Area.Height));
        dc.DrawRectangle(OutsideSelection, null, new Rect(Area.Right, Area.Y, Math.Max(0, Width - Area.Right), Area.Height));
        dc.PushClip(new RectangleGeometry(MarkRenderer.Rect(Area)));
        foreach (var mark in Document.Items) if (!PendingErase.Contains(mark.Id) && Preview?.Id != mark.Id) MarkRenderer.Draw(dc, mark);
        if (Preview != null) MarkRenderer.Draw(dc, Preview);
        foreach (var mark in Document.Items)
        {
            if (mark.Id != Selected) continue;
            var bounds = MarkRenderer.Bounds(Preview?.Id == mark.Id ? Preview : mark);
            dc.DrawRectangle(null, MarkOutline, bounds);
        }
        dc.Pop();
        dc.DrawRectangle(null, SelectionOutline, MarkRenderer.Rect(Area));
        foreach (var p in new[] { new Point(Area.X,Area.Y), new Point(Area.Right,Area.Y),new Point(Area.X,Area.Bottom),new Point(Area.Right,Area.Bottom),new Point(Area.X+Area.Width/2,Area.Y),new Point(Area.X+Area.Width/2,Area.Bottom),new Point(Area.X,Area.Y+Area.Height/2),new Point(Area.Right,Area.Y+Area.Height/2) })
            dc.DrawRoundedRectangle(HandleFill, HandleOutline, new Rect(p.X-4,p.Y-4,8,8), 2, 2);
    }
}
