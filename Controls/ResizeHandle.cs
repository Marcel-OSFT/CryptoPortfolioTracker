using Microsoft.UI.Input;
using Microsoft.UI.Xaml.Controls;

namespace CryptoPortfolioTracker.Controls;

public sealed partial class ResizeHandle : Grid
{
    public ResizeHandle()
    {
        ProtectedCursor = InputSystemCursor.Create(InputSystemCursorShape.SizeNorthSouth);
    }
}