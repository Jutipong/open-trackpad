namespace OpenTrackpad.Core.Input;

public readonly record struct TouchContact(
    int Id,
    bool Tip,
    bool Confidence,
    int X,
    int Y,
    int Pressure,
    int FingerType = 0,
    int State = 0,
    int Width = 0,
    int Height = 0,
    int Size = 0,
    int TouchMajor = 0,
    int TouchMinor = 0,
    int Orientation = 0)
{
    // Default bottom dead-zone edge: Y >= BottomEdgeY is the bottom
    // ~3.7 mm of the surface (logical max 5065). A palm heel resting there
    // presses with Pressure > 0, so bottom-edge presses are treated as palm
    // even when the firmware still reports a finger type. Captured sessions
    // show real fingers never press that deep (max Y 2849); every
    // bottom-edge press was a palm contact. The app exposes this edge as a
    // setting and stamps it onto each frame (BottomPalmEdgeY).
    public const int BottomEdgeY = 4900;
    public const int LogicalMaxY = 5065;

    // MT2 firmware reports palms as Finger 6 (on the pad) and 7 (floating at
    // the edge). The v2.3 driver only clears Confidence for finger 6, so a
    // type 7 palm can still arrive with Tip=1 / Confidence=1.
    // States 1/2 are transition/floating and 6/7 are near-field or unknown;
    // only 3..5 are real surface contacts. State 0 means "not reported".
    public bool IsActive => IsActiveFor(BottomEdgeY);

    public bool IsPalm => IsPalmFor(BottomEdgeY);

    public bool IsActiveFor(int bottomEdgeY) =>
        Tip &&
        Confidence &&
        !IsPalmFor(bottomEdgeY) &&
        (State == 0 || State is >= 3 and <= 5);

    public bool IsPalmFor(int bottomEdgeY) =>
        !Confidence ||
        FingerType is 6 or 7 ||
        (Y >= bottomEdgeY && Pressure > 0);

    // True when the report slot carries a real contact (finger or palm),
    // including a hovering one (Tip off, State 1/2). Empty slots are zeroed.
    public bool IsPresent =>
        Id != 0 && (Tip || Confidence) && (Width > 0 || TouchMajor > 0 || State is 1 or 2);
}

public sealed record TouchFrame(long TimestampMs, IReadOnlyList<TouchContact> Contacts)
{
    /// <summary>
    /// Device scan time in 0.1 ms units, or 0 when the report has no scan time.
    /// </summary>
    public int ScanTime { get; init; }

    /// <summary>
    /// Configured bottom dead-zone edge (logical Y). Presses at or below
    /// this Y count as palm; see TouchContact.BottomEdgeY.
    /// </summary>
    public int BottomPalmEdgeY { get; init; } = TouchContact.BottomEdgeY;
}

public enum DragActionKind
{
    Start,
    Move,
    End,
}

public readonly record struct DragAction(
    DragActionKind Kind,
    int DeltaX = 0,
    int DeltaY = 0,
    string? Reason = null);
