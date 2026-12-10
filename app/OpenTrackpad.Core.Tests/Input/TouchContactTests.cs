using OpenTrackpad.Core.Input;

namespace OpenTrackpad.Core.Tests.Input;

public sealed class TouchContactTests
{
    private static TouchContact Contact(int y, int pressure, int fingerType = 3) =>
        new(1, Tip: true, Confidence: true, X: 3000, Y: y, Pressure: pressure,
            FingerType: fingerType, State: 4);

    [Fact]
    public void BottomEdgePress_IsPalmAndNotActive()
    {
        TouchContact bottom = Contact(y: 5000, pressure: 15);

        Assert.True(bottom.IsPalm);
        Assert.False(bottom.IsActive);
    }

    [Fact]
    public void BottomEdgeWithoutPress_IsNotPalm()
    {
        TouchContact hovering = Contact(y: 5000, pressure: 0);

        Assert.False(hovering.IsPalm);
        Assert.True(hovering.IsActive);
    }

    [Fact]
    public void CustomBottomEdge_AppliesConfiguredThreshold()
    {
        TouchContact contact = Contact(y: 4600, pressure: 15);

        Assert.False(contact.IsPalm);
        Assert.True(contact.IsActive);
        Assert.True(contact.IsPalmFor(4500));
        Assert.False(contact.IsActiveFor(4500));
    }

    [Fact]
    public void PressAboveBottomEdge_IsNotPalm()
    {
        TouchContact above = Contact(y: TouchContact.BottomEdgeY - 1, pressure: 15);

        Assert.False(above.IsPalm);
        Assert.True(above.IsActive);
    }
}
