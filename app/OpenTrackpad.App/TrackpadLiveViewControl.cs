using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using OpenTrackpad.Core.Input;
using OpenTrackpad.Interop.Ptp;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace OpenTrackpad.App;

/// <summary>
/// Draws the latest PTP frame: one ellipse per reported contact, sized and
/// rotated from the vendor TouchMajor/TouchMinor/Orientation fields. Palms
/// (finger type 6/7 or rejected Confidence) are orange, hovering contacts
/// are grey, and real surface contacts are blue.
/// </summary>
public sealed class TrackpadLiveViewControl : FrameworkElement
{
    // Logical ranges from the MagicTrackpad2ForWindows v2.3 HID descriptor
    // (WellspringMt2.h): X 0..7612, Y 0..5065.
    internal const double LogicalMaxX = 7612;
    internal const double LogicalMaxY = 5065;

    private static readonly Brush SurfaceBrush = new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3C));
    private static readonly Brush SurfaceDownBrush = new SolidColorBrush(Color.FromRgb(0x48, 0x48, 0x4A));
    private static readonly Pen BorderPen = new(new SolidColorBrush(Color.FromRgb(0x6E, 0x6E, 0x73)), 1.2);
    private static readonly Brush FingerFill = new SolidColorBrush(Color.FromArgb(0x59, 0x0A, 0x84, 0xFF));
    private static readonly Pen FingerPen = new(new SolidColorBrush(Color.FromRgb(0x40, 0x9C, 0xFF)), 1.4);
    private static readonly Brush PalmFill = new SolidColorBrush(Color.FromArgb(0x66, 0xFF, 0x9F, 0x0A));
    private static readonly Pen PalmPen = new(new SolidColorBrush(Color.FromRgb(0xFF, 0x9F, 0x0A)), 1.4);
    private static readonly Brush HoverFill = new SolidColorBrush(Color.FromArgb(0x40, 0x98, 0x98, 0x9D));
    private static readonly Pen HoverPen = new(new SolidColorBrush(Color.FromRgb(0x98, 0x98, 0x9D)), 1.2);
    private static readonly Brush LabelBrush = new SolidColorBrush(Color.FromRgb(0xF5, 0xF5, 0xF7));
    private static readonly Brush PalmZoneBrush = new SolidColorBrush(Color.FromArgb(0x1A, 0xFF, 0x9F, 0x0A));
    private static readonly Pen PalmZonePen;
    private static readonly Typeface LabelTypeface = new("Segoe UI");

    static TrackpadLiveViewControl()
    {
        PalmZonePen = new Pen(new SolidColorBrush(Color.FromRgb(0xFF, 0x9F, 0x0A)), 1.4)
        {
            DashStyle = new DashStyle(new DoubleCollection { 6, 4 }, 0),
        };
    }

    private PtpInputReport? _frame;
    private bool _draggingEdge;

    /// <summary>Configured bottom dead-zone edge in logical Y units.</summary>
    public int BottomEdgeY { get; private set; } = TouchContact.BottomEdgeY;

    /// <summary>Raised while the edge line is dragged (preview only, not saved).</summary>
    public event Action<int>? BottomEdgePreviewChanged;

    /// <summary>Raised when a drag finishes.</summary>
    public event Action<int>? BottomEdgeChanged;

    public void SetBottomEdgeY(int bottomEdgeY)
    {
        int clamped = Math.Clamp(bottomEdgeY, 0, (int)LogicalMaxY);
        if (clamped == BottomEdgeY) return;

        BottomEdgeY = clamped;
        InvalidateVisual();
    }

    public void SetFrame(PtpInputReport? frame)
    {
        _frame = frame;
        InvalidateVisual();
    }

    public void Clear()
    {
        _frame = null;
        InvalidateVisual();
    }

    private Rect GetPadRect()
    {
        double aspect = LogicalMaxX / LogicalMaxY;
        double padWidth = Math.Min(ActualWidth, ActualHeight * aspect);
        double padHeight = padWidth / aspect;
        return new Rect(
            (ActualWidth - padWidth) / 2,
            (ActualHeight - padHeight) / 2,
            padWidth,
            padHeight);
    }

    private double EdgeLineY(Rect pad) =>
        pad.Y + pad.Height * (1 - Math.Clamp(BottomEdgeY, 0, (int)LogicalMaxY) / LogicalMaxY);

    protected override void OnRender(DrawingContext drawingContext)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0)
            return;

        var pad = GetPadRect();

        bool buttonDown = _frame?.Button == 1;
        drawingContext.DrawRoundedRectangle(
            buttonDown ? SurfaceDownBrush : SurfaceBrush, BorderPen, pad, 18, 18);

        double lineY = EdgeLineY(pad);
        if (pad.Bottom - lineY > 0)
        {
            drawingContext.DrawRectangle(
                PalmZoneBrush, null, new Rect(pad.X + 1, lineY, pad.Width - 2, pad.Bottom - lineY - 1));
            drawingContext.DrawLine(
                PalmZonePen, new Point(pad.X + 2, lineY), new Point(pad.Right - 2, lineY));
        }

        var present = new List<TouchContact>();
        if (_frame is not null)
        {
            foreach (TouchContact contact in _frame.Touch.Contacts)
            {
                if (contact.IsPresent)
                    present.Add(contact);
            }
        }

        if (present.Count == 0)
        {
            var empty = new FormattedText(
                Loc.T("LiveView.Empty"),
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                LabelTypeface,
                13,
                LabelBrush,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            drawingContext.DrawText(
                empty,
                new Point(
                    pad.X + (pad.Width - empty.Width) / 2,
                    pad.Y + (pad.Height - empty.Height) / 2));
            return;
        }

        double scaleX = pad.Width / LogicalMaxX;
        double scaleY = pad.Height / LogicalMaxY;
        for (int i = 0; i < present.Count; i++)
        {
            TouchContact contact = present[i];
            double centerX = pad.X + Math.Clamp(contact.X / LogicalMaxX, 0, 1) * pad.Width;
            double centerY = pad.Y + Math.Clamp(contact.Y / LogicalMaxY, 0, 1) * pad.Height;

            // Unrotated ellipse axes (logical units); TouchMajor/TouchMinor are
            // stored at quarter scale. Fall back to the bounding-box Width/
            // Height, then to a nominal finger size.
            double majorLength = contact.TouchMajor > 0
                ? contact.TouchMajor * 4d
                : contact.Height > 0 ? contact.Height : 280;
            double minorLength = contact.TouchMinor > 0
                ? contact.TouchMinor * 4d
                : contact.Width > 0 ? contact.Width : 280;
            double radiusX = Math.Max(3, minorLength / 2 * scaleX);
            double radiusY = Math.Max(3, majorLength / 2 * scaleY);

            // Orientation raw value: 4 = major axis along Y, 22.5 deg per step,
            // lower values rotate clockwise.
            double angleDeg = (4 - (contact.Orientation & 7)) * 22.5;

            Brush fill;
            Pen pen;
            if (contact.IsPalmFor(BottomEdgeY))
            {
                fill = PalmFill;
                pen = PalmPen;
            }
            else if (!contact.Tip)
            {
                fill = HoverFill;
                pen = HoverPen;
            }
            else
            {
                fill = FingerFill;
                pen = FingerPen;
            }

            drawingContext.PushTransform(new RotateTransform(angleDeg, centerX, centerY));
            drawingContext.DrawEllipse(fill, pen, new Point(centerX, centerY), radiusX, radiusY);
            drawingContext.Pop();

            var label = new FormattedText(
                (i + 1).ToString(CultureInfo.InvariantCulture),
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                LabelTypeface,
                12,
                LabelBrush,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
            drawingContext.DrawText(
                label,
                new Point(centerX - label.Width / 2, centerY - label.Height / 2));
        }
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (IsNearEdgeLine(e))
        {
            _draggingEdge = true;
            CaptureMouse();
            UpdateEdgeFromMouse(e);
            e.Handled = true;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_draggingEdge)
        {
            UpdateEdgeFromMouse(e);
            e.Handled = true;
        }
        else
        {
            Cursor = IsNearEdgeLine(e) ? Cursors.SizeNS : null;
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_draggingEdge) return;

        _draggingEdge = false;
        ReleaseMouseCapture();
        BottomEdgeChanged?.Invoke(BottomEdgeY);
        e.Handled = true;
    }

    private bool IsNearEdgeLine(MouseEventArgs e)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return false;

        Rect pad = GetPadRect();
        Point position = e.GetPosition(this);
        return Math.Abs(position.Y - EdgeLineY(pad)) <= 8 &&
               position.X >= pad.X && position.X <= pad.Right;
    }

    private void UpdateEdgeFromMouse(MouseEventArgs e)
    {
        Rect pad = GetPadRect();
        if (pad.Height <= 0) return;

        Point position = e.GetPosition(this);
        double fraction = Math.Clamp((position.Y - pad.Y) / pad.Height, 0, 1);
        int edgeY = (int)Math.Round((1 - fraction) * LogicalMaxY);
        SetBottomEdgeY(edgeY);
        BottomEdgePreviewChanged?.Invoke(BottomEdgeY);
    }
}
